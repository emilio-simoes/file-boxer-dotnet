using Avalonia.Controls;

namespace FileBoxer.Desktop.Views.Dialogs;

/// <summary>The view of <see cref="ViewModels.Dialogs.PasswordViewModel"/>.</summary>
internal sealed partial class PasswordView : UserControl {
    public PasswordView() {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => First.FocusAndSelect();
    }
}
