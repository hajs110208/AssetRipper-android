using Android.Content;

namespace AssetRipper.GUI.Android;

internal sealed class DismissListener(Action action) : Java.Lang.Object, IDialogInterfaceOnDismissListener
{
	public void OnDismiss(IDialogInterface? dialog) => action();
}
