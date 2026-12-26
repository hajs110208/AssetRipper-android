using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.BundleFiles.Archive;
using AssetRipper.IO.Files.BundleFiles.FileStream;
using AssetRipper.IO.Files.BundleFiles.RawWeb.Raw;
using AssetRipper.IO.Files.BundleFiles.RawWeb.Web;
using AssetRipper.IO.Files.Streams;
using AssetRipper.IO.Files.Streams.Smart;
using System.Globalization;
using System.Text;

namespace AssetRipper.IO.Files.BundleFiles;

/// <summary>
/// User supplied parameters for opening encrypted or disguised asset bundles.
/// </summary>
public sealed record class BundleDecryption
{
	public const int UnityCnKeyLength = 16;

	/// <summary>
	/// The parameters used when opening files.
	/// </summary>
	public static BundleDecryption Current { get; set; } = new();

	/// <summary>
	/// The key for the encryption built into the Chinese editions of Unity, or empty.
	/// </summary>
	public byte[] UnityCnKey { get; init; } = [];

	/// <summary>
	/// The number of bytes to ignore at the start of a file.
	/// </summary>
	public long SkipBytes { get; init; }

	/// <summary>
	/// The repeating key for the bytes after <see cref="SkipBytes"/>, or empty.
	/// </summary>
	public byte[] XorKey { get; init; } = [];

	/// <summary>
	/// The number of bytes that <see cref="XorKey"/> applies to. Zero means everything until the end of the file.
	/// </summary>
	public long XorLength { get; init; }

	private bool TransformsFiles => SkipBytes > 0 || XorKey.Length > 0;

	/// <summary>
	/// If the transformed contents are an asset bundle, replaces the stream with one for the transformed contents.
	/// </summary>
	/// <remarks>
	/// Everything else is left alone, so ordinary files can be loaded together with encrypted ones.
	/// This is attempted even if the file looks valid because some games prepend a decoy bundle header.
	/// </remarks>
	internal SmartStream Apply(SmartStream stream)
	{
		if (!TransformsFiles || stream.Length <= SkipBytes)
		{
			return stream;
		}

		DecryptedStream decrypted = new(stream, SkipBytes, XorKey, XorLength);
		if (IsBundle(decrypted))
		{
			return SmartStream.Create(decrypted);
		}

		stream.Position = 0;
		return stream;
	}

	private static bool IsBundle(Stream stream)
	{
		EndianReader reader = new(stream, EndianType.BigEndian);
		return FileStreamBundleHeader.IsBundleHeader(reader)
			|| ArchiveBundleHeader.IsBundleHeader(reader)
			|| RawBundleHeader.IsBundleHeader(reader)
			|| WebBundleHeader.IsBundleHeader(reader);
	}

	/// <summary>
	/// Parses either 16 characters or 32 hexadecimal digits.
	/// </summary>
	public static bool TryParseUnityCnKey(string? text, out byte[] key)
	{
		text = text?.Trim() ?? "";
		key = Encoding.UTF8.GetBytes(text);
		return key.Length is 0 or UnityCnKeyLength || TryParseHex(text, out key) && key.Length == UnityCnKeyLength;
	}

	/// <summary>
	/// Parses hexadecimal digits, optionally prefixed with 0x and separated by spaces.
	/// </summary>
	public static bool TryParseHex(string? text, out byte[] bytes)
	{
		text = (text ?? "").Replace(" ", "");
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			text = text[2..];
		}
		try
		{
			bytes = Convert.FromHexString(text);
			return true;
		}
		catch (FormatException)
		{
			bytes = [];
			return false;
		}
	}

	/// <summary>
	/// Parses a non-negative decimal number, or a hexadecimal one prefixed with 0x.
	/// </summary>
	public static bool TryParseCount(string? text, out long count)
	{
		text = text?.Trim() ?? "";
		count = 0;
		if (text.Length == 0)
		{
			return true;
		}
		bool success = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
			? long.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out count)
			: long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count);
		return success && count >= 0;
	}
}
