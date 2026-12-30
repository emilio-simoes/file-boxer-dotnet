using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FileBoxer.Desktop.ViewModels;

namespace FileBoxer.Desktop.Views;

/// <summary>The box to change a name in the list. Enter and losing the focus accept it, and Escape discards it.</summary>
internal sealed class RenameBox : TextBox {
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible && DataContext is EntryViewModel) {
            Dispatcher.UIThread.Post(() => {
                Focus();
                // Most of the time the extension stays the same.
                SelectionStart = 0;
                SelectionEnd = Path.GetFileNameWithoutExtension(Text)?.Length ?? 0;
            }, DispatcherPriority.Loaded);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.Key is Key.Enter or Key.Escape) {
            e.Handled = true;
            End(e.Key == Key.Enter);
            return;
        }

        base.OnKeyDown(e);
        // Keys such as Delete and Ctrl+A must not reach the list.
        e.Handled = true;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e) {
        base.OnLostFocus(e);
        End(true);
    }

    private void End(bool accept) {
        if (DataContext is EntryViewModel { IsRenaming: true } entry &&
            this.FindAncestorOfType<DiskView>()?.DataContext is DiskViewModel disk) {
            _ = disk.EndRenameAsync(entry, accept);
        }
    }
}
