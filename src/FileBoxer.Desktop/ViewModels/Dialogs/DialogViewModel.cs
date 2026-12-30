using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace FileBoxer.Desktop.ViewModels.Dialogs;

/// <summary>The base of the dialogs.</summary>
internal abstract partial class DialogViewModel : ViewModelBase {
    /// <summary>Occurs when the dialog must be closed.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Gets the title of the window.</summary>
    public abstract string Title { get; }

    /// <summary>Gets a value indicating whether the window can change its size.</summary>
    public virtual bool CanResize => false;

    /// <summary>Gets a value indicating whether the user finished the dialog, instead of cancelling it.</summary>
    public bool IsAccepted { get; private set; }

    /// <summary>Gets or sets the explanation of what is wrong with the values.</summary>
    [ObservableProperty]
    public partial string Error { get; protected set; } = "";

    [RelayCommand]
    public void Close() {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    protected void CloseAccepted() {
        IsAccepted = true;
        Close();
    }
}
