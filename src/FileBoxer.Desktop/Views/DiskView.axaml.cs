using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using FileBoxer.Desktop.Controls;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels;

namespace FileBoxer.Desktop.Views;

/// <summary>The view of a disk. The code here handles the keyboard, dragging and the different ways to show the list.</summary>
internal sealed partial class DiskView : UserControl {
    public static readonly AttachedProperty<bool> IsDimmedProperty = AvaloniaProperty.RegisterAttached<DiskView, Control, bool>("IsDimmed");

    internal static readonly DataFormat<DraggedEntries> EntriesFormat = DataFormat.CreateInProcessFormat<DraggedEntries>("fileboxer-entries");

    private const double DragThreshold = 5;

    private PointerPressedEventArgs? _press;
    private EntryViewModel? _entryToSelect;
    private Control? _dropTarget;
    private MainViewModel? _main;

    public DiskView() {
        InitializeComponent();
        List.SelectionChanged += (_, _) => ViewModel?.OnSelectionChanged();
        List.DoubleTapped += OnDoubleTapped;
        // The list uses the pointer and keys such as Enter to select items, so these handlers must see the events before it.
        List.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        List.AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        List.AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        List.AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
        foreach (Control target in new Control[] { List, Tree }) {
            DragDrop.AddDragOverHandler(target, OnDragOver);
            DragDrop.AddDragLeaveHandler(target, (_, _) => Highlight(null));
            DragDrop.AddDropHandler(target, OnDrop);
        }

        HeaderGrid.LayoutUpdated += (_, _) => UpdateColumns();
    }

    private DiskViewModel? ViewModel => DataContext as DiskViewModel;

    public static bool GetIsDimmed(Control control) {
        return control.GetValue(IsDimmedProperty);
    }

    public static void SetIsDimmed(Control control, bool value) {
        control.SetValue(IsDimmedProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        _main = TopLevel.GetTopLevel(this)?.DataContext as MainViewModel;
        if (_main is not null) {
            _main.PropertyChanged += OnMainChanged;
        }

        ApplySettings();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        if (_main is not null) {
            _main.PropertyChanged -= OnMainChanged;
        }
    }

    private void OnMainChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
        if (string.IsNullOrEmpty(e.PropertyName)) {
            ApplySettings();
        }
    }

    private void ApplySettings() {
        ViewMode mode = _main?.ViewMode ?? ViewMode.Details;
        bool showTree = _main?.ShowFolderTree ?? true;
        Tree.IsVisible = showTree;
        TreeSplitter.IsVisible = showTree;
        Header.IsVisible = mode == ViewMode.Details;
        (string template, string panel, bool scrollsSideways) = mode switch {
            ViewMode.LargeIcons => ("LargeIconsTemplate", "WrapPanel", false),
            ViewMode.SmallIcons => ("SmallIconsTemplate", "WrapPanel", false),
            ViewMode.List       => ("SmallIconsTemplate", "SidewaysPanel", true),
            ViewMode.Tiles      => ("TilesTemplate", "WrapPanel", false),
            _                   => ("DetailsTemplate", "RowsPanel", false)
        };

        IDataTemplate newTemplate = (IDataTemplate)Resources[template]!;
        ITemplate<Panel?> newPanel = (ITemplate<Panel?>)Resources[panel]!;
        if (List.ItemTemplate == newTemplate && List.ItemsPanel == newPanel) {
            return;
        }

        List.ItemTemplate = newTemplate;
        List.ItemsPanel = newPanel;
        // Panels only wrap in the direction that does not scroll.
        ScrollViewer.SetHorizontalScrollBarVisibility(List, scrollsSideways ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto :
            Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(List, scrollsSideways ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled :
            Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
    }

    /// <summary>Gives the rows the widths of the header, where every column but the last is followed by a splitter.</summary>
    private void UpdateColumns() {
        double[] widths = [.. HeaderGrid.ColumnDefinitions.Chunk(2).Select(pair => pair.Sum(column => column.ActualWidth))];
        if (!ColumnsPanel.GetWidths(List).SequenceEqual(widths)) {
            ColumnsPanel.SetWidths(List, widths);
        }
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e) {
        if (GetEntry(e.Source) is { IsRenaming: false } entry) {
            ViewModel!.OpenCommand.Execute(entry);
        }
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e) {
        // In the box to rename, the keys edit the text.
        if (ViewModel is not { } disk || e.Source is TextBox) {
            return;
        }

        System.Windows.Input.ICommand? command = (e.Key, e.KeyModifiers) switch {
            (Key.Enter, KeyModifiers.None)    => disk.OpenCommand,
            (Key.Back, KeyModifiers.None)     => disk.GoUpCommand,
            (Key.Left, KeyModifiers.Alt)      => disk.GoBackCommand,
            (Key.Right, KeyModifiers.Alt)     => disk.GoForwardCommand,
            (Key.F2, KeyModifiers.None)       => disk.BeginRenameCommand,
            (Key.Delete, KeyModifiers.None)   => disk.IsInRecycleBin ? disk.DeleteCommand : disk.RecycleCommand,
            (Key.Delete, KeyModifiers.Shift)  => disk.DeleteCommand,
            (Key.X, KeyModifiers.Control)     => disk.CutCommand,
            (Key.C, KeyModifiers.Control)     => disk.CopyCommand,
            (Key.V, KeyModifiers.Control)     => disk.PasteCommand,
            (Key.A, KeyModifiers.Control)     => disk.SelectAllCommand,
            _                                 => null
        };

        if (command is not null) {
            e.Handled = true;
            if (command.CanExecute(null)) {
                command.Execute(null);
            }
        }
    }

    // Dragging

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e) {
        _press = null;
        _entryToSelect = null;
        if (!e.GetCurrentPoint(List).Properties.IsLeftButtonPressed || GetEntry(e.Source) is not { IsRenaming: false } entry ||
            e.Source is TextBox) {
            return;
        }

        _press = e;
        // Pressing one of several selected entries must keep the selection, because it can be the start of dragging all of them.
        if (ViewModel!.Selection.Count > 1 && ViewModel.Selection.Contains(entry) && e.KeyModifiers == KeyModifiers.None && e.ClickCount == 1) {
            e.Handled = true;
            _entryToSelect = entry;
            List.Focus();
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e) {
        // Nothing was dragged, so it was a normal click.
        if (_press is not null && _entryToSelect is { } entry) {
            List.SelectedItem = entry;
        }

        _press = null;
        _entryToSelect = null;
    }

    private async void OnPointerMoved(object? sender, PointerEventArgs e) {
        if (_press is not { } press || ViewModel is not { IsInRecycleBin: false } disk) {
            return;
        }

        Point distance = e.GetPosition(List) - press.GetPosition(List);
        if (Math.Abs(distance.X) < DragThreshold && Math.Abs(distance.Y) < DragThreshold) {
            return;
        }

        _press = null;
        DiskPath[] paths = [.. disk.Selection.Select(entry => entry.Entry.Path)];
        if (paths.Length > 0) {
            DataTransfer data = new();
            data.Add(DataTransferItem.Create(EntriesFormat, new DraggedEntries(disk, paths)));
            await DragDrop.DoDragDropAsync(press, data, DragDropEffects.Move | DragDropEffects.Copy);
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e) {
        e.Handled = true;
        (Control? control, DiskPath? target) = FindDropTarget(sender, e);
        e.DragEffects = GetEffect(e, target);
        Highlight(e.DragEffects == DragDropEffects.None ? null : control);
    }

    private async void OnDrop(object? sender, DragEventArgs e) {
        e.Handled = true;
        Highlight(null);
        DiskPath? path = FindDropTarget(sender, e).Path;
        // Some systems drop things even where it was not allowed.
        DragDropEffects effect = GetEffect(e, path);
        if (effect == DragDropEffects.None || path is not { } target || ViewModel is not { } disk) {
            return;
        }

        if (e.DataTransfer.TryGetValue(EntriesFormat) is { } dragged) {
            await disk.TransferAsync(dragged.Source, dragged.Paths, target, effect == DragDropEffects.Move);
        } else if (e.DataTransfer.TryGetFiles() is { } files) {
            await disk.ImportAsync([.. files.Select(file => file.TryGetLocalPath()).OfType<string>()], target);
        }
    }

    /// <summary>Tells what happens if something is dropped: entries are moved, or copied with Ctrl, and files of the computer are added.</summary>
    private DragDropEffects GetEffect(DragEventArgs e, DiskPath? target) {
        if (target is not { } path || ViewModel is not { Disk.IsReadOnly: false }) {
            return DragDropEffects.None;
        }

        if (e.DataTransfer.TryGetValue(EntriesFormat) is not { } dragged) {
            return e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        if (dragged.Source == ViewModel && dragged.Paths.Any(source => source == path || path.IsDescendantOf(source))) {
            return DragDropEffects.None;
        }

        return e.KeyModifiers.HasFlag(KeyModifiers.Control) ? DragDropEffects.Copy : DragDropEffects.Move;
    }

    private (Control? Control, DiskPath? Path) FindDropTarget(object? sender, DragEventArgs e) {
        if (sender == Tree) {
            TreeViewItem? item = (e.Source as Visual)?.FindAncestorOfType<TreeViewItem>(true);
            return item?.DataContext is DirectoryNodeViewModel node ? (item, node.Path) : (null, null);
        }

        if (GetEntry(e.Source) is { IsDirectory: true, IsRecycled: false } entry) {
            return ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true), entry.Entry.Path);
        }

        return ViewModel is { IsInRecycleBin: false } disk ? (null, disk.Location.Path) : (null, null);
    }

    private void Highlight(Control? target) {
        if (_dropTarget != target) {
            _dropTarget?.Classes.Remove("drop");
            target?.Classes.Add("drop");
            _dropTarget = target;
        }
    }

    private static EntryViewModel? GetEntry(object? source) {
        return (source as Visual)?.FindAncestorOfType<ListBoxItem>(true)?.DataContext as EntryViewModel;
    }

    /// <summary>What is being dragged.</summary>
    internal sealed record DraggedEntries(DiskViewModel Source, IReadOnlyList<DiskPath> Paths);
}
