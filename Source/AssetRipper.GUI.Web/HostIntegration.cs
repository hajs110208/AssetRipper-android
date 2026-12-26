using AssetRipper.NativeDialogs;

namespace AssetRipper.GUI.Web;

/// <summary>
/// File dialogs supplied by the application hosting the web server.
/// </summary>
public interface IHostDialogs
{
	bool Supported { get; }
	Task<string?> OpenFile();
	Task<string[]?> OpenFiles();
	Task<string?> OpenFolder();
	Task<string[]?> OpenFolders();
	Task<string?> SaveFile();
	Task<bool?> Confirm(string message);
}

/// <summary>
/// Extension points for applications that embed the web server, such as the Android app.
/// </summary>
public static class HostIntegration
{
	public const string AccessTokenCookie = "AssetRipperToken";

	private static int runningCommands;

	public static IHostDialogs Dialogs { get; set; } = new DesktopDialogs();

	/// <summary>
	/// Called with the server address once it is listening. When null, the system web browser is opened.
	/// </summary>
	public static Action<string>? AddressReady { get; set; }

	/// <summary>
	/// When set, requests without this value in the <see cref="AccessTokenCookie"/> cookie are rejected.
	/// </summary>
	public static string? AccessToken { get; set; }

	/// <summary>
	/// Returns true for directories which must never be exported to, because exporting deletes the existing content.
	/// </summary>
	public static Func<string, bool>? IsProtectedDirectory { get; set; }

	/// <summary>
	/// Append the suggested file name to download links, for hosts that cannot read the download attribute.
	/// </summary>
	public static bool AppendDownloadName { get; set; }

	/// <summary>
	/// The query string parameter used by <see cref="AppendDownloadName"/>.
	/// </summary>
	public const string DownloadNameParameter = "DownloadName";

	public static bool IsBusy => Volatile.Read(ref runningCommands) > 0;

	/// <summary>
	/// Raised when a load or export starts and when the last one finishes.
	/// </summary>
	public static event Action<bool>? BusyChanged;

	internal static void CommandStarted()
	{
		if (Interlocked.Increment(ref runningCommands) == 1)
		{
			BusyChanged?.Invoke(true);
		}
	}

	internal static void CommandFinished()
	{
		if (Interlocked.Decrement(ref runningCommands) == 0)
		{
			BusyChanged?.Invoke(false);
		}
	}

	private sealed class DesktopDialogs : IHostDialogs
	{
		public bool Supported => NativeDialog.Supported;
		public Task<string?> OpenFile() => OpenFileDialog.OpenFile();
		public Task<string[]?> OpenFiles() => OpenFileDialog.OpenFiles();
		public Task<string?> OpenFolder() => OpenFolderDialog.OpenFolder();
		public Task<string[]?> OpenFolders() => OpenFolderDialog.OpenFolders();
		public Task<string?> SaveFile() => SaveFileDialog.SaveFile();
		public Task<bool?> Confirm(string message) => ConfirmationDialog.Confirm(new ConfirmationDialog.Options()
		{
			Message = message,
			Type = ConfirmationDialog.Type.YesNo,
		});
	}
}
