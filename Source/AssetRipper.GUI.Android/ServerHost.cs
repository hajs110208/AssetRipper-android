using Android.Content;
using AssetRipper.GUI.Web;
using AssetRipper.Import.Logging;
using AssetRipper.IO.Files;
using System.Security.Cryptography;

namespace AssetRipper.GUI.Android;

/// <summary>
/// Runs the AssetRipper web server inside the app process.
/// </summary>
internal static class ServerHost
{
	private static readonly TaskCompletionSource<string> address = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private static int started;

	/// <summary>
	/// Completes with the server address, or faults if the server could not be started.
	/// </summary>
	public static Task<string> Address => address.Task;

	/// <summary>
	/// The most recent log message, shown while a command is running.
	/// </summary>
	public static event Action<string>? StatusChanged;

	/// <summary>
	/// Other apps can reach the loopback interface, so every request must carry this value.
	/// </summary>
	public static string Token { get; } =
#if SMOKE_TEST
		"smoke-test";
#else
		Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
#endif

	public static void Start(Context context)
	{
		if (Interlocked.Exchange(ref started, 1) != 0)
		{
			return;
		}

		string cache = context.CacheDir!.AbsolutePath;
		string data = context.GetExternalFilesDir(null)?.AbsolutePath ?? context.FilesDir!.AbsolutePath;

		Thread thread = new(() => Run(cache, data), 16 * 1024 * 1024)
		{
			IsBackground = true,
			Name = "AssetRipper server",
		};
		thread.Start();
	}

	private static void Run(string cache, string data)
	{
		try
		{
			// Remove what an earlier process left behind if it was killed during a load.
			string temporary = Path.Join(cache, "assetripper");
			if (Directory.Exists(temporary))
			{
				Directory.Delete(temporary, true);
			}

			LocalFileSystem.ExecutingDirectory = data;
			LocalFileSystem.Instance.TemporaryDirectory = temporary;

			HostIntegration.Dialogs = new AndroidDialogs();
			HostIntegration.AccessToken = Token;
			HostIntegration.AppendDownloadName = true;
			HostIntegration.IsProtectedDirectory = Storage.IsProtected;
			HostIntegration.AddressReady = url =>
			{
				global::Android.Util.Log.Info("AssetRipper", $"Listening on {url}");
				address.TrySetResult(url);
			};
			Logger.Add(new StatusLogger());
			WarnIfPointersAreTagged();

#if SMOKE_TEST
			System.Runtime.InteropServices.NativeLibrary.Load("capstone", typeof(Gee.External.Capstone.CapstoneDisassembler).Assembly, null);
			global::Android.Util.Log.Info("AssetRipper", $"Capstone {Gee.External.Capstone.CapstoneDisassembler.Version}");
#endif

			WebApplicationLauncher.Launch();
			address.TrySetException(new InvalidOperationException("The server stopped unexpectedly."));
		}
		catch (Exception ex)
		{
			global::Android.Util.Log.Error("AssetRipper", ex.ToString());
			address.TrySetException(ex);
		}
	}

	/// <summary>
	/// Pointer tagging is disabled in the manifest, because it breaks the texture libraries.
	/// </summary>
	private static void WarnIfPointersAreTagged()
	{
		nint pointer = System.Runtime.InteropServices.Marshal.AllocHGlobal(16);
		if (pointer < 0)
		{
			global::Android.Util.Log.Warn("AssetRipper", "Native pointers are tagged. Textures cannot be converted.");
		}
		System.Runtime.InteropServices.Marshal.FreeHGlobal(pointer);
	}

	private sealed class StatusLogger : ILogger
	{
		public void Log(LogType type, LogCategory category, string message) => StatusChanged?.Invoke(message);

		public void BlankLine(int numLines)
		{
		}
	}
}
