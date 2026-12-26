using AssetRipper.Import.Logging;
using AssetRipper.IO.Files.BundleFiles;
using System.Text.Json.Serialization;

namespace AssetRipper.Import.Configuration;

public sealed record class ImportSettings
{
	/// <summary>
	/// The level of scripts to export
	/// </summary>
	public ScriptContentLevel ScriptContentLevel { get; set; } = ScriptContentLevel.Level2;

	/// <summary>
	/// Including the streaming assets directory can cause some games to fail while exporting.
	/// </summary>
	[JsonIgnore]
	public bool IgnoreStreamingAssets
	{
		get => StreamingAssetsMode == StreamingAssetsMode.Ignore;
		set
		{
			StreamingAssetsMode = value ? StreamingAssetsMode.Ignore : StreamingAssetsMode.Extract;
		}
	}

	/// <summary>
	/// How the StreamingAssets folder is handled
	/// </summary>
	public StreamingAssetsMode StreamingAssetsMode { get; set; } = StreamingAssetsMode.Extract;

	/// <summary>
	/// The default version used when no version is specified, ie when the version has been stripped.
	/// </summary>
	[JsonConverter(typeof(UnityVersionJsonConverter))]
	public UnityVersion DefaultVersion { get; set; }

	/// <summary>
	/// The target version to convert all assets to. Experimental
	/// </summary>
	[JsonConverter(typeof(UnityVersionJsonConverter))]
	public UnityVersion TargetVersion { get; set; }

	/// <summary>
	/// The key for asset bundles encrypted by the Chinese editions of Unity. Either 16 characters or 32 hexadecimal digits.
	/// </summary>
	public string? UnityCnKey { get; set; }

	/// <summary>
	/// The number of bytes to ignore at the start of asset bundle files.
	/// </summary>
	public string? BundleSkipBytes { get; set; }

	/// <summary>
	/// The hexadecimal XOR key for asset bundle files. It is applied after <see cref="BundleSkipBytes"/>.
	/// </summary>
	public string? BundleXorKey { get; set; }

	/// <summary>
	/// The number of bytes <see cref="BundleXorKey"/> applies to. Empty or zero means the whole file.
	/// </summary>
	public string? BundleXorLength { get; set; }

	/// <summary>
	/// Parse the decryption settings. Invalid values are logged and ignored.
	/// </summary>
	public BundleDecryption GetBundleDecryption()
	{
		return new BundleDecryption()
		{
			UnityCnKey = Check(BundleDecryption.TryParseUnityCnKey(UnityCnKey, out byte[] unityCnKey), nameof(UnityCnKey)) ? unityCnKey : [],
			SkipBytes = Check(BundleDecryption.TryParseCount(BundleSkipBytes, out long skipBytes), nameof(BundleSkipBytes)) ? skipBytes : 0,
			XorKey = Check(BundleDecryption.TryParseHex(BundleXorKey, out byte[] xorKey), nameof(BundleXorKey)) ? xorKey : [],
			XorLength = Check(BundleDecryption.TryParseCount(BundleXorLength, out long xorLength), nameof(BundleXorLength)) ? xorLength : 0,
		};

		static bool Check(bool isValid, string name)
		{
			if (!isValid)
			{
				Logger.Error(LogCategory.Import, $"{name} is not valid, so it will be ignored.");
			}
			return isValid;
		}
	}

	public void Log()
	{
		Logger.Info(LogCategory.General, $"{nameof(ScriptContentLevel)}: {ScriptContentLevel}");
		Logger.Info(LogCategory.General, $"{nameof(StreamingAssetsMode)}: {StreamingAssetsMode}");
		Logger.Info(LogCategory.General, $"{nameof(DefaultVersion)}: {DefaultVersion}");
		Logger.Info(LogCategory.General, $"{nameof(TargetVersion)}: {TargetVersion}");
		// Logs get shared, so they must not contain the keys.
		Logger.Info(LogCategory.General, $"{nameof(UnityCnKey)}: {(string.IsNullOrWhiteSpace(UnityCnKey) ? "Not set" : "Set")}");
		Logger.Info(LogCategory.General, $"{nameof(BundleSkipBytes)}: {BundleSkipBytes}");
		Logger.Info(LogCategory.General, $"{nameof(BundleXorKey)}: {(string.IsNullOrWhiteSpace(BundleXorKey) ? "Not set" : "Set")}");
		Logger.Info(LogCategory.General, $"{nameof(BundleXorLength)}: {BundleXorLength}");
	}
}
