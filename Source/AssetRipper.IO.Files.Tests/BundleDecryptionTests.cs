using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.BundleFiles.FileStream;
using AssetRipper.IO.Files.Exceptions;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using K4os.Compression.LZ4;
using System.Security.Cryptography;
using System.Text;

namespace AssetRipper.IO.Files.Tests;

[NotInParallel(nameof(BundleDecryption))]
public class BundleDecryptionTests
{
	private const string Key = "0123456789abcdef";
	private const int BlockSize = 0x4000;

	[After(Test)]
	public void Reset() => BundleDecryption.Current = new();

	[Test]
	[Arguments("2018.4.40f1", 6, 0x200u)]
	[Arguments("2019.4.40f1", 6, 0x200u)]
	[Arguments("2020.3.33f1", 7, 0x200u)]
	[Arguments("2021.3.20f1", 8, 0x400u)]
	[Arguments("2021.3.20f1", 8, 0x600u)]
	[Arguments("2022.3.20f1", 8, 0x1200u)]
	[Arguments("0.0.0", 7, 0x400u)]
	public async Task UnityCnBundleIsDecrypted(string version, int bundleVersion, uint flags)
	{
		byte[] content = MakeContent();
		byte[] bundle = MakeBundle(content, version, bundleVersion, flags, true);

		BundleDecryption.Current = new() { UnityCnKey = Encoding.UTF8.GetBytes(Key) };
		await Assert.That(ReadContent(Load(bundle)).SequenceEqual(content)).IsTrue();
	}

	[Test]
	[Arguments("")]
	[Arguments("fedcba9876543210")]
	public async Task UnityCnBundleRequiresTheCorrectKey(string key)
	{
		byte[] bundle = MakeBundle(MakeContent(), "2021.3.20f1", 8, 0x400, true);

		BundleDecryption.Current = new() { UnityCnKey = Encoding.UTF8.GetBytes(key) };
		await Assert.That(() => Load(bundle)).Throws<BundleDecryptionException>();
	}

	[Test]
	[Arguments("2021.3.20f1", 0x200u)]
	[Arguments("0.0.0", 0x200u)]
	[Arguments("2021.3.20f1", 0u)]
	public async Task KeyDoesNotAffectOrdinaryBundles(string version, uint flags)
	{
		byte[] content = MakeContent();
		byte[] bundle = MakeBundle(content, version, 8, flags, false);

		BundleDecryption.Current = new() { UnityCnKey = Encoding.UTF8.GetBytes(Key) };
		await Assert.That(ReadContent(Load(bundle)).SequenceEqual(content)).IsTrue();
	}

	[Test]
	[Arguments(0, "A5", 0)]
	[Arguments(0, "010203", 100)]
	[Arguments(37, "", 0)]
	[Arguments(37, "0102030405", 0)]
	[Arguments(64, "FF00", 33)]
	public async Task DisguisedBundleIsLoaded(int skip, string xorKey, int xorLength)
	{
		byte[] content = MakeContent();
		byte[] bundle = MakeBundle(content, "2021.3.20f1", 8, 0x200, false);
		byte[] key = Convert.FromHexString(xorKey);
		byte[] file = new byte[skip + bundle.Length];
		"UnityFS\0decoy"u8[..Math.Min(13, skip)].CopyTo(file);
		for (int i = 0; i < bundle.Length; i++)
		{
			bool encrypted = key.Length > 0 && (xorLength == 0 || i < xorLength);
			file[skip + i] = encrypted ? (byte)(bundle[i] ^ key[i % key.Length]) : bundle[i];
		}

		VirtualFileSystem fileSystem = new();
		fileSystem.File.WriteAllBytes("/disguised", file);
		fileSystem.File.WriteAllBytes("/ordinary", bundle);
		fileSystem.File.WriteAllBytes("/other", content);

		BundleDecryption.Current = new() { SkipBytes = skip, XorKey = key, XorLength = xorLength };
		await Assert.That(BundleHeader.IsBundleHeader("/disguised", fileSystem)).IsTrue();
		await Assert.That(BundleHeader.IsBundleHeader("/ordinary", fileSystem)).IsTrue();
		await Assert.That(BundleHeader.IsBundleHeader("/other", fileSystem)).IsFalse();
		await Assert.That(ReadContent(SchemeReader.LoadFile("/disguised", fileSystem)).SequenceEqual(content)).IsTrue();
		await Assert.That(ReadContent(SchemeReader.LoadFile("/ordinary", fileSystem)).SequenceEqual(content)).IsTrue();
		await Assert.That(((ResourceFile)SchemeReader.LoadFile("/other", fileSystem)).Stream.ToArray().SequenceEqual(content)).IsTrue();
	}

	[Test]
	[Arguments(null, true, 0)]
	[Arguments(" ", true, 0)]
	[Arguments("0123456789abcdef", true, 16)]
	[Arguments("000102030405060708090a0B0C0D0E0F", true, 16)]
	[Arguments("00 01 02 03 04 05 06 07 08 09 0a 0b 0c 0d 0e 0f", true, 16)]
	[Arguments("short", false, 0)]
	[Arguments("abcd", false, 0)]
	public async Task UnityCnKeyParsing(string? text, bool valid, int length)
	{
		await Assert.That(BundleDecryption.TryParseUnityCnKey(text, out byte[] key)).IsEqualTo(valid);
		if (valid)
		{
			await Assert.That(key.Length).IsEqualTo(length);
		}
	}

	[Test]
	[Arguments("", true, 0L)]
	[Arguments("32", true, 32L)]
	[Arguments("0x20", true, 32L)]
	[Arguments("-1", false, 0L)]
	[Arguments("0xFFFFFFFFFFFFFFFF", false, 0L)]
	[Arguments("abc", false, 0L)]
	public async Task CountParsing(string text, bool valid, long expected)
	{
		await Assert.That(BundleDecryption.TryParseCount(text, out long count)).IsEqualTo(valid);
		if (valid)
		{
			await Assert.That(count).IsEqualTo(expected);
		}
	}

	private static FileBase Load(byte[] data)
	{
		return SchemeReader.ReadFile(data, "bundle", "bundle");
	}

	private static byte[] ReadContent(FileBase file)
	{
		return ((FileStreamBundleFile)file).ResourceFiles.Single().Stream.ToArray();
	}

	/// <summary>
	/// Has long literals, long matches, and spans multiple blocks.
	/// </summary>
	private static byte[] MakeContent()
	{
		byte[] content = new byte[BlockSize * 2 + 1234];
		Random random = new(1);
		random.NextBytes(content.AsSpan(0, 3000));
		for (int i = 6000; i < content.Length; i++)
		{
			content[i] = random.Next(4) == 0 ? (byte)random.Next(256) : content[i - 1 - random.Next(300)];
		}
		return content;
	}

	private static byte[] MakeBundle(byte[] content, string version, int bundleVersion, uint flags, bool encrypt)
	{
		byte[] table = new byte[16];
		new Random(2).NextBytes(table);
		// The first half is a permutation.
		Convert.FromHexString("3A0F5C81E7924BD6").CopyTo(table, 0);
		byte[] nibbles = table.SelectMany(b => new byte[] { (byte)(b >> 4), (byte)(b & 0xF) }).ToArray();

		using MemoryStream info = new();
		List<byte[]> blocks = [];
		using (EndianWriter writer = new(info, EndianType.BigEndian))
		{
			writer.Write(new byte[16]);
			writer.Write((content.Length + BlockSize - 1) / BlockSize);
			foreach (byte[] chunk in content.Chunk(BlockSize))
			{
				byte[] buffer = new byte[LZ4Codec.MaximumOutputSize(chunk.Length)];
				byte[] compressed = buffer[..LZ4Codec.Encode(chunk, buffer, LZ4Level.L09_HC)];
				if (encrypt)
				{
					Encrypt(compressed, blocks.Count, nibbles);
				}
				blocks.Add(compressed);
				writer.Write(chunk.Length);
				writer.Write(compressed.Length);
				writer.Write((ushort)(encrypt ? 0x103 : 0x3));
			}
			writer.Write(1);
			writer.Write(0L);
			writer.Write((long)content.Length);
			writer.Write(0);
			writer.WriteStringZeroTerm("content");
		}

		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			writer.WriteStringZeroTerm("UnityFS");
			writer.Write(bundleVersion);
			writer.WriteStringZeroTerm("5.x.x");
			writer.WriteStringZeroTerm(version);
			writer.Write(0L);
			writer.Write((int)info.ToArray().Length);
			writer.Write((int)info.ToArray().Length);
			writer.Write(flags | 0x40);
			if (encrypt)
			{
				writer.Write(0);
				WriteVectors(writer, table);
				WriteVectors(writer, "#$unity3dchina!@"u8.ToArray());
			}
			if (bundleVersion >= 7 || version.StartsWith("2019", StringComparison.Ordinal))
			{
				Align(writer);
			}
			writer.Write(info.ToArray());
			if ((flags & 0x200) != 0 && version != "2018.4.40f1" && version != "2019.4.40f1" && version != "2020.3.33f1")
			{
				Align(writer);
			}
			foreach (byte[] block in blocks)
			{
				writer.Write(block);
			}
		}
		return stream.ToArray();
	}

	private static void Align(EndianWriter writer)
	{
		while (writer.BaseStream.Position % 16 != 0)
		{
			writer.Write((byte)0);
		}
	}

	private static void WriteVectors(EndianWriter writer, byte[] plain)
	{
		byte[] vector = Enumerable.Range(40, 16).Select(i => (byte)i).ToArray();
		using Aes aes = Aes.Create();
		aes.Key = Encoding.UTF8.GetBytes(Key);
		byte[] mask = aes.EncryptEcb(vector, PaddingMode.None);
		writer.Write(plain.Select((b, i) => (byte)(b ^ mask[i])).ToArray());
		writer.Write(vector);
		writer.Write((byte)0);
	}

	private static void Encrypt(byte[] data, int sequence, byte[] nibbles)
	{
		int offset = 0;
		while (offset < data.Length)
		{
			int counter = sequence++;
			byte token = Next();
			int literals = token >> 4;
			if (literals == 15)
			{
				literals += NextLength();
			}
			offset += literals;
			if (offset >= data.Length)
			{
				return;
			}
			Next();
			Next();
			if ((token & 15) == 15)
			{
				NextLength();
			}

			int NextLength()
			{
				int length = 0;
				byte value;
				do
				{
					value = Next();
					length += value;
				}
				while (value == 255);
				return length;
			}

			byte Next()
			{
				byte plain = data[offset];
				int mask = 0;
				for (int i = 0; i < 4; i++)
				{
					mask += nibbles[16 + 4 * ((counter >> (2 * i)) & 3) + i];
				}
				int high = Array.IndexOf(nibbles, (byte)(((plain >> 4) + mask) & 15), 0, 16);
				int low = Array.IndexOf(nibbles, (byte)(((plain & 15) + mask) & 15), 0, 16);
				data[offset++] = (byte)(high << 4 | low);
				counter++;
				return plain;
			}
		}
	}
}
