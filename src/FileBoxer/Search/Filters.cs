namespace FileBoxer.Search;

/// <summary>An additional condition for a search. Implement it to create your own filters.</summary>
public interface IEntryFilter {
    /// <summary>Checks whether an entry meets the condition.</summary>
    /// <param name="entry">The entry to check. Its name already matches the pattern of the search.</param>
    /// <returns><see langword="true"/> to keep the entry in the results.</returns>
    bool Matches(VirtualEntry entry);
}

/// <summary>Keeps the files whose length is in a range. Directories are left out.</summary>
public sealed class SizeFilter : IEntryFilter {
    private readonly long _minimum;
    private readonly long _maximum;

    private SizeFilter(long minimum, long maximum) {
        ArgumentOutOfRangeException.ThrowIfNegative(minimum);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, minimum);
        _minimum = minimum;
        _maximum = maximum;
    }

    /// <summary>Creates a filter for files with an exact length.</summary>
    /// <param name="length">The length, in bytes.</param>
    /// <returns>The filter.</returns>
    public static SizeFilter Exactly(long length) {
        return new SizeFilter(length, length);
    }

    /// <summary>Creates a filter for files with at least a certain length.</summary>
    /// <param name="length">The minimum length, in bytes.</param>
    /// <returns>The filter.</returns>
    public static SizeFilter AtLeast(long length) {
        return new SizeFilter(length, long.MaxValue);
    }

    /// <summary>Creates a filter for files with at most a certain length.</summary>
    /// <param name="length">The maximum length, in bytes.</param>
    /// <returns>The filter.</returns>
    public static SizeFilter AtMost(long length) {
        return new SizeFilter(0, length);
    }

    /// <summary>Creates a filter for files with a length between two values, both included.</summary>
    /// <param name="minimum">The minimum length, in bytes.</param>
    /// <param name="maximum">The maximum length, in bytes.</param>
    /// <returns>The filter.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The maximum is less than the minimum.</exception>
    public static SizeFilter Between(long minimum, long maximum) {
        return new SizeFilter(minimum, maximum);
    }

    /// <inheritdoc/>
    public bool Matches(VirtualEntry entry) {
        return entry is FileEntry file && file.Length >= _minimum && file.Length <= _maximum;
    }
}

/// <summary>The date of an entry that a <see cref="DateFilter"/> compares.</summary>
public enum DateField {
    /// <summary>The creation date.</summary>
    Created,

    /// <summary>The last modification date.</summary>
    Modified,

    /// <summary>The last access date.</summary>
    Accessed
}

/// <summary>Keeps the entries with a date in a range. Whole days are compared, in the local time zone.</summary>
public sealed class DateFilter : IEntryFilter {
    private readonly DateField _field;
    private readonly DateOnly _first;
    private readonly DateOnly _last;

    private DateFilter(DateField field, DateOnly first, DateOnly last) {
        ArgumentOutOfRangeException.ThrowIfLessThan(last, first);
        _field = field;
        _first = first;
        _last = last;
    }

    /// <summary>Creates a filter for a single day.</summary>
    /// <param name="field">The date to compare.</param>
    /// <param name="day">The day.</param>
    /// <returns>The filter.</returns>
    public static DateFilter On(DateField field, DateOnly day) {
        return new DateFilter(field, day, day);
    }

    /// <summary>Creates a filter for a day and all the ones after it.</summary>
    /// <param name="field">The date to compare.</param>
    /// <param name="day">The first day.</param>
    /// <returns>The filter.</returns>
    public static DateFilter Since(DateField field, DateOnly day) {
        return new DateFilter(field, day, DateOnly.MaxValue);
    }

    /// <summary>Creates a filter for a day and all the ones before it.</summary>
    /// <param name="field">The date to compare.</param>
    /// <param name="day">The last day.</param>
    /// <returns>The filter.</returns>
    public static DateFilter Until(DateField field, DateOnly day) {
        return new DateFilter(field, DateOnly.MinValue, day);
    }

    /// <summary>Creates a filter for the days between two dates, both included.</summary>
    /// <param name="field">The date to compare.</param>
    /// <param name="first">The first day.</param>
    /// <param name="last">The last day.</param>
    /// <returns>The filter.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The last day is before the first.</exception>
    public static DateFilter Between(DateField field, DateOnly first, DateOnly last) {
        return new DateFilter(field, first, last);
    }

    /// <inheritdoc/>
    public bool Matches(VirtualEntry entry) {
        ArgumentNullException.ThrowIfNull(entry);
        DateTimeOffset date = _field switch {
            DateField.Created  => entry.CreatedOn,
            DateField.Modified => entry.ModifiedOn,
            _                  => entry.AccessedOn
        };

        DateOnly day = DateOnly.FromDateTime(date.LocalDateTime);
        return day >= _first && day <= _last;
    }
}

/// <summary>Keeps the entries that have certain attributes. Hidden entries also need <see cref="SearchQuery.IncludeHidden"/>.</summary>
/// <param name="attributes">The attributes that the entries must have. They can have others too.</param>
public sealed class AttributesFilter(EntryAttributes attributes) : IEntryFilter {
    /// <inheritdoc/>
    public bool Matches(VirtualEntry entry) {
        ArgumentNullException.ThrowIfNull(entry);
        return (entry.Attributes & attributes) == attributes;
    }
}
