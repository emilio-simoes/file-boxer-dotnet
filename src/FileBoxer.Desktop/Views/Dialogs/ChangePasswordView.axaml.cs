using Avalonia.Controls;

namespace FileBoxer.Desktop.Views.Dialogs;

/// <summary>The view of <see cref="ViewModels.Dialogs.ChangePasswordViewModel"/>.</summary>
internal sealed partial class ChangePasswordView : UserControl {
    public ChangePasswordView() {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => First.FocusAndSelect();
    }
}
