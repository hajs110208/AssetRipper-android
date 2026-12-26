using Android.Views;

namespace AssetRipper.GUI.Android;

internal enum BrowseMode
{
	File,
	Files,
	Folder,
}

/// <summary>
/// A dialog for choosing files or a folder by path.
/// </summary>
internal sealed class FileBrowser
{
	private sealed record Entry(string Label, string? Path, bool IsDirectory);

	/// <summary>
	/// The directory to begin in, remembered while the app is running.
	/// </summary>
	private static string? lastDirectory;

	private readonly Activity activity;
	private readonly BrowseMode mode;
	private readonly TaskCompletionSource<string[]?> completion;
	private readonly List<(string Name, string Path)> roots;
	private readonly HashSet<string> selected = [];
	private readonly TextView location;
	private readonly ListView list;
	private readonly AlertDialog dialog;
	private List<Entry> entries = [];

	/// <summary>
	/// Null while the list of storage volumes is shown.
	/// </summary>
	private string? current;

	public FileBrowser(Activity activity, BrowseMode mode, TaskCompletionSource<string[]?> completion)
	{
		this.activity = activity;
		this.mode = mode;
		this.completion = completion;
		roots = Storage.GetRoots(activity);

		int padding = (int)(16 * activity.Resources!.DisplayMetrics!.Density);
		location = new TextView(activity);
		location.SetPadding(padding, padding / 2, padding, padding / 2);
		list = new ListView(activity) { ChoiceMode = mode is BrowseMode.Files ? ChoiceMode.Multiple : ChoiceMode.None };
		list.ItemClick += (_, e) => OnItemClick(e.Position);

		LinearLayout layout = new(activity) { Orientation = Orientation.Vertical };
		layout.AddView(location);
		layout.AddView(list, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));

		AlertDialog.Builder builder = new(activity);
		builder.SetTitle(mode switch
		{
			BrowseMode.File => Resource.String.select_file,
			BrowseMode.Files => Resource.String.select_files,
			_ => Resource.String.select_folder,
		});
		builder.SetView(layout);
		builder.SetNegativeButton(Resource.String.cancel, (_, _) => { });
		builder.SetOnDismissListener(new DismissListener(() => completion.TrySetResult(null)));
		if (mode is BrowseMode.Files)
		{
			builder.SetPositiveButton(Resource.String.open, (_, _) => completion.TrySetResult([.. selected.Order()]));
		}
		else if (mode is BrowseMode.Folder)
		{
			builder.SetPositiveButton(Resource.String.use_this_folder, (_, _) => completion.TrySetResult(current is null ? null : [current]));
			// The handler is attached in Show, because this one would close the dialog.
			builder.SetNeutralButton(Resource.String.new_folder, (_, _) => { });
		}
		dialog = builder.Create()!;
	}

	public AlertDialog Show()
	{
		dialog.Show();
		if (dialog.GetButton((int)global::Android.Content.DialogButtonType.Neutral) is { } button && mode is BrowseMode.Folder)
		{
			button.Click += (_, _) => PromptForNewFolder();
		}
		Navigate(Directory.Exists(lastDirectory) ? lastDirectory : roots[0].Path);
		return dialog;
	}

	private void OnItemClick(int position)
	{
		Entry entry = entries[position];
		if (entry.IsDirectory)
		{
			Navigate(entry.Path);
		}
		else if (mode is BrowseMode.File)
		{
			completion.TrySetResult([entry.Path!]);
			dialog.Dismiss();
		}
		else if (mode is BrowseMode.Files)
		{
			if (!selected.Remove(entry.Path!))
			{
				selected.Add(entry.Path!);
			}
			UpdateButtons();
		}
	}

	private void Navigate(string? directory)
	{
		List<Entry> newEntries = [];
		if (directory is null)
		{
			newEntries.AddRange(roots.Select(r => new Entry($"💾  {r.Name}", r.Path, true)));
		}
		else
		{
			string? parent = roots.Any(r => r.Path == directory) ? null : Path.GetDirectoryName(directory);
			if (parent is not null || roots.Count > 1)
			{
				newEntries.Add(new Entry("⬆️  ..", parent, true));
			}
			try
			{
				DirectoryInfo info = new(directory);
				newEntries.AddRange(info.EnumerateDirectories()
					.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
					.Select(d => new Entry($"📁  {d.Name}", d.FullName, true)));
				if (mode is not BrowseMode.Folder)
				{
					newEntries.AddRange(info.EnumerateFiles()
						.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
						.Select(f => new Entry($"📄  {f.Name}", f.FullName, false)));
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				Toast.MakeText(activity, ex.Message, ToastLength.Long)!.Show();
			}
			lastDirectory = directory;
		}

		current = directory;
		entries = newEntries;
		selected.Clear();
		location.Text = directory ?? "";
		int layout = mode is BrowseMode.Files
			? global::Android.Resource.Layout.SimpleListItemMultipleChoice
			: global::Android.Resource.Layout.SimpleListItem1;
		list.Adapter = new ArrayAdapter<string>(activity, layout, [.. entries.Select(e => e.Label)]);
		UpdateButtons();
	}

	private void UpdateButtons()
	{
		if (dialog.GetButton((int)global::Android.Content.DialogButtonType.Positive) is { } positive)
		{
			positive.Enabled = mode is BrowseMode.Files ? selected.Count > 0 : current is not null;
		}
		if (dialog.GetButton((int)global::Android.Content.DialogButtonType.Neutral) is { } neutral)
		{
			neutral.Enabled = current is not null;
		}
	}

	private void PromptForNewFolder()
	{
		if (current is not { } parent)
		{
			return;
		}
		EditText input = new(activity);
		input.SetSingleLine(true);
		new AlertDialog.Builder(activity)
			.SetTitle(Resource.String.new_folder)!
			.SetView(input)!
			.SetNegativeButton(Resource.String.cancel, (_, _) => { })!
			.SetPositiveButton(global::Android.Resource.String.Ok, (_, _) =>
			{
				string name = input.Text?.Trim() ?? "";
				if (name.Length == 0 || name is "." or ".." || name.Contains('/'))
				{
					Toast.MakeText(activity, Resource.String.folder_error, ToastLength.Short)!.Show();
					return;
				}
				try
				{
					Navigate(Directory.CreateDirectory(Path.Join(parent, name)).FullName);
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					Toast.MakeText(activity, Resource.String.folder_error, ToastLength.Short)!.Show();
				}
			})!
			.Show();
	}
}
