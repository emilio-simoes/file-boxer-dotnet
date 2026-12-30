using Avalonia.Controls;

namespace FileBoxer.Desktop.Views.Dialogs;

/// <summary>The view of <see cref="ViewModels.Dialogs.SearchViewModel"/>.</summary>
internal sealed partial class SearchView : UserControl {
    public SearchView() {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => First.FocusAndSelect();
        ResultList.DoubleTapped += (_, _) => (DataContext as ViewModels.Dialogs.SearchViewModel)?.OpenFolderCommand.Execute(null);
    }
}
