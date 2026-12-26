namespace AssetRipper.IO.Files.Streams;

/// <summary>
/// A read-only view of another stream that ignores its first bytes and applies a repeating XOR key to the rest.
/// </summary>
internal sealed class DecryptedStream : Stream
{
	private readonly Stream baseStream;
	private readonly long skip;
	private readonly byte[] key;
	private readonly long keyEnd;
	private long position;

	/// <param name="baseStream">The stream to read from. It is disposed with this one.</param>
	/// <param name="skip">The number of bytes to ignore.</param>
	/// <param name="key">The XOR key. It starts at the first byte that is not ignored.</param>
	/// <param name="keyLength">The number of bytes the key is applied to, or zero for all of them.</param>
	public DecryptedStream(Stream baseStream, long skip, byte[] key, long keyLength)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(skip);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(skip, baseStream.Length);
		ArgumentOutOfRangeException.ThrowIfNegative(keyLength);
		this.baseStream = baseStream;
		this.skip = skip;
		this.key = key;
		keyEnd = key.Length == 0 ? 0 : keyLength == 0 ? long.MaxValue : keyLength;
	}

	public override bool CanRead => true;
	public override bool CanSeek => true;
	public override bool CanWrite => false;
	public override long Length => baseStream.Length - skip;

	public override long Position
	{
		get => position;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			position = value;
		}
	}

	public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

	public override int Read(Span<byte> buffer)
	{
		if (position >= Length)
		{
			return 0;
		}

		baseStream.Position = skip + position;
		int read = baseStream.Read(buffer);
		int encrypted = (int)Math.Clamp(keyEnd - position, 0, read);
		if (encrypted > 0)
		{
			int keyIndex = (int)(position % key.Length);
			for (int i = 0; i < encrypted; i++)
			{
				buffer[i] ^= key[keyIndex];
				if (++keyIndex == key.Length)
				{
					keyIndex = 0;
				}
			}
		}
		position += read;
		return read;
	}

	public override int ReadByte()
	{
		Span<byte> buffer = stackalloc byte[1];
		return Read(buffer) == 0 ? -1 : buffer[0];
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		return Position = origin switch
		{
			SeekOrigin.Begin => offset,
			SeekOrigin.Current => position + offset,
			SeekOrigin.End => Length + offset,
			_ => throw new ArgumentException("Invalid seek origin.", nameof(origin)),
		};
	}

	public override void Flush() { }
	public override void SetLength(long value) => throw new NotSupportedException();
	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			baseStream.Dispose();
		}
		base.Dispose(disposing);
	}
}
