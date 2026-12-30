namespace FileBoxer;

/// <summary>Counts files and bytes and reports them. Reports about bytes are limited, to not slow down fast operations.</summary>
internal sealed class ProgressTracker(IProgress<OperationProgress>? progress, int totalItems, long totalBytes) {
    private const long ReportInterval = 1024 * 1024;

    private string _currentItem = "";
    private int _completedItems;
    private long _completedBytes;
    private long _lastReport;

    public void Start(string item) {
        _currentItem = item;
        Report();
    }

    public void Advance(int bytes) {
        _completedBytes += bytes;
        if (_completedBytes - _lastReport >= ReportInterval) {
            Report();
        }
    }

    public void Complete() {
        _completedItems++;
        Report();
    }

    private void Report() {
        _lastReport = _completedBytes;
        progress?.Report(new OperationProgress(_currentItem, _completedItems, totalItems, _completedBytes, totalBytes));
    }
}
