using AssetRipper.IO.Files.Exceptions;
using System.Security.Cryptography;

namespace AssetRipper.IO.Files.BundleFiles.FileStream;

/// <summary>
/// The asset bundle encryption built into the Chinese editions of Unity.
/// </summary>
/// <remarks>
/// Only the LZ4 tokens, lengths, and match offsets are encrypted, not the literals.
/// </remarks>
internal sealed class UnityCnDecryptor
{
	/// <summary>
	/// A number, followed by two pairs of 16 byte vectors which are each terminated by a zero byte.
	/// </summary>
	private const int HeaderSize = sizeof(uint) + 2 * VectorPairSize;
	private const int VectorPairSize = 2 * VectorSize + 1;
	private const int VectorSize = 16;
	/// <summary>
	/// Set on each block that is encrypted.
	/// </summary>
	private const StorageBlockFlags EncryptedBlock = (StorageBlockFlags)0x100;
	private static ReadOnlySpan<byte> Signature => "#$unity3dchina!@"u8;

	private readonly byte[] index = new byte[16];
	private readonly byte[] substitute = new byte[16];

	private UnityCnDecryptor(ReadOnlySpan<byte> table)
	{
		Span<byte> nibbles = stackalloc byte[2 * VectorSize];
		for (int i = 0; i < VectorSize; i++)
		{
			nibbles[2 * i] = (byte)(table[i] >> 4);
			nibbles[2 * i + 1] = (byte)(table[i] & 0xF);
		}
		nibbles[..16].CopyTo(index);
		for (int i = 0; i < 16; i++)
		{
			substitute[i] = nibbles[16 + 4 * (i % 4) + i / 4];
		}
	}

	/// <summary>
	/// Reads the encryption header that follows the bundle header, if there is one.
	/// </summary>
	/// <returns>Null if the bundle is not encrypted. In that case, the stream is not moved.</returns>
	public static UnityCnDecryptor? Read(Stream stream, FileStreamBundleHeader header, byte[] key, string fileName)
	{
		// The meaning of the flags depends on the version, which some games remove.
		bool isVersionKnown = TryGetVersion(header, out UnityVersion version);
		BundleFlags encryptionFlags = !isVersionKnown
			? BundleFlags.EncryptionOld | BundleFlags.EncryptionNew | BundleFlags.EncryptionNewest
			: UsesOldFlags(version)
				? BundleFlags.EncryptionOld
				: BundleFlags.EncryptionNew | BundleFlags.EncryptionNewest;
		if ((header.Flags & encryptionFlags) == 0)
		{
			return null;
		}

		long position = stream.Position;
		Span<byte> data = stackalloc byte[HeaderSize];
		bool isComplete = stream.ReadAtLeast(data, HeaderSize, false) == HeaderSize;
		if (isComplete && key.Length > 0)
		{
			using Aes aes = Aes.Create();
			aes.Key = key;
			Span<byte> decrypted = stackalloc byte[VectorSize];
			DecryptVector(aes, data[(sizeof(uint) + VectorPairSize)..], decrypted);
			if (decrypted.SequenceEqual(Signature))
			{
				DecryptVector(aes, data[sizeof(uint)..], decrypted);
				return new UnityCnDecryptor(decrypted);
			}
		}

		if (!isVersionKnown)
		{
			// The flag could mean something else.
			stream.Position = position;
			return null;
		}

		throw new BundleDecryptionException(key.Length == 0
			? $"'{fileName}' uses UnityCN encryption. A key must be set to load it."
			: $"'{fileName}' uses UnityCN encryption, but the key is not correct.");
	}

	/// <summary>
	/// The 0x200 bit indicates padding in newer versions.
	/// </summary>
	public static bool IsPaddingFlagValid(FileStreamBundleHeader header)
	{
		return !TryGetVersion(header, out UnityVersion version) || !UsesOldFlags(version);
	}

	/// <summary>
	/// Unity 2019.4.15 and later align the data, even if the bundle version is less than 7.
	/// </summary>
	public static bool IsAligned(FileStreamBundleHeader header)
	{
		return TryGetVersion(header, out UnityVersion version)
			&& version.Major == 2019
			&& version.GreaterThanOrEquals(2019, 4, 15);
	}

	private static bool TryGetVersion(FileStreamBundleHeader header, out UnityVersion version)
	{
		return UnityVersion.TryParse(header.UnityWebMinimumRevision.String, out version, out _) && version.Major > 0;
	}

	private static bool UsesOldFlags(UnityVersion version) => version.Major switch
	{
		2020 => version.LessThan(2020, 3, 34),
		2021 => version.LessThan(2021, 3, 2),
		2022 => version.LessThan(2022, 1, 1),
		_ => version.Major < 2020,
	};

	private static void DecryptVector(Aes aes, ReadOnlySpan<byte> vectors, Span<byte> destination)
	{
		aes.EncryptEcb(vectors.Slice(VectorSize, VectorSize), destination, PaddingMode.None);
		for (int i = 0; i < VectorSize; i++)
		{
			destination[i] ^= vectors[i];
		}
	}

	public static bool IsEncrypted(StorageBlock block)
	{
		return (block.Flags & EncryptedBlock) != 0 && block.CompressionType is not CompressionType.None;
	}

	/// <summary>
	/// Decrypts a compressed block in place.
	/// </summary>
	/// <param name="data">The compressed data.</param>
	/// <param name="blockIndex">The index of the block within the bundle.</param>
	public void DecryptBlock(Span<byte> data, int blockIndex)
	{
		int offset = 0;
		for (int sequence = blockIndex; offset < data.Length; sequence++)
		{
			int counter = sequence;
			byte token = DecryptByte(data, ref offset, ref counter);
			int literalLength = token >> 4;
			if (literalLength == 0xF)
			{
				literalLength += DecryptLength(data, ref offset, ref counter);
			}
			if (literalLength >= data.Length - offset)
			{
				// The last sequence only has literals.
				return;
			}
			offset += literalLength;

			// match offset
			DecryptByte(data, ref offset, ref counter);
			DecryptByte(data, ref offset, ref counter);
			if ((token & 0xF) == 0xF)
			{
				DecryptLength(data, ref offset, ref counter);
			}
		}
	}

	private int DecryptLength(Span<byte> data, ref int offset, ref int counter)
	{
		int length = 0;
		byte value;
		do
		{
			value = DecryptByte(data, ref offset, ref counter);
			length += value;
		}
		while (value == 0xFF);
		return length;
	}

	private byte DecryptByte(Span<byte> data, ref int offset, ref int counter)
	{
		if (offset >= data.Length)
		{
			throw new BundleDecryptionException("An encrypted block ended unexpectedly.");
		}
		int mask = substitute[counter & 3]
			+ substitute[4 + ((counter >> 2) & 3)]
			+ substitute[8 + ((counter >> 4) & 3)]
			+ substitute[12 + ((counter >> 6) & 3)];
		byte value = data[offset];
		int low = (index[value & 0xF] - mask) & 0xF;
		int high = (index[value >> 4] - mask) & 0xF;
		value = (byte)(high << 4 | low);
		data[offset] = value;
		offset++;
		counter++;
		return value;
	}
}
