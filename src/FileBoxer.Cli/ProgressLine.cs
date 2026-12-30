namespace FileBoxer.Cli;

/// <summary>Shows the progress of an operation in a single line, which is deleted at the end.</summary>
internal sealed class ProgressLine(TextWriter? output) : IProgress<OperationProgress>, IDisposable {
    private const int MaximumLength = 78;
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private long _lastUpdate;
    private bool _isVisible;

    public void Report(OperationProgress value) {
        if (output is null || (_lastUpdate != 0 && TimeProvider.System.GetElapsedTime(_lastUpdate) < Interval)) {
            return;
        }

        _lastUpdate = TimeProvider.System.GetTimestamp();
        string text = $"{value.Fraction,4:P0} {Path.GetFileName(value.CurrentItem)}";
        output.Write("\r" + (text.Length > MaximumLength ? text[..MaximumLength] : text.PadRight(MaximumLength)));
        _isVisible = true;
    }

    public void Dispose() {
        if (_isVisible) {
            output!.Write("\r" + new string(' ', MaximumLength) + "\r");
            _isVisible = false;
        }
    }
}
