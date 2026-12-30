using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using FileBoxer.Desktop.ViewModels.Dialogs;

namespace FileBoxer.Desktop.Views;

/// <summary>The window of every dialog. The view model decides the contents.</summary>
internal sealed partial class DialogWindow : Window {
    private readonly DialogViewModel? _dialog;

    // The XAML tools need a constructor without parameters.
    public DialogWindow() {
        InitializeComponent();
    }

    public DialogWindow(DialogViewModel dialog) : this() {
        _dialog = dialog;
        DataContext = dialog;
        dialog.CloseRequested += OnCloseRequested;
    }

    protected override void OnOpened(EventArgs e) {
        base.OnOpened(e);
        if (CanResize) {
            // From here on, the user decides the size. The other dialogs keep following their contents.
            Size size = ClientSize;
            SizeToContent = SizeToContent.Manual;
            Width = size.Width;
            Height = size.Height;
            MinWidth = size.Width;
            MinHeight = Math.Min(size.Height, 300);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if (e is { Handled: false, Key: Key.Escape }) {
            e.Handled = true;
            Close();
        }
    }

    protected override void OnClosed(EventArgs e) {
        base.OnClosed(e);
        if (_dialog is not null) {
            _dialog.CloseRequested -= OnCloseRequested;
            // The view model must also know when the window was closed with its own button.
            _dialog.Close();
        }
    }

    private void OnCloseRequested(object? sender, EventArgs e) {
        Close();
    }
}
