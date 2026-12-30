using Avalonia.Controls;

namespace FileBoxer.Desktop.Views.Dialogs;

/// <summary>The view of <see cref="ViewModels.Dialogs.InputViewModel"/>.</summary>
internal sealed partial class InputView : UserControl {
    public InputView() {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => First.FocusAndSelect();
    }
}
