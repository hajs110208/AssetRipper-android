using Android.Content;
using Android.OS;
using Android.OS.Storage;
using AndroidEnvironment = Android.OS.Environment;

namespace AssetRipper.GUI.Android;

internal static class Storage
{
	public static bool HasAccess(Context context)
	{
		return OperatingSystem.IsAndroidVersionAtLeast(30)
			? AndroidEnvironment.IsExternalStorageManager
			: context.CheckSelfPermission(global::Android.Manifest.Permission.WriteExternalStorage) == global::Android.Content.PM.Permission.Granted;
	}

	/// <summary>
	/// The internal storage, followed by SD cards and USB drives.
	/// </summary>
	public static List<(string Name, string Path)> GetRoots(Context context)
	{
		string primary = AndroidEnvironment.ExternalStorageDirectory!.AbsolutePath;
		List<(string, string)> roots = [(context.GetString(Resource.String.storage_internal), primary)];

		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			StorageManager manager = (StorageManager)context.GetSystemService(Context.StorageService)!;
			foreach (StorageVolume volume in manager.StorageVolumes)
			{
				if (!volume.IsPrimary && volume.Directory is { } directory)
				{
					roots.Add((volume.GetDescription(context) ?? directory.Name, directory.AbsolutePath));
				}
			}
		}
		else if (Directory.Exists("/storage"))
		{
			try
			{
				foreach (string path in Directory.GetDirectories("/storage"))
				{
					string name = Path.GetFileName(path);
					if (name is not "emulated" and not "self")
					{
						roots.Add((name, path));
					}
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				// Only the internal storage is offered.
			}
		}
		return roots;
	}

	/// <summary>
	/// Exporting deletes the content of the target directory, so storage roots and
	/// the shared top level folders, such as Download or DCIM, are not allowed.
	/// </summary>
	public static bool IsProtected(string path)
	{
		string fullPath = new Java.IO.File(path).CanonicalPath;
		bool result = IsProtected(fullPath, GetRoots(Application.Context).Select(r => new Java.IO.File(r.Path).CanonicalPath));
		if (result)
		{
			new Handler(Looper.MainLooper!).Post(() =>
				Toast.MakeText(Application.Context, Resource.String.protected_folder, ToastLength.Long)!.Show());
		}
		return result;
	}

	private static bool IsProtected(string path, IEnumerable<string> roots)
	{
		foreach (string root in roots)
		{
			// The path is a root or contains one.
			if (path == "/" || root.Equals(path, StringComparison.OrdinalIgnoreCase) || root.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
			{
				string[] parts = path[(root.Length + 1)..].Split('/', StringSplitOptions.RemoveEmptyEntries);
				if (parts[0].Equals("Android", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
				return parts.Length == 1 && SharedFolders.Contains(parts[0]);
			}
		}
		return false;
	}

	private static readonly HashSet<string> SharedFolders = new(StringComparer.OrdinalIgnoreCase)
	{
		"Alarms", "Audiobooks", "DCIM", "Documents", "Download", "Movies", "Music",
		"Notifications", "Pictures", "Podcasts", "Recordings", "Ringtones",
	};
}
