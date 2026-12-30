using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.Views;
using FileBoxer.FileSystem;

namespace FileBoxer.Desktop.Tests;

/// <summary>Uses the window as a person would, with the mouse and the keyboard.</summary>
public class InteractionTests : DesktopTest {
    private MainWindow _window = null!;

    private DiskView View => _window.GetVisualDescendants().OfType<DiskView>().Single();

    private ListBox List => View.FindControl<ListBox>("List")!;

    private async Task ShowAsync() {
        await OpenSampleAsync();
        _window = new MainWindow(Settings) { DataContext = Main };
        _window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    private ListBoxItem Item(string name) {
        Dispatcher.UIThread.RunJobs();
        return List.GetVisualDescendants().OfType<ListBoxItem>().Single(item => ((ViewModels.EntryViewModel)item.DataContext!).Name == name);
    }

    private Point Centre(Visual visual) {
        // The text is at the start, and the name is what a person presses.
        return visual.TranslatePoint(new Point(40, visual.Bounds.Height / 2), _window)!.Value;
    }

    private void Click(Visual visual, RawInputModifiers modifiers = RawInputModifiers.None) {
        _window.MouseDown(Centre(visual), MouseButton.Left, modifiers);
        _window.MouseUp(Centre(visual), MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None) {
        _window.KeyPressQwerty(key, modifiers);
        _window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private void Drop(Visual target, DataTransfer data, RawInputModifiers modifiers = RawInputModifiers.None) {
        Point point = Centre(target);
        DragDropEffects effects = DragDropEffects.Move | DragDropEffects.Copy;
        foreach (RawDragEventType type in new[] { RawDragEventType.DragEnter, RawDragEventType.DragOver, RawDragEventType.Drop }) {
            _window.DragDrop(point, type, data, effects, modifiers);
        }
    }

    private static async Task WaitAsync(Func<bool> condition) {
        for (int i = 0; i < 200 && !condition(); i++) {
            await Task.Delay(10);
        }

        Assert.That(condition(), "It did not happen in time");
    }

    [AvaloniaTest]
    public async Task Clicking_selects_and_double_clicking_opens() {
        await ShowAsync();
        Click(Item("notes.txt"));
        Click(Item("song.mp3"), RawInputModifiers.Control);
        Assert.That(Disk.Selection.Select(entry => entry.Name), Is.EquivalentTo(new[] { "notes.txt", "song.mp3" }));
        Assert.That(Disk.Status, Does.StartWith("2 selected"));
        Point photos = Centre(Item("Photos"));
        for (int i = 0; i < 2; i++) {
            _window.MouseDown(photos, MouseButton.Left);
            _window.MouseUp(photos, MouseButton.Left);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.That(Disk.Address, Is.EqualTo("/Photos"));
    }

    [AvaloniaTest]
    public async Task The_keyboard_opens_goes_up_and_selects() {
        await ShowAsync();
        Click(Item("Photos"));
        Press(PhysicalKey.Enter);
        Assert.That(Disk.Address, Is.EqualTo("/Photos"));
        Click(Item("beach.jpg"));
        Press(PhysicalKey.Backspace);
        Assert.That(Disk.Address, Is.EqualTo("/"));
        Click(Item("notes.txt"));
        Press(PhysicalKey.A, RawInputModifiers.Control);
        Assert.That(Disk.Selection, Has.Count.EqualTo(4));
    }

    [AvaloniaTest]
    public async Task Renaming_in_the_list() {
        await ShowAsync();
        Click(Item("notes.txt"));
        Press(PhysicalKey.F2);
        // Only the name without the extension is selected, so typing replaces just that.
        _window.KeyTextInput("list");
        Press(PhysicalKey.Enter);
        Assert.That(Names(), Does.Contain("list.txt").And.Not.Contain("notes.txt"));
        Click(Item("list.txt"));
        Press(PhysicalKey.F2);
        Press(PhysicalKey.Delete);
        Press(PhysicalKey.Escape);
        Assert.That(Names(), Does.Contain("list.txt"), "Delete edits the text and Escape discards it");
        Assert.That(Dialogs.Shown, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Delete_recycles_and_shift_deletes() {
        await ShowAsync();
        Dialogs.AnswerYes();
        Click(Item("notes.txt"));
        Press(PhysicalKey.Delete);
        await WaitAsync(() => !Names().Contains("notes.txt"));
        Assert.That(Disk.Disk.RecycleBin.List(), Has.Count.EqualTo(1));
        await WaitAsync(() => !Disk.Operations.IsBusy);
        Click(Item("song.mp3"));
        Press(PhysicalKey.Delete, RawInputModifiers.Shift);
        await WaitAsync(() => !Names().Contains("song.mp3"));
        Assert.That(Disk.Disk.RecycleBin.List(), Has.Count.EqualTo(1));
    }

    [AvaloniaTest]
    public async Task Keys_in_the_address_do_not_change_files() {
        await ShowAsync();
        Click(Item("notes.txt"));
        TextBox address = View.FindControl<TextBox>("AddressBox")!;
        address.Focus();
        address.SelectAll();
        Press(PhysicalKey.Delete);
        Assert.That(Dialogs.Shown, Is.Empty);
        _window.KeyTextInput("/Photos");
        Press(PhysicalKey.Enter);
        Assert.That(Names(), Does.Contain("beach.jpg"));
    }

    [AvaloniaTest]
    public async Task Pressing_one_of_several_selected_entries_only_selects_it_when_released() {
        await ShowAsync();
        Click(Item("notes.txt"));
        Click(Item("song.mp3"), RawInputModifiers.Control);
        Point notes = Centre(Item("notes.txt"));
        _window.MouseDown(notes, MouseButton.Left);
        Assert.That(Disk.Selection, Has.Count.EqualTo(2), "It could be the start of dragging both");
        _window.MouseUp(notes, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.That(Disk.Selection.Select(entry => entry.Name), Is.EqualTo(new[] { "notes.txt" }));
    }

    [AvaloniaTest]
    public async Task Dropping_entries_on_a_folder_moves_or_copies_them() {
        await ShowAsync();
        DataTransfer data = new();
        data.Add(DataTransferItem.Create(DiskView.EntriesFormat, new DiskView.DraggedEntries(Disk, ["/notes.txt"])));
        Drop(Item("Photos"), data, RawInputModifiers.Control);
        await WaitAsync(() => Files.FileExists("/Photos/notes.txt") && !Disk.Operations.IsBusy);
        Assert.That(Files.FileExists("/notes.txt"), "Control copies");
        Drop(Item("Music"), data);
        await WaitAsync(() => Files.FileExists("/Music/notes.txt") && !Disk.Operations.IsBusy);
        Assert.That(Files.FileExists("/notes.txt"), Is.False);
    }

    [AvaloniaTest]
    public async Task A_folder_cannot_be_dropped_inside_itself() {
        await ShowAsync();
        DataTransfer data = new();
        data.Add(DataTransferItem.Create(DiskView.EntriesFormat, new DiskView.DraggedEntries(Disk, ["/Photos"])));
        Drop(Item("Photos"), data);
        await WaitAsync(() => !Disk.Operations.IsBusy);
        Assert.That(Files.DirectoryExists("/Photos/Photos"), Is.False);
        Assert.That(Dialogs.Shown, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Dropping_files_of_the_computer_adds_them() {
        await ShowAsync();
        Avalonia.Platform.Storage.IStorageFile? file =
            await _window.StorageProvider.TryGetFileFromPathAsync(new Uri(CreateHostFile("dropped.txt")));
        Assume.That(file, Is.Not.Null, "The platform without a screen cannot give files");
        DataTransfer data = new();
        data.Add(DataTransferItem.CreateFile(file));
        Drop(Item("Music"), data);
        await WaitAsync(() => Files.FileExists("/Music/dropped.txt") && !Disk.Operations.IsBusy);
    }

    [AvaloniaTest]
    public async Task The_menus_list_recent_files_and_open_disks() {
        await ShowAsync();
        await Main.CloseDiskCommand.ExecuteAsync(null);
        Menu menu = _window.GetVisualDescendants().OfType<Menu>().Single();
        MenuItem recent = OpenList(menu.Items.OfType<MenuItem>().First(), Settings.Current.RecentFiles);
        Assert.That(recent.Header, Is.EqualTo(DiskFile));
        recent.Command!.Execute(recent.CommandParameter);
        await WaitAsync(() => Main.HasDisk);
        MenuItem open = OpenList(menu.Items.OfType<MenuItem>().ElementAt(6), Main.Disks);
        Assert.That(open.Header, Is.EqualTo(DiskFile));
        Main.ActiveDisk = null;
        open.Command!.Execute(open.CommandParameter);
        Assert.That(Disk.FilePath, Is.EqualTo(DiskFile));
        return;

        static MenuItem OpenList(MenuItem top, object source) {
            top.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            MenuItem list = top.Items.OfType<MenuItem>().Single(item => item.ItemsSource == source);
            list.IsSubMenuOpen = true;
            Dispatcher.UIThread.RunJobs();
            MenuItem result = (MenuItem)list.ContainerFromIndex(0)!;
            top.IsSubMenuOpen = false;
            return result;
        }
    }

    [AvaloniaTest]
    public async Task Columns_sort_when_pressed_and_follow_the_header() {
        await ShowAsync();
        Grid header = View.FindControl<Grid>("HeaderGrid")!;
        Click(header.Children.OfType<Button>().ElementAt(1));
        Assert.That(Disk.SortColumn, Is.EqualTo(ViewModels.SortColumn.Size));
        header.ColumnDefinitions[2].Width = new GridLength(200);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        Control cells = Item("notes.txt").GetVisualDescendants().OfType<Controls.ColumnsPanel>().Single();
        Assert.That(cells.GetVisualChildren().ElementAt(1).Bounds.Width, Is.EqualTo(200 - 16 + 1).Within(1));
    }

    [AvaloniaTest]
    public async Task Changing_tabs_keeps_each_disk_in_its_place() {
        await ShowAsync();
        ViewModels.DiskViewModel first = Disk;
        Click(Item("notes.txt"));
        CreateDiskFile(Path.Combine(Folder, "b.fbox"));
        await Main.OpenAsync(Path.Combine(Folder, "b.fbox"));
        Disk.Navigate(new ViewModels.DiskLocation("/Photos"));
        Dispatcher.UIThread.RunJobs();
        Main.ActiveDisk = first;
        Dispatcher.UIThread.RunJobs();
        Assert.That(first.Selection.Select(entry => entry.Name), Is.EqualTo(new[] { "notes.txt" }));
        Assert.That(View.DataContext, Is.SameAs(first));
        Assert.That(Main.Disks[1].Address, Is.EqualTo("/Photos"));
    }

    [AvaloniaTest]
    public async Task A_large_directory_only_creates_visible_rows() {
        await ShowAsync();
        using (DiskTransaction transaction = Disk.Disk.BeginTransaction()) {
            for (int i = 0; i < 3000; i++) {
                Files.WriteAllText($"/Music/{i}.txt", "x");
            }

            transaction.Commit();
        }

        Disk.Navigate(new ViewModels.DiskLocation("/Music"));
        Dispatcher.UIThread.RunJobs();
        Assert.That(List.GetVisualDescendants().OfType<ListBoxItem>().Count(), Is.InRange(5, 200));
    }

    [AvaloniaTest]
    public async Task Closing_the_window_saves_its_size_and_closes_the_disks() {
        await ShowAsync();
        _window.Width = 900;
        Dispatcher.UIThread.RunJobs();
        _window.Close();
        await WaitAsync(() => !_window.IsVisible);
        Assert.That(Settings.Current.WindowWidth, Is.EqualTo(900));
        using VirtualDisk disk = VirtualDisk.Open(DiskFile);
        Assert.That(disk.Files.Exists("/notes.txt"));
    }
}
