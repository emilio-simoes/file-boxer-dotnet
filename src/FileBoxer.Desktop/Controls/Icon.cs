using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FileBoxer.Desktop.Controls;

/// <summary>Draws one of the geometries of <c>Icons.axaml</c>, chosen by its key.</summary>
internal sealed class Icon : Control {
    public static readonly StyledProperty<string?> KeyProperty = AvaloniaProperty.Register<Icon, string?>(nameof(Key));

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Icon, double>(nameof(Size), 16);

    private const double DesignSize = 24;

    static Icon() {
        AffectsRender<Icon>(KeyProperty);
        AffectsMeasure<Icon>(SizeProperty);
    }

    public string? Key {
        get => GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    public double Size {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public override void Render(DrawingContext context) {
        if (Key is null || this.FindResource(Key) is not Geometry geometry) {
            return;
        }

        IBrush? brush = this.FindResource(Key + "Brush") as IBrush ?? GetValue(TextBlock.ForegroundProperty);
        Matrix matrix = Matrix.CreateScale(Size / DesignSize, Size / DesignSize) *
            Matrix.CreateTranslation((Bounds.Width - Size) / 2, (Bounds.Height - Size) / 2);

        using (context.PushOpacity(IsEffectivelyEnabled ? 1 : 0.4)) {
            using (context.PushTransform(matrix)) {
                context.DrawGeometry(brush, null, geometry);
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize) {
        return new Size(Size, Size);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if (change.Property == IsEffectivelyEnabledProperty || change.Property == TextBlock.ForegroundProperty) {
            InvalidateVisual();
        }
    }
}
