using System.CommandLine;
using FileBoxer.Search;

namespace FileBoxer.Cli.Commands;

/// <summary>The command that searches for files.</summary>
internal sealed class FindCommand(GlobalOptions options) : ICommandGroup {
    private readonly Argument<string> _disk = GlobalOptions.DiskArgument();

    private readonly Argument<string> _pattern = new("pattern") {
        Description = "What to look for, such as \"*.jpg;*.png\" or \"photos/**/2024*\".", DefaultValueFactory = _ => "*"
    };

    private readonly Option<PatternType> _patternType = new("--match", "-m") {
        Description = "How the pattern is interpreted.", DefaultValueFactory = _ => PatternType.Wildcard
    };

    private readonly Option<DiskPath> _directory = Inputs.PathOption("--in", "-i", "The directory to search. The default is the root.");
    private readonly Option<bool> _caseSensitive = new("--case-sensitive") { Description = "Tell upper and lower case apart." };
    private readonly Option<bool> _hidden = new("--all", "-a") { Description = "Include hidden entries." };
    private readonly Option<bool> _shallow = new("--no-recursion") { Description = "Do not search the subdirectories." };
    private readonly Option<EntryKind?> _kind = new("--type", "-t") { Description = "Find only files or only directories." };
    private readonly Option<int?> _limit = new("--limit") { Description = "Stop after this number of results." };
    private readonly Option<bool> _details = new("--long", "-l") { Description = "Show attributes, sizes and dates." };
    private readonly Option<bool> _readOnly = new("--read-only") { Description = "Find only read-only entries." };
    private readonly Option<long?> _minimumSize = Inputs.Size("--min-size", "The minimum size.");
    private readonly Option<long?> _maximumSize = Inputs.Size("--max-size", "The maximum size.");

    private readonly (DateField Field, Option<DateOnly?> Since, Option<DateOnly?> Until)[] _dates = [
        (DateField.Created, Date("--created-since", "Created on this day or later."), Date("--created-until", "Created on this day or before.")),
        (DateField.Modified, Date("--modified-since", "Modified on this day or later."),
            Date("--modified-until", "Modified on this day or before."))
    ];

    public IEnumerable<Command> Create() {
        Command command = new("find", "Search for files and directories.") {
            _disk, _pattern, _patternType, _directory, _caseSensitive, _hidden, _shallow, _kind, _limit, _details, _readOnly, _minimumSize,
            _maximumSize
        };

        foreach ((_, Option<DateOnly?> since, Option<DateOnly?> until) in _dates) {
            command.Add(since);
            command.Add(until);
        }

        yield return command.Runs((arguments, cancellationToken) => {
            using VirtualDisk opened = options.OpenForReading(arguments, arguments.GetRequiredValue(_disk));
            IReadOnlyList<VirtualEntry> entries = opened.Finder.Find(CreateQuery(arguments), cancellationToken);
            options.Show(arguments, entries.Select(Views.ToJson), output => {
                foreach (VirtualEntry entry in entries) {
                    output.WriteLine(arguments.GetValue(_details) ? Views.ToLine(entry, entry.Path.Value) : entry.Path.Value);
                }
            });
        });
    }

    private static Option<DateOnly?> Date(string name, string description) {
        return new Option<DateOnly?>(name) {
            Description = description + " For example, 2024-12-31.",
            CustomParser = result => {
                string text = result.Tokens[0].Value;
                if (DateOnly.TryParseExact(text, "yyyy-MM-dd", out DateOnly date)) {
                    return date;
                }

                result.AddError($"'{text}' is not a valid date. Use the format year-month-day.");
                return null;
            }
        };
    }

    private SearchQuery CreateQuery(ParseResult arguments) {
        List<IEntryFilter> filters = [];
        if (arguments.GetValue(_minimumSize) is { } minimum) {
            filters.Add(SizeFilter.AtLeast(minimum));
        }

        if (arguments.GetValue(_maximumSize) is { } maximum) {
            filters.Add(SizeFilter.AtMost(maximum));
        }

        if (arguments.GetValue(_readOnly)) {
            filters.Add(new AttributesFilter(EntryAttributes.ReadOnly));
        }

        foreach ((DateField field, Option<DateOnly?> since, Option<DateOnly?> until) in _dates) {
            if (arguments.GetValue(since) is { } first) {
                filters.Add(DateFilter.Since(field, first));
            }

            if (arguments.GetValue(until) is { } last) {
                filters.Add(DateFilter.Until(field, last));
            }
        }

        return new SearchQuery(arguments.GetRequiredValue(_pattern)) {
            PatternType = arguments.GetValue(_patternType),
            Directory = arguments.GetValue(_directory),
            IgnoreCase = !arguments.GetValue(_caseSensitive),
            IncludeHidden = arguments.GetValue(_hidden),
            Recursive = !arguments.GetValue(_shallow),
            Kind = arguments.GetValue(_kind),
            MaximumResults = arguments.GetValue(_limit) ?? int.MaxValue,
            Filters = filters
        };
    }
}
