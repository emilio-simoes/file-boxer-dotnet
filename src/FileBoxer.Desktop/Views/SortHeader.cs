using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using FileBoxer.Desktop.ViewModels;

namespace FileBoxer.Desktop.Views;

/// <summary>The title of a column, with an arrow when the list is sorted by it.</summary>
internal sealed class SortHeader : TextBlock {
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<SortHeader, string?>(nameof(Label));

    private DiskViewModel? _disk;

    public string? Label {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public SortColumn Column { get; set; }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnDataContextChanged(EventArgs e) {
        base.OnDataContextChanged(e);
        if (_disk is not null) {
            _disk.PropertyChanged -= OnDiskChanged;
        }

        _disk = DataContext as DiskViewModel;
        if (_disk is not null) {
            _disk.PropertyChanged += OnDiskChanged;
        }

        Update();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if (change.Property == LabelProperty) {
            Update();
        }
    }

    private void OnDiskChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
        if (e.PropertyName is nameof(DiskViewModel.SortColumn) or nameof(DiskViewModel.IsSortDescending)) {
            Update();
        }
    }

    private void Update() {
        string arrow = _disk?.SortColumn != Column ? "" : _disk.IsSortDescending ? "  ▾" : "  ▴";
        Text = Label + arrow;
    }
}
