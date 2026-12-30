using Avalonia.Headless.NUnit;
using FileBoxer.Desktop.Services;
using FileBoxer.Desktop.ViewModels.Dialogs;

namespace FileBoxer.Desktop.Tests;

public class MainViewModelTests : DesktopTest {
    [AvaloniaTest]
    public async Task Opening_a_disk_shows_it_and_remembers_it() {
        await OpenSampleAsync();
        Assert.That(Main.HasDisk);
        Assert.That(Main.WindowTitle, Is.EqualTo("Sample - FileBoxer"));
        Assert.That(Main.RecentFiles, Is.EqualTo(new[] { DiskFile }));
        await Main.OpenAsync(DiskFile);
        Assert.That(Main.Disks, Has.Count.EqualTo(1), "The same disk is not opened twice");
    }

    [AvaloniaTest]
    public async Task A_missing_disk_is_forgotten() {
        Settings.Update(current => current.WithRecentFile(DiskFile));
        await Main.OpenAsync(DiskFile);
        Assert.That(Dialogs.Errors, Has.Exactly(1).Items);
        Assert.That(Main.RecentFiles, Is.Empty);
    }

    [AvaloniaTest]
    public async Task A_file_that_is_not_a_disk_shows_an_error() {
        await Main.OpenAsync(CreateHostFile("fake.fbox"));
        Assert.That(Dialogs.Errors.Single(), Is.EqualTo("The file is not a FileBoxer file."));
        Assert.That(Main.HasDisk, Is.False);
    }

    [AvaloniaTest]
    public async Task The_password_is_asked_until_it_is_right() {
        CreateDiskFile(password: "secret");
        string? firstError = null;
        Dialogs.Answer = async dialog => {
            PasswordViewModel password = (PasswordViewModel)dialog;
            password.Password = "wrong";
            await password.AcceptCommand.ExecuteAsync(null);
            firstError = password.Error;
            password.Password = "secret";
            await password.AcceptCommand.ExecuteAsync(null);
        };

        await Main.OpenAsync(DiskFile);
        Assert.That(firstError, Is.EqualTo("The password is wrong."));
        Assert.That(Main.HasDisk);
    }

    [AvaloniaTest]
    public async Task Cancelling_the_password_opens_nothing() {
        CreateDiskFile(password: "secret");
        await Main.OpenAsync(DiskFile);
        Assert.That(Main.HasDisk, Is.False);
        Assert.That(Dialogs.Errors, Is.Empty);
    }

    [AvaloniaTest]
    public async Task Closing_activates_a_neighbour() {
        await OpenSampleAsync();
        CreateDiskFile(Path.Combine(Folder, "b.fbox"));
        CreateDiskFile(Path.Combine(Folder, "c.fbox"));
        await Main.OpenAsync(Path.Combine(Folder, "b.fbox"));
        await Main.OpenAsync(Path.Combine(Folder, "c.fbox"));
        Main.ActivateDiskCommand.Execute(Main.Disks[1]);
        await Main.CloseDiskCommand.ExecuteAsync(null);
        Assert.That(Disk.Title, Is.EqualTo("c"));
        await Main.CloseAllCommand.ExecuteAsync(null);
        Assert.That(Main.HasDisk, Is.False);
        Assert.That(Main.CloseDiskCommand.CanExecute(null), Is.False);
    }

    [AvaloniaTest]
    public async Task Creating_a_disk_step_by_step() {
        List<string> errors = [];
        Dialogs.Answer = async dialog => {
            NewDiskViewModel wizard = (NewDiskViewModel)dialog;
            await wizard.NextCommand.ExecuteAsync(null);
            errors.Add(wizard.Error);
            wizard.Location = DiskFile;
            wizard.Label = "Mine";
            await wizard.NextCommand.ExecuteAsync(null);
            wizard.IsEncrypted = true;
            wizard.Password = "a";
            await wizard.NextCommand.ExecuteAsync(null);
            errors.Add(wizard.Error);
            wizard.Confirmation = "a";
            await wizard.NextCommand.ExecuteAsync(null);
            wizard.MaximumSize = wizard.MaximumSizes[^1];
            wizard.CustomSize = "nothing";
            await wizard.NextCommand.ExecuteAsync(null);
            errors.Add(wizard.Error);
            wizard.CustomSize = "50 MB";
            await wizard.NextCommand.ExecuteAsync(null);
            Assert.That(wizard.IsFinishedPage);
            await wizard.NextCommand.ExecuteAsync(null);
            Assert.That(wizard.IsAccepted);
        };

        await Main.NewDiskCommand.ExecuteAsync(null);
        Assert.That(errors, Is.EqualTo(new[] {
            "Choose where to save the virtual disk.", "The passwords are not the same.", "Write a valid size, such as 500 MB. The minimum is 64 KB."
        }));
        VirtualDiskInfo info = Disk.Disk.Info;
        Assert.That(info.Label, Is.EqualTo("Mine"));
        Assert.That(info.IsEncrypted);
        Assert.That(info.MaximumLength, Is.EqualTo(50L << 20));
        Assert.That(info.Compression, Is.EqualTo(CompressionType.Zstandard));
    }

    [AvaloniaTest]
    public async Task Replacing_a_disk_needs_an_answer() {
        string existing = CreateHostFile("old.fbox");
        Dialogs.Answer = dialog => dialog is NewDiskViewModel form ? CreateAsync(form) : Task.CompletedTask;
        await Main.NewDiskCommand.ExecuteAsync(null);
        Assert.That(Main.HasDisk, Is.False);
        Assert.That(await File.ReadAllTextAsync(existing), Is.EqualTo("host"));

        Dialogs.Answer = dialog => {
            if (dialog is NewDiskViewModel form) {
                return CreateAsync(form);
            }

            ((MessageViewModel)dialog).AcceptCommand.Execute(null);
            return Task.CompletedTask;
        };
        await Main.NewDiskCommand.ExecuteAsync(null);
        Assert.That(Main.HasDisk);
        return;

        Task CreateAsync(NewDiskViewModel form) {
            form.Location = existing;
            return form.CreateCommand.ExecuteAsync(null);
        }
    }

    [AvaloniaTest]
    public async Task Backing_up_and_restoring() {
        CreateDiskFile();
        string backup = Path.Combine(Folder, "copy.fbak");
        string restored = Path.Combine(Folder, "restored.fbox");
        Dialogs.Files.Enqueue(DiskFile);
        Dialogs.Files.Enqueue(backup);
        await Main.BackupFileCommand.ExecuteAsync(null);
        Assert.That(File.Exists(backup));
        Dialogs.Files.Enqueue(backup);
        Dialogs.Files.Enqueue(restored);
        await Main.RestoreBackupCommand.ExecuteAsync(null);
        Assert.That(Dialogs.Errors, Is.Empty);
        Assert.That(Disk.FilePath, Is.EqualTo(restored));
        Assert.That(Names(), Does.Contain("notes.txt"));
    }

    [AvaloniaTest]
    public async Task An_open_disk_is_never_overwritten_by_a_backup() {
        await OpenSampleAsync();
        string backup = Path.Combine(Folder, "copy.fbak");
        Dialogs.Files.Enqueue(backup);
        await Disk.BackupCommand.ExecuteAsync(null);
        Dialogs.Files.Enqueue(backup);
        Dialogs.Files.Enqueue(DiskFile);
        await Main.RestoreBackupCommand.ExecuteAsync(null);
        Assert.That(Dialogs.Errors.Single(), Is.EqualTo("That virtual disk is open. Close it first."));
    }

    [AvaloniaTest]
    public async Task Options_are_applied() {
        await OpenSampleAsync();
        Assert.That(Names(), Does.Not.Contain("secret.txt"));
        Dialogs.Answer = dialog => {
            OptionsViewModel options = (OptionsViewModel)dialog;
            options.ShowHidden = true;
            options.DebugMode = true;
            options.IsAssociated = true;
            options.Language = options.Languages.Single(language => language.Value == "es-ES");
            return options.AcceptCommand.ExecuteAsync(null);
        };
        await Main.ShowOptionsCommand.ExecuteAsync(null);
        Assert.That(Names(), Does.Contain("secret.txt"));
        Assert.That(Main.IsLogVisible);
        Assert.That(Association.IsAssociated);
        Assert.That(Disk.Status, Is.EqualTo("3 archivo(s), 2 carpeta(s)"));
    }

    [AvaloniaTest]
    public async Task The_log_is_saved_on_exit_when_wanted() {
        string logs = Path.Combine(Folder, "logs");
        Settings.Update(current => current with { DebugMode = true, SaveLogOnExit = true, LogFolder = logs });
        await OpenSampleAsync();
        await Main.ShutdownAsync();
        Assert.That(await File.ReadAllTextAsync(Directory.GetFiles(logs).Single()), Does.Contain(DiskFile));
    }

    [AvaloniaTest]
    public async Task Unexpected_errors_can_be_saved_as_a_report() {
        ErrorReporter reporter = new(Dialogs, Settings, Main.Log, TimeProvider.System);
        Settings.Update(current => current with { LogFolder = Folder });
        Dialogs.Answer = dialog => {
            ErrorReportViewModel report = (ErrorReportViewModel)dialog;
            report.Comments = "I pressed a button";
            report.SaveCommand.Execute(null);
            report.DoNotAskAgain = true;
            return Task.CompletedTask;
        };
        await reporter.HandleAsync(new InvalidOperationException("Broken"));
        Assert.That(await File.ReadAllTextAsync(((ErrorReportViewModel)Dialogs.Shown[0]).SavedPath!), Does.Contain("I pressed a button").And.Contain("Broken"));
        await reporter.HandleAsync(new InvalidOperationException("Broken"));
        Assert.That(Dialogs.Shown, Has.Count.EqualTo(1), "The user asked not to see it again");
    }
}
