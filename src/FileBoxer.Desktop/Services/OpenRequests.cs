namespace FileBoxer.Desktop.Services;

/// <summary>Opens the disks that the operating system asks for. They wait for the window, and open one at a time because each may need a password.</summary>
internal sealed class OpenRequests(Func<string, Task> open) {
    private readonly Queue<string> _paths = new();
    private bool _isReady;
    private bool _isOpening;

    public Task AddAsync(IEnumerable<string> paths) {
        foreach (string path in paths) {
            _paths.Enqueue(path);
        }

        return OpenPendingAsync();
    }

    /// <summary>Opens what is waiting. From now on, requests are not delayed.</summary>
    public Task StartAsync() {
        _isReady = true;
        return OpenPendingAsync();
    }

    private async Task OpenPendingAsync() {
        if (!_isReady || _isOpening) {
            return;
        }

        _isOpening = true;
        try {
            while (_paths.TryDequeue(out string? path)) {
                await open(path);
            }
        } finally {
            _isOpening = false;
        }
    }
}
