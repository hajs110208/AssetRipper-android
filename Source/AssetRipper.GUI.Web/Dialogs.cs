using AssetRipper.Web.Extensions;
using Microsoft.AspNetCore.Http;

namespace AssetRipper.GUI.Web;

internal static class Dialogs
{
	public static bool Supported => HostIntegration.Dialogs.Supported;

	public static class OpenFiles
	{
		public static async Task HandleGetRequest(HttpContext context)
		{
			context.Response.DisableCaching();
			string[] paths = await HostIntegration.Dialogs.OpenFiles() ?? [];
			await Results.Json(paths, AppJsonSerializerContext.Default.StringArray).ExecuteAsync(context);
		}
	}

	public static class OpenFolders
	{
		public static async Task HandleGetRequest(HttpContext context)
		{
			context.Response.DisableCaching();
			string[] paths = await HostIntegration.Dialogs.OpenFolders() ?? [];
			await Results.Json(paths, AppJsonSerializerContext.Default.StringArray).ExecuteAsync(context);
		}
	}

	public static class OpenFile
	{
		public static async Task HandleGetRequest(HttpContext context)
		{
			context.Response.DisableCaching();
			string path = await HostIntegration.Dialogs.OpenFile() ?? "";
			await Results.Json(path, AppJsonSerializerContext.Default.String).ExecuteAsync(context);
		}
	}

	public static class OpenFolder
	{
		public static async Task HandleGetRequest(HttpContext context)
		{
			context.Response.DisableCaching();
			string path = await HostIntegration.Dialogs.OpenFolder() ?? "";
			await Results.Json(path, AppJsonSerializerContext.Default.String).ExecuteAsync(context);
		}
	}

	public static class SaveFile
	{
		public static async Task HandleGetRequest(HttpContext context)
		{
			context.Response.DisableCaching();
			string path = await HostIntegration.Dialogs.SaveFile() ?? "";
			await Results.Json(path, AppJsonSerializerContext.Default.String).ExecuteAsync(context);
		}
	}
}
