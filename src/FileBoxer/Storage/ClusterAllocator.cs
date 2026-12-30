namespace FileBoxer.Storage;

/// <summary>A run of consecutive clusters.</summary>
internal readonly record struct Extent(long Start, long Count) {
    public long End => Start + Count;
}

/// <summary>
/// Tracks which clusters are free. Released clusters only become available after a commit, so the last saved state of the disk
/// stays intact until the next one is complete.
/// </summary>
internal sealed class ClusterAllocator {
    // Sorted by start, never overlapping or adjacent.
    private readonly List<Extent> _free = [];
    private readonly List<Extent> _pending = [];

    /// <summary>Creates an allocator from the clusters in use.</summary>
    /// <exception cref="DiskCorruptedException">Two extents overlap.</exception>
    public ClusterAllocator(IEnumerable<Extent> used) {
        foreach (Extent extent in used.OrderBy(extent => extent.Start)) {
            if (extent.Start < End || extent.Count <= 0) {
                throw new DiskCorruptedException("Two files use the same space in the virtual disk.");
            }

            if (extent.Start > End) {
                _free.Add(new Extent(End, extent.Start - End));
            }

            End = extent.End;
        }
    }

    /// <summary>Gets the first cluster after all the ones in use.</summary>
    public long End { get; private set; }

    /// <summary>Gets the number of clusters in use, not counting the released ones.</summary>
    public long Used => End - _free.Sum(extent => extent.Count) - _pending.Sum(extent => extent.Count);

    /// <summary>Allocates clusters in as few pieces as possible, or returns null if they do not fit below the limit.</summary>
    /// <param name="count">The number of clusters.</param>
    /// <param name="limit">The first cluster that cannot be used.</param>
    /// <param name="previousEnd">Where the previous part of the same file ends, to try to continue from there.</param>
    public List<Extent>? Allocate(long count, long limit, long previousEnd = -1) {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        if (previousEnd >= 0 && TryContinue(previousEnd, count, limit) is { } continuation) {
            return [continuation];
        }

        int best = -1;
        for (int i = 0; i < _free.Count; i++) {
            if (_free[i].Count >= count && _free[i].End <= limit && (best < 0 || _free[i].Count < _free[best].Count)) {
                best = i;
            }
        }

        if (best >= 0) {
            return [TakeFrom(best, count)];
        }

        return End + count <= limit ? [Extend(count)] : AllocateFragments(count, limit);
    }

    /// <summary>Allocates clusters in a single piece, without a limit.</summary>
    public Extent AllocateContiguous(long count) {
        return Allocate(count, long.MaxValue)![0];
    }

    /// <summary>Releases clusters after the next commit.</summary>
    public void Release(IEnumerable<Extent> extents) {
        _pending.AddRange(extents);
    }

    /// <summary>Makes the released clusters available and returns the unused space at the end of the disk.</summary>
    public void CompleteCommit() {
        if (_pending.Count > 0) {
            List<Extent> all = [.. _free, .. _pending];
            all.Sort((left, right) => left.Start.CompareTo(right.Start));
            _free.Clear();
            _pending.Clear();
            foreach (Extent extent in all) {
                if (_free.Count > 0 && _free[^1].End == extent.Start) {
                    _free[^1] = new Extent(_free[^1].Start, _free[^1].Count + extent.Count);
                } else {
                    _free.Add(extent);
                }
            }
        }

        if (_free.Count > 0 && _free[^1].End == End) {
            End = _free[^1].Start;
            _free.RemoveAt(_free.Count - 1);
        }
    }

    private Extent? TryContinue(long start, long count, long limit) {
        if (start == End) {
            return End + count <= limit ? Extend(count) : null;
        }

        int index = _free.FindIndex(extent => extent.Start == start && extent.Count >= count);
        return index >= 0 ? TakeFrom(index, count) : null;
    }

    private List<Extent>? AllocateFragments(long count, long limit) {
        long room = Math.Max(0, limit - End);
        if (_free.Where(extent => extent.End <= limit).Sum(extent => extent.Count) + room < count) {
            return null;
        }

        List<Extent> result = [];
        foreach (Extent extent in _free.Where(extent => extent.End <= limit).OrderByDescending(extent => extent.Count).ToList()) {
            if (count == 0) {
                break;
            }

            long taken = Math.Min(count, extent.Count);
            result.Add(TakeFrom(_free.IndexOf(extent), taken));
            count -= taken;
        }

        if (count > 0) {
            result.Add(Extend(count));
        }

        return result;
    }

    private Extent TakeFrom(int index, long count) {
        Extent extent = _free[index];
        if (extent.Count == count) {
            _free.RemoveAt(index);
        } else {
            _free[index] = new Extent(extent.Start + count, extent.Count - count);
        }

        return new Extent(extent.Start, count);
    }

    private Extent Extend(long count) {
        Extent extent = new(End, count);
        End += count;
        return extent;
    }
}
