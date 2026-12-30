using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels;

namespace FileBoxer.Desktop.Views;

/// <summary>The main window. The code here only connects system events to the view model.</summary>
internal sealed partial class MainWindow : Window {
    private readonly ISettingsStore? _settings;
    private bool _canClose;

    // The XAML tools need a constructor without parameters.
    public MainWindow() {
        InitializeComponent();
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDropHandler(this, OnDrop);
    }

    public MainWindow(ISettingsStore settings) : this() {
        _settings = settings;
        Width = Math.Max(settings.Current.WindowWidth, MinWidth);
        Height = Math.Max(settings.Current.WindowHeight, MinHeight);
        WindowState = settings.Current.IsWindowMaximized ? WindowState.Maximized : WindowState.Normal;
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    protected override void OnDataContextChanged(EventArgs e) {
        base.OnDataContextChanged(e);
        if (ViewModel is { } viewModel) {
            viewModel.ExitRequested += (_, _) => Close();
            viewModel.Log.Entries.CollectionChanged += OnLogChanged;
        }
    }

    protected override async void OnClosing(WindowClosingEventArgs e) {
        base.OnClosing(e);
        if (_canClose || e.Cancel) {
            return;
        }

        // Operations must stop before the disks are closed, so the window waits for them.
        e.Cancel = true;
        SaveState();
        if (ViewModel is { } viewModel) {
            await viewModel.ShutdownAsync();
        }

        _canClose = true;
        Close();
    }

    private static List<string> GetFiles(DragEventArgs e) {
        return [.. (e.DataTransfer.TryGetFiles() ?? []).Select(file => file.TryGetLocalPath()).OfType<string>()];
    }

    private static bool IsDisk(string path) {
        return path.EndsWith(VirtualDisk.FileExtension, StringComparison.OrdinalIgnoreCase);
    }

    private void OnDragOver(object? sender, DragEventArgs e) {
        // The view of a disk handles what is dropped on it before this.
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private async void OnDrop(object? sender, DragEventArgs e) {
        foreach (string path in GetFiles(e).Where(IsDisk)) {
            await ViewModel!.OpenAsync(path);
        }
    }

    private void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        if (LogList.IsEffectivelyVisible && LogList.ItemCount > 0) {
            LogList.ScrollIntoView(LogList.ItemCount - 1);
        }
    }

    private void SaveState() {
        bool isMaximized = WindowState == WindowState.Maximized;
        _settings?.Update(current => current with {
            IsWindowMaximized = isMaximized,
            WindowWidth = isMaximized ? current.WindowWidth : Width,
            WindowHeight = isMaximized ? current.WindowHeight : Height
        });
    }
}
