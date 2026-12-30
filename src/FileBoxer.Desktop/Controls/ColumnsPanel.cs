using Avalonia;
using Avalonia.Controls;

namespace FileBoxer.Desktop.Controls;

/// <summary>Puts each child in a column. The widths come from an ancestor, so all the rows of a list change together.</summary>
internal sealed class ColumnsPanel : Panel {
    public static readonly AttachedProperty<IReadOnlyList<double>> WidthsProperty =
        AvaloniaProperty.RegisterAttached<ColumnsPanel, Control, IReadOnlyList<double>>("Widths", [], true);

    static ColumnsPanel() {
        AffectsMeasure<ColumnsPanel>(WidthsProperty);
    }

    public static IReadOnlyList<double> GetWidths(Control control) {
        return control.GetValue(WidthsProperty);
    }

    public static void SetWidths(Control control, IReadOnlyList<double> value) {
        control.SetValue(WidthsProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) {
        double height = 0;
        double width = 0;
        for (int i = 0; i < Children.Count; i++) {
            Children[i].Measure(new Size(GetColumnWidth(i), availableSize.Height));
            height = Math.Max(height, Children[i].DesiredSize.Height);
            width += GetColumnWidth(i);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize) {
        double left = 0;
        for (int i = 0; i < Children.Count; i++) {
            Children[i].Arrange(new Rect(left, 0, GetColumnWidth(i), finalSize.Height));
            left += GetColumnWidth(i);
        }

        return finalSize;
    }

    private double GetColumnWidth(int index) {
        IReadOnlyList<double> widths = GetWidths(this);
        return index < widths.Count ? widths[index] : 0;
    }
}
