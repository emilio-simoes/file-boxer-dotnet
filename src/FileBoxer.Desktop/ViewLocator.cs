using Avalonia.Controls;
using Avalonia.Controls.Templates;
using FileBoxer.Desktop.ViewModels;
using FileBoxer.Desktop.ViewModels.Dialogs;
using FileBoxer.Desktop.Views;
using FileBoxer.Desktop.Views.Dialogs;

namespace FileBoxer.Desktop;

/// <summary>Chooses the view of each view model.</summary>
internal sealed class ViewLocator : IDataTemplate {
    private static readonly Dictionary<Type, Func<Control>> Views = new() {
        [typeof(DiskViewModel)] = () => new DiskView(),
        [typeof(AboutViewModel)] = () => new AboutView(),
        [typeof(ChangePasswordViewModel)] = () => new ChangePasswordView(),
        [typeof(DiskPropertiesViewModel)] = () => new DiskPropertiesView(),
        [typeof(EntryPropertiesViewModel)] = () => new EntryPropertiesView(),
        [typeof(ErrorReportViewModel)] = () => new ErrorReportView(),
        [typeof(InputViewModel)] = () => new InputView(),
        [typeof(MessageViewModel)] = () => new MessageView(),
        [typeof(NewDiskViewModel)] = () => new NewDiskView(),
        [typeof(OptionsViewModel)] = () => new OptionsView(),
        [typeof(PasswordViewModel)] = () => new PasswordView(),
        [typeof(SearchViewModel)] = () => new SearchView(),
        [typeof(SelectFolderViewModel)] = () => new SelectFolderView()
    };

    public Control? Build(object? param) {
        return param is null ? null : Views[param.GetType()]();
    }

    public bool Match(object? data) {
        return data is not null && Views.ContainsKey(data.GetType());
    }
}
