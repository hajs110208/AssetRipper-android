using AssetRipper.GUI.Web;

namespace AssetRipper.GUI.Android;

/// <summary>
/// Shows file dialogs in the current activity. AssetRipper works with file system paths,
/// which the system document picker does not provide.
/// </summary>
internal sealed class AndroidDialogs : IHostDialogs
{
	public bool Supported => true;

	public async Task<string?> OpenFile() => (await Browse(BrowseMode.File))?.FirstOrDefault();

	public Task<string[]?> OpenFiles() => Browse(BrowseMode.Files);

	public async Task<string?> OpenFolder() => (await Browse(BrowseMode.Folder))?.FirstOrDefault();

	public Task<string[]?> OpenFolders() => Browse(BrowseMode.Folder);

	/// <remarks>
	/// Not used by any page. Exports select a folder and downloads are handled by <see cref="Downloader"/>.
	/// </remarks>
	public Task<string?> SaveFile() => Task.FromResult<string?>(null);

	public Task<bool?> Confirm(string message)
	{
		return Show<bool?>((activity, completion) =>
		{
			activity.OpenDialog = new AlertDialog.Builder(activity)
				.SetMessage(message)!
				.SetPositiveButton(Resource.String.yes, (_, _) => completion.TrySetResult(true))!
				.SetNegativeButton(Resource.String.no, (_, _) => completion.TrySetResult(false))!
				.SetOnDismissListener(new DismissListener(() => completion.TrySetResult(null)))!
				.Show();
		});
	}

	private static Task<string[]?> Browse(BrowseMode mode)
	{
		return Show<string[]?>((activity, completion) => activity.OpenDialog = new FileBrowser(activity, mode, completion).Show());
	}

	private static Task<T?> Show<T>(Action<MainActivity, TaskCompletionSource<T?>> show)
	{
		TaskCompletionSource<T?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		if (MainActivity.Current is { } activity)
		{
			activity.RunOnUiThread(() =>
			{
				if (activity.IsFinishing || activity.IsDestroyed)
				{
					completion.TrySetResult(default);
					return;
				}
				try
				{
					show(activity, completion);
				}
				catch (Exception ex)
				{
					completion.TrySetException(ex);
				}
			});
		}
		else
		{
			completion.TrySetResult(default);
		}
		return completion.Task;
	}
}
