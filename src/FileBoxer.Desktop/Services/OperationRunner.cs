using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FileBoxer.Desktop.Localization;
using FileBoxer.Desktop.ViewModels;

namespace FileBoxer.Desktop.Services;

/// <summary>
/// Runs long operations outside the interface thread, one at a time, and reports their progress. Expected errors are shown to the user.
/// </summary>
internal sealed partial class OperationRunner(IDialogService dialogs, ActivityLog log) : ViewModelBase {
    private CancellationTokenSource? _cancellation;

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial string Description { get; private set; } = "";

    [ObservableProperty]
    public partial string CurrentItem { get; private set; } = "";

    /// <summary>Gets the completed part, from 0 to 100.</summary>
    [ObservableProperty]
    public partial double Percentage { get; private set; }

    /// <summary>Gets the task of the current operation, to wait for it before closing.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Runs an operation. Returns false if it was cancelled or failed.</summary>
    public async Task<bool> RunAsync(string description, Action<IProgress<OperationProgress>, CancellationToken> operation) {
        try {
            await ExecuteAsync(description, operation);
            return true;
        } catch (OperationCanceledException) {
            log.Add(Localizer.Get("OperationCancelled", description));
        } catch (Exception e) when (ErrorMessages.IsExpected(e)) {
            log.Add(e);
            await dialogs.ShowErrorAsync(e);
        }

        return false;
    }

    /// <summary>Runs an operation that may find existing files or read-only entries, and repeats it if the user agrees to go on.</summary>
    /// <param name="description">What the operation does.</param>
    /// <param name="operation">The operation. The first argument tells whether to overwrite or delete protected entries.</param>
    public async Task<bool> RunWithConfirmationAsync(string description,
        Action<bool, IProgress<OperationProgress>, CancellationToken> operation) {
        Exception conflict;
        try {
            await ExecuteAsync(description, (progress, cancellationToken) => operation(false, progress, cancellationToken));
            return true;
        } catch (Exception e) when (e is EntryAlreadyExistsException or HostFileExistsException or ReadOnlyEntryException) {
            conflict = e;
        } catch (Exception e) when (e is OperationCanceledException || ErrorMessages.IsExpected(e)) {
            return await RunAsync(description, (_, _) => throw e);
        }

        string question = Localizer.Get(conflict is ReadOnlyEntryException ? "ConfirmReadOnly" : "ConfirmReplace");
        return await dialogs.ConfirmAsync(description, ErrorMessages.Describe(conflict) + " " + question) &&
            await RunAsync(description, (progress, cancellationToken) => operation(true, progress, cancellationToken));
    }

    [RelayCommand]
    public void Cancel() {
        _cancellation?.Cancel();
    }

    private async Task ExecuteAsync(string description, Action<IProgress<OperationProgress>, CancellationToken> operation) {
        if (IsBusy) {
            throw new InvalidOperationException("Another operation is in progress.");
        }

        using CancellationTokenSource cancellation = new();
        _cancellation = cancellation;
        Description = description;
        CurrentItem = "";
        Percentage = 0;
        IsBusy = true;
        log.Add(description);
        // It is created here so that the reports arrive in the interface thread.
        Progress<OperationProgress> progress = new(value => {
            CurrentItem = value.CurrentItem;
            Percentage = value.Fraction * 100;
        });

        try {
            Task task = Task.Run(() => operation(new ThrottledProgress(progress), cancellation.Token), CancellationToken.None);
            Completion = task.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            await task;
        } finally {
            _cancellation = null;
            IsBusy = false;
        }
    }

    /// <summary>Limits the number of reports, because thousands of small files would keep the interface busy.</summary>
    private sealed class ThrottledProgress(IProgress<OperationProgress> target) : IProgress<OperationProgress> {
        private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

        private long _lastReport;

        public void Report(OperationProgress value) {
            if (_lastReport == 0 || TimeProvider.System.GetElapsedTime(_lastReport) >= Interval) {
                _lastReport = TimeProvider.System.GetTimestamp();
                target.Report(value);
            }
        }
    }
}
