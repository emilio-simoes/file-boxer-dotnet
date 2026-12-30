namespace FileBoxer;

/// <summary>How far a long operation has got.</summary>
/// <param name="CurrentItem">The file being processed.</param>
/// <param name="CompletedItems">The number of files already processed.</param>
/// <param name="TotalItems">The number of files to process.</param>
/// <param name="CompletedBytes">The number of bytes already processed.</param>
/// <param name="TotalBytes">The number of bytes to process.</param>
public sealed record OperationProgress(string CurrentItem, int CompletedItems, int TotalItems, long CompletedBytes, long TotalBytes) {
    /// <summary>Gets the completed part of the operation, from 0 to 1.</summary>
    public double Fraction {
        get {
            if (TotalBytes > 0) {
                return Math.Clamp((double)CompletedBytes / TotalBytes, 0, 1);
            }

            return TotalItems > 0 ? Math.Clamp((double)CompletedItems / TotalItems, 0, 1) : 1;
        }
    }
}
