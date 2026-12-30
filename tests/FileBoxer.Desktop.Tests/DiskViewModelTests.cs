using Avalonia.Headless.NUnit;
using FileBoxer.Desktop.ViewModels;
using FileBoxer.Desktop.ViewModels.Dialogs;
using FileBoxer.FileSystem;

namespace FileBoxer.Desktop.Tests;

public class DiskViewModelTests : DesktopTest {
    private async Task<DiskViewModel> OpenSecondAsync() {
        string path = Path.Combine(Folder, "second.fbox");
        CreateDiskFile(path);
        DiskViewModel first = Disk;
        await Main.OpenAsync(path);
        return first;
    }

    [AvaloniaTest]
    public async Task Navigation_has_a_history() {
        await OpenSampleAsync();
        Assert.That(Disk.GoUpCommand.CanExecute(null), Is.False);
        await Disk.OpenCommand.ExecuteAsync(Disk.Entries.Single(entry => entry.Name == "Photos"));
        Disk.Address = "/Photos/2024";
        await Disk.GoToAddressCommand.ExecuteAsync(null);
        Assert.That(Names(), Is.EqualTo(new[] { "snow.png" }));
        Disk.GoBackCommand.Execute(null);
        Assert.That(Disk.Address, Is.EqualTo("/Photos"));
        Disk.GoForwardCommand.Execute(null);
        Assert.That(Names(), Is.EqualTo(new[] { "snow.png" }));
        Disk.GoUpCommand.Execute(null);
        Disk.GoUpCommand.Execute(null);
        Assert.That(Disk.Address, Is.EqualTo("/"));
        Assert.That(Disk.GoForwardCommand.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task An_address_that_does_not_exist_shows_an_error() {
        await OpenSampleAsync();
        Disk.Address = "/nowhere";
        await Disk.GoToAddressCommand.ExecuteAsync(null);
        Assert.That(Dialogs.Errors, Has.Exactly(1).Items);
        Assert.That(Disk.Address, Is.EqualTo("/"));
    }

    [AvaloniaTest]
    public async Task The_address_of_a_file_selects_it() {
        await OpenSampleAsync();
        Disk.Address = "/Photos/beach.jpg";
        await Disk.GoToAddressCommand.ExecuteAsync(null);
        Assert.That(Disk.Selection.Single().Name, Is.EqualTo("beach.jpg"));
    }

    [AvaloniaTest]
    public async Task Selecting_a_node_shows_it_and_the_other_way_around() {
        await OpenSampleAsync();
        DirectoryNodeViewModel root = (DirectoryNodeViewModel)Disk.Nodes[0];
        Disk.SelectedNode = root.Children.Single(node => node.Name == "Photos");
        Assert.That(Disk.Address, Is.EqualTo("/Photos"));
        Disk.SelectedNode = Disk.Nodes[1];
        Assert.That(Disk.IsInRecycleBin);
        Assert.That(Disk.AddFilesCommand.CanExecute(null), Is.False);
        Disk.GoUpCommand.Execute(null);
        Assert.That(Disk.SelectedNode, Is.SameAs(root));
    }

    [AvaloniaTest]
    public async Task Sorting_keeps_directories_first_and_the_selection() {
        await OpenSampleAsync();
        Select("notes.txt");
        Disk.SortCommand.Execute(SortColumn.Size);
        Assert.That(Names(), Is.EqualTo(new[] { "Music", "Photos", "notes.txt", "song.mp3" }));
        Disk.SortCommand.Execute(SortColumn.Size);
        Assert.That(Names(), Is.EqualTo(new[] { "Music", "Photos", "song.mp3", "notes.txt" }));
        Assert.That(Disk.Selection.Single().Name, Is.EqualTo("notes.txt"));
    }

    [AvaloniaTest]
    public async Task Importing_asks_before_replacing() {
        await OpenSampleAsync();
        string source = CreateHostFile("notes.txt", "new");
        Dialogs.Files.Enqueue(source);
        await Disk.AddFilesCommand.ExecuteAsync(null);
        Assert.That(Files.ReadAllText("/notes.txt"), Is.EqualTo("Remember the milk"));
        Dialogs.AnswerYes();
        await Disk.ImportAsync([source], "/");
        Assert.That(Files.ReadAllText("/notes.txt"), Is.EqualTo("new"));
    }

    [AvaloniaTest]
    public async Task Exporting_a_folder() {
        await OpenSampleAsync();
        string target = Directory.CreateDirectory(Path.Combine(Folder, "out")).FullName;
        Select("Photos", "notes.txt");
        Dialogs.Files.Enqueue(target);
        await Disk.ExportCommand.ExecuteAsync(null);
        Assert.That(File.Exists(Path.Combine(target, "Photos", "2024", "snow.png")));
        Assert.That(File.Exists(Path.Combine(target, "notes.txt")));
    }

    [AvaloniaTest]
    public async Task Creating_and_renaming() {
        await OpenSampleAsync();
        Dialogs.AnswerYes(dialog => {
            ((InputViewModel)dialog).Value = "Work";
            ((InputViewModel)dialog).AcceptCommand.Execute(null);
        });
        await Disk.CreateFolderCommand.ExecuteAsync(null);
        Assert.That(Disk.Selection.Single().Name, Is.EqualTo("Work"));
        Disk.BeginRenameCommand.Execute(null);
        EntryViewModel entry = Disk.Selection[0];
        entry.NewName = "Job";
        await Disk.EndRenameAsync(entry, true);
        Assert.That(Names(), Does.Contain("Job").And.Not.Contain("Work"));
        entry = Disk.Selection.Single();
        Disk.BeginRenameCommand.Execute(null);
        entry.NewName = "Music";
        await Disk.EndRenameAsync(entry, true);
        Assert.That(Dialogs.Errors.Single(), Does.Contain("already exists"));
        Assert.That(Names(), Does.Contain("Job"));
    }

    [AvaloniaTest]
    public async Task Recycling_and_restoring() {
        await OpenSampleAsync();
        Dialogs.AnswerYes();
        Select("notes.txt", "Photos");
        await Disk.RecycleCommand.ExecuteAsync(null);
        Assert.That(Names(), Is.EqualTo(new[] { "Music", "song.mp3" }));
        Files.WriteAllText("/notes.txt", "another");
        Disk.Address = "recycle bin";
        await Disk.GoToAddressCommand.ExecuteAsync(null);
        Assert.That(Disk.Entries, Has.Count.EqualTo(2));
        Disk.SelectAllCommand.Execute(null);
        await Disk.RestoreCommand.ExecuteAsync(null);
        Assert.That(Disk.Entries, Is.Empty);
        Disk.GoUpCommand.Execute(null);
        Assert.That(Names(), Is.EquivalentTo(new[] { "Music", "Photos", "notes.txt", "notes (2).txt", "song.mp3" }));
        Assert.That(Files.ReadAllText("/notes.txt"), Is.EqualTo("another"));
    }

    [AvaloniaTest]
    public async Task Deleting_only_happens_after_confirming() {
        await OpenSampleAsync();
        Select("notes.txt");
        await Disk.DeleteCommand.ExecuteAsync(null);
        Assert.That(Names(), Does.Contain("notes.txt"));
        Files.SetAttributes("/notes.txt", EntryAttributes.ReadOnly);
        int questions = Dialogs.Shown.Count;
        Dialogs.AnswerYes();
        Select("notes.txt");
        await Disk.DeleteCommand.ExecuteAsync(null);
        Assert.That(Names(), Does.Not.Contain("notes.txt"));
        Assert.That(Dialogs.Shown, Has.Count.EqualTo(questions + 2), "Read-only files need a second answer");
    }

    [AvaloniaTest]
    public async Task Cutting_copying_and_pasting() {
        await OpenSampleAsync();
        Assert.That(Disk.PasteCommand.CanExecute(null), Is.False);
        Select("notes.txt");
        Disk.CopyCommand.Execute(null);
        await Disk.PasteCommand.ExecuteAsync(null);
        Assert.That(Names(), Does.Contain("notes (2).txt"));
        Select("notes.txt");
        Disk.CutCommand.Execute(null);
        Disk.Navigate(new DiskLocation("/Music"));
        await Disk.PasteCommand.ExecuteAsync(null);
        Assert.That(Names(), Is.EqualTo(new[] { "notes.txt" }));
        Assert.That(Files.FileExists("/notes.txt"), Is.False);
        Assert.That(Disk.PasteCommand.CanExecute(null), Is.False, "What was cut can only be pasted once");
    }

    [AvaloniaTest]
    public async Task Moving_between_disks() {
        await OpenSampleAsync();
        DiskViewModel first = await OpenSecondAsync();
        first.Disk.Files.WriteAllText("/Album/one.txt", "1");
        first.Disk.Files.SetAttributes("/Album/one.txt", EntryAttributes.Hidden | EntryAttributes.ReadOnly);
        DateTimeOffset modified = first.Disk.Files.GetEntry("/Album/one.txt").ModifiedOn;
        Assert.That(await Disk.TransferAsync(first, ["/Album"], "/Music", true));
        Assert.That(Files.ReadAllText("/Music/Album/one.txt"), Is.EqualTo("1"));
        VirtualEntry copy = Files.GetEntry("/Music/Album/one.txt");
        Assert.That(copy.IsHidden && copy.IsReadOnly);
        Assert.That(copy.ModifiedOn, Is.EqualTo(modified));
        Assert.That(first.Disk.Files.Exists("/Album"), Is.False);
    }

    [AvaloniaTest]
    public async Task A_copy_between_disks_that_fails_changes_nothing() {
        await OpenSampleAsync();
        DiskViewModel first = await OpenSecondAsync();
        first.Disk.Files.WriteAllText("/a.txt", "a");
        Assert.That(await Disk.TransferAsync(first, ["/a.txt", "/notes.txt"], "/", true), Is.False);
        Assert.That(Files.Exists("/a.txt"), Is.False);
        Assert.That(first.Disk.Files.Exists("/a.txt"));
    }

    [AvaloniaTest]
    public async Task Closing_a_disk_empties_what_was_copied_from_it() {
        await OpenSampleAsync();
        DiskViewModel first = await OpenSecondAsync();
        first.Selection.Add(first.Entries[0]);
        first.CopyCommand.Execute(null);
        Assert.That(Disk.PasteCommand.CanExecute(null));
        await Main.CloseDiskCommand.ExecuteAsync(first);
        Assert.That(Disk.PasteCommand.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Moving_to_a_chosen_folder() {
        await OpenSampleAsync();
        Dialogs.AnswerYes(dialog => {
            SelectFolderViewModel folder = (SelectFolderViewModel)dialog;
            folder.Selected = folder.Root.Reveal("/Photos/2024");
            folder.AcceptCommand.Execute(null);
        });
        Select("song.mp3");
        await Disk.MoveToCommand.ExecuteAsync(null);
        Assert.That(Files.FileExists("/Photos/2024/song.mp3"));
        Assert.That(Names(), Does.Not.Contain("song.mp3"));
    }

    [AvaloniaTest]
    public async Task Changing_properties() {
        await OpenSampleAsync();
        Dialogs.AnswerYes(dialog => {
            EntryPropertiesViewModel properties = (EntryPropertiesViewModel)dialog;
            properties.Name = "list.txt";
            properties.IsReadOnly = true;
            properties.AcceptCommand.Execute(null);
            Assert.That(properties.Error, Is.Empty);
        });
        Select("notes.txt");
        await Disk.ShowSelectionPropertiesCommand.ExecuteAsync(null);
        Assert.That(Files.GetEntry("/list.txt").IsReadOnly);
        Assert.That(Names(), Does.Contain("list.txt"));
    }

    [AvaloniaTest]
    public async Task Searching() {
        await OpenSampleAsync();
        Disk.SearchCommand.Execute(null);
        SearchViewModel search = (SearchViewModel)Dialogs.Shown.Single();
        search.Pattern = "*.png";
        await search.SearchCommand.ExecuteAsync(null);
        Assert.That(search.Summary, Is.EqualTo("Results found: 1"));
        search.SelectedResult = search.Results[0];
        search.OpenFolderCommand.Execute(null);
        Assert.That(Disk.Address, Is.EqualTo("/Photos/2024"));

        search.Pattern = "";
        search.FilterBySize = true;
        search.SizeComparison = search.SizeComparisons[3];
        search.FirstSize = "2 KB";
        search.SecondSize = "1 KB";
        await search.SearchCommand.ExecuteAsync(null);
        Assert.That(search.Error, Is.Not.Empty);
        search.SecondSize = "1 MB";
        await search.SearchCommand.ExecuteAsync(null);
        Assert.That(search.Results.Select(result => result.Name), Is.EqualTo(new[] { "beach.jpg" }));

        search.Pattern = "(";
        search.PatternType = search.PatternTypes[3];
        await search.SearchCommand.ExecuteAsync(null);
        Assert.That(search.Error, Is.EqualTo("The regular expression is not valid."));
    }

    [AvaloniaTest]
    public async Task Maintenance() {
        await OpenSampleAsync();
        Dialogs.AnswerYes();
        await Disk.VerifyCommand.ExecuteAsync(null);
        Assert.That(((MessageViewModel)Dialogs.Shown[^1]).Kind, Is.EqualTo(MessageKind.Information));
        Files.Delete("/song.mp3", false, false);
        await Disk.DefragmentCommand.ExecuteAsync(null);
        Assert.That(new FileInfo(DiskFile).Length, Is.LessThan(1_000_000));
        await Disk.FormatCommand.ExecuteAsync(null);
        Assert.That(Disk.Entries, Is.Empty);
        Assert.That(Dialogs.Errors, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Changing_the_password() {
        CreateDiskFile(password: "old");
        Dialogs.Answer = async dialog => {
            PasswordViewModel password = (PasswordViewModel)dialog;
            password.Password = "old";
            await password.AcceptCommand.ExecuteAsync(null);
        };
        await Main.OpenAsync(DiskFile);
        ChangePasswordViewModel change = new(Disk.Disk) { CurrentPassword = "bad", NewPassword = "new", Confirmation = "new" };
        await change.AcceptCommand.ExecuteAsync(null);
        Assert.That(change.Error, Is.EqualTo("The password is wrong."));
        change.CurrentPassword = "old";
        await change.AcceptCommand.ExecuteAsync(null);
        Assert.That(change.IsAccepted);
        await Main.CloseDiskCommand.ExecuteAsync(null);
        using VirtualDisk disk = VirtualDisk.Open(DiskFile, "new");
        Assert.That(disk.Files.Exists("/notes.txt"));
    }

    [AvaloniaTest]
    public async Task Cancelling_an_operation_changes_nothing() {
        await OpenSampleAsync();
        using ManualResetEventSlim started = new();
        Task<bool> operation = Disk.Operations.RunAsync("Waiting", (_, cancellationToken) => {
            started.Set();
            cancellationToken.WaitHandle.WaitOne();
            cancellationToken.ThrowIfCancellationRequested();
        });
        started.Wait();
        Assert.That(Disk.Operations.IsBusy);
        Assert.That(Disk.RefreshCommand.CanExecute(null), Is.False);
        Disk.Operations.CancelCommand.Execute(null);
        Assert.That(await operation, Is.False);
        Assert.That(Disk.Operations.IsBusy, Is.False);
        Assert.That(Dialogs.Shown, Is.Empty);
    }
}
