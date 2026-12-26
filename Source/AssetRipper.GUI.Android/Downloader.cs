using Android.Content;
using Android.Provider;
using Android.Webkit;
using AssetRipper.GUI.Web;
using System.Net.Http;
using AndroidEnvironment = Android.OS.Environment;
using AndroidUri = Android.Net.Uri;

namespace AssetRipper.GUI.Android;

/// <summary>
/// Saves files offered by the web pages to Download/AssetRipper.
/// </summary>
internal static class Downloader
{
	private const string FolderName = "AssetRipper";

	public static async Task Save(Activity activity, string url, string? contentDisposition, string? mimeType)
	{
		string message;
		try
		{
			string name = GetFileName(url, contentDisposition, mimeType);
			await Task.Run(() => Download(activity, url, name));
			message = activity.GetString(Resource.String.saved_to, $"{AndroidEnvironment.DirectoryDownloads}/{FolderName}/{name}");
		}
		catch (Exception ex)
		{
			global::Android.Util.Log.Error("AssetRipper", ex.ToString());
			message = activity.GetString(Resource.String.save_failed);
		}
		activity.RunOnUiThread(() => Toast.MakeText(activity, message, ToastLength.Long)!.Show());
	}

	private static string GetFileName(string url, string? contentDisposition, string? mimeType)
	{
		string? name = AndroidUri.Parse(url)?.GetQueryParameter(HostIntegration.DownloadNameParameter);
		if (string.IsNullOrWhiteSpace(name))
		{
			name = URLUtil.GuessFileName(url, contentDisposition, mimeType);
		}
		name ??= "download.bin";
		foreach (char c in "/\\:*?\"<>|\0")
		{
			name = name.Replace(c, '_');
		}
		return name.TrimStart('.');
	}

	private static async Task Download(Context context, string url, string name)
	{
		using SocketsHttpHandler handler = new() { UseCookies = false, UseProxy = false };
		using HttpClient client = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, url);
		request.Headers.Add("Cookie", $"{HostIntegration.AccessTokenCookie}={ServerHost.Token}");
		using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
		response.EnsureSuccessStatusCode();
		await using Stream source = await response.Content.ReadAsStreamAsync();

		if (OperatingSystem.IsAndroidVersionAtLeast(29))
		{
			ContentValues values = new();
			values.Put(MediaStore.IMediaColumns.DisplayName, name);
			values.Put(MediaStore.IMediaColumns.MimeType, "application/octet-stream");
			values.Put(MediaStore.IMediaColumns.RelativePath, $"{AndroidEnvironment.DirectoryDownloads}/{FolderName}");
			ContentResolver resolver = context.ContentResolver!;
			AndroidUri uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri, values)
				?? throw new IOException("The file could not be created.");
			try
			{
				await using Stream target = resolver.OpenOutputStream(uri) ?? throw new IOException("The file could not be opened.");
				await source.CopyToAsync(target);
			}
			catch
			{
				resolver.Delete(uri, null, null);
				throw;
			}
		}
		else
		{
			string directory = Path.Join(AndroidEnvironment.GetExternalStoragePublicDirectory(AndroidEnvironment.DirectoryDownloads)!.AbsolutePath, FolderName);
			Directory.CreateDirectory(directory);
			await using FileStream target = File.Create(Path.Join(directory, name));
			await source.CopyToAsync(target);
		}
	}
}
