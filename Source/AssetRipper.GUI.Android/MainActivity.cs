using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Webkit;
using AssetRipper.GUI.Web;
using System.Net;
using AndroidUri = Android.Net.Uri;

namespace AssetRipper.GUI.Android;

[Activity(
	MainLauncher = true,
	Exported = true,
	LaunchMode = LaunchMode.SingleTask,
	WindowSoftInputMode = SoftInput.AdjustResize,
	ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize
		| ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode | ConfigChanges.Density)]
internal sealed class MainActivity : Activity
{
	private WebView webView = null!;
	private LinearLayout statusBar = null!;
	private TextView statusText = null!;
	private bool askedForStorage;

	/// <summary>
	/// The activity on which dialogs are shown.
	/// </summary>
	public static MainActivity? Current { get; private set; }

	/// <summary>
	/// The last dialog requested by the server, which waits until it is dismissed.
	/// </summary>
	public AlertDialog? OpenDialog { get; set; }

	protected override async void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);
		Current = this;
		CreateViews();

		HostIntegration.BusyChanged += OnBusyChanged;
		ServerHost.StatusChanged += OnStatusChanged;

		StartForegroundService(new Intent(this, typeof(RipperService)));
		ServerHost.Start(ApplicationContext!);

		if (OperatingSystem.IsAndroidVersionAtLeast(33))
		{
			RequestPermissions([global::Android.Manifest.Permission.PostNotifications], 0);
		}

		SetBusy(true, GetString(Resource.String.starting));
		try
		{
			string address = await ServerHost.Address;
			if (IsDestroyed)
			{
				return;
			}
			CookieManager cookies = CookieManager.Instance!;
			cookies.SetCookie(address, $"{HostIntegration.AccessTokenCookie}={ServerHost.Token}; Path=/; HttpOnly; SameSite=Strict");
			webView.LoadUrl(address);
			SetBusy(HostIntegration.IsBusy, "");
		}
		catch (Exception ex)
		{
			SetBusy(false, "");
			string html = $"<body style='background:#212529;color:#fff'><h3>{WebUtility.HtmlEncode(GetString(Resource.String.start_failed))}</h3><pre>{WebUtility.HtmlEncode(ex.ToString())}</pre></body>";
			webView.LoadDataWithBaseURL(null, html, "text/html", "utf-8", null);
		}
	}

	protected override void OnResume()
	{
		base.OnResume();
		if (!askedForStorage && !Storage.HasAccess(this))
		{
			askedForStorage = true;
			RequestStorageAccess();
		}
	}

	protected override void OnDestroy()
	{
		HostIntegration.BusyChanged -= OnBusyChanged;
		ServerHost.StatusChanged -= OnStatusChanged;
		OpenDialog?.Dismiss();
		if (Current == this)
		{
			Current = null;
		}
		webView.Destroy();
		base.OnDestroy();
	}

#pragma warning disable CA1422 // Still called, because predictive back is not enabled in the manifest.
	public override void OnBackPressed()
	{
		if (webView.CanGoBack())
		{
			webView.GoBack();
		}
		else
		{
			// Keep the loaded files instead of closing the app.
			MoveTaskToBack(true);
		}
	}
#pragma warning restore CA1422

	private void CreateViews()
	{
		int padding = (int)(8 * Resources!.DisplayMetrics!.Density);

		webView = new WebView(this);
		webView.SetBackgroundColor(global::Android.Graphics.Color.Transparent);
		webView.Settings.JavaScriptEnabled = true;
		webView.Settings.DomStorageEnabled = true;
		webView.Settings.BuiltInZoomControls = true;
		webView.Settings.DisplayZoomControls = false;
		webView.Settings.AllowFileAccess = false;
		webView.Settings.AllowContentAccess = false;
		webView.SetWebViewClient(new Client(this));
		webView.Download += (_, e) => _ = Downloader.Save(this, e.Url!, e.ContentDisposition, e.Mimetype);

		statusText = new TextView(this);
		statusText.SetMaxLines(2);
		statusText.Ellipsize = global::Android.Text.TextUtils.TruncateAt.End;
		statusText.SetPadding(padding, 0, 0, 0);

		statusBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
		statusBar.SetGravity(GravityFlags.CenterVertical);
		statusBar.SetPadding(padding, padding, padding, padding);
		statusBar.AddView(new ProgressBar(this, null, global::Android.Resource.Attribute.ProgressBarStyleSmall));
		statusBar.AddView(statusText);

		LinearLayout root = new(this) { Orientation = Orientation.Vertical };
		root.AddView(webView, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
		root.AddView(statusBar, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			// Content is drawn behind the system bars on Android 15 and later.
			Window!.SetDecorFitsSystemWindows(false);
			root.SetOnApplyWindowInsetsListener(new InsetsListener());
		}
		SetContentView(root);
	}

	private void OnBusyChanged(bool busy) => RunOnUiThread(() => SetBusy(busy, GetString(Resource.String.working)));

	private void OnStatusChanged(string message)
	{
		if (HostIntegration.IsBusy)
		{
			RunOnUiThread(() => statusText.Text = message);
		}
	}

	private void SetBusy(bool busy, string text)
	{
		statusText.Text = text;
		statusBar.Visibility = busy ? ViewStates.Visible : ViewStates.Gone;
	}

	private void RequestStorageAccess()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			RequestPermissions([global::Android.Manifest.Permission.ReadExternalStorage, global::Android.Manifest.Permission.WriteExternalStorage], 1);
			return;
		}
		new AlertDialog.Builder(this)
			.SetTitle(Resource.String.storage_title)!
			.SetMessage(Resource.String.storage_message)!
			.SetNegativeButton(Resource.String.later, (_, _) => { })!
			.SetPositiveButton(Resource.String.open_settings, (_, _) =>
			{
				try
				{
					StartActivity(new Intent(Settings.ActionManageAppAllFilesAccessPermission, AndroidUri.Parse($"package:{PackageName}")));
				}
				catch (ActivityNotFoundException)
				{
					StartActivity(new Intent(Settings.ActionManageAllFilesAccessPermission));
				}
			})!
			.Show();
	}

	private void OpenExternally(AndroidUri uri)
	{
		try
		{
			StartActivity(new Intent(Intent.ActionView, uri));
		}
		catch (ActivityNotFoundException)
		{
			Toast.MakeText(this, Resource.String.no_app, ToastLength.Short)!.Show();
		}
	}

	private sealed class Client(MainActivity activity) : WebViewClient
	{
		public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
		{
			if (request?.Url is not { } uri || uri.Host == "127.0.0.1")
			{
				return false;
			}
			activity.OpenExternally(uri);
			return true;
		}

		public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
		{
			// Large pages can exhaust the renderer. Rebuild the view instead of losing the loaded files.
			activity.Recreate();
			return true;
		}
	}

	private sealed class InsetsListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
	{
		public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				global::Android.Graphics.Insets area = insets.GetInsets(
					WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
				v.SetPadding(area.Left, area.Top, area.Right, area.Bottom);
				return WindowInsets.Consumed!;
			}
			return insets;
		}
	}
}
