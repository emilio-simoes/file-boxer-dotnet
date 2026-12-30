using Avalonia.Controls;
using Avalonia.Threading;

namespace FileBoxer.Desktop.Views.Dialogs;

internal static class FocusExtensions {
    /// <summary>Lets the user type right after a dialog opens.</summary>
    public static void FocusAndSelect(this TextBox box) {
        Dispatcher.UIThread.Post(() => {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Loaded);
    }
}
