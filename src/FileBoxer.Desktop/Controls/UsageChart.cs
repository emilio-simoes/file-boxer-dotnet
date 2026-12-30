using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FileBoxer.Desktop.Controls;

/// <summary>Shows as a ring which part of a disk is in use.</summary>
internal sealed class UsageChart : Control {
    public static readonly StyledProperty<double> FractionProperty = AvaloniaProperty.Register<UsageChart, double>(nameof(Fraction));

    public static readonly StyledProperty<IBrush?> UsedBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(UsedBrush));

    public static readonly StyledProperty<IBrush?> FreeBrushProperty = AvaloniaProperty.Register<UsageChart, IBrush?>(nameof(FreeBrush));

    private const double Thickness = 18;

    static UsageChart() {
        AffectsRender<UsageChart>(FractionProperty, UsedBrushProperty, FreeBrushProperty);
    }

    public double Fraction {
        get => GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public IBrush? UsedBrush {
        get => GetValue(UsedBrushProperty);
        set => SetValue(UsedBrushProperty, value);
    }

    public IBrush? FreeBrush {
        get => GetValue(FreeBrushProperty);
        set => SetValue(FreeBrushProperty, value);
    }

    public override void Render(DrawingContext context) {
        double radius = (Math.Min(Bounds.Width, Bounds.Height) - Thickness) / 2;
        Point centre = new(Bounds.Width / 2, Bounds.Height / 2);
        context.DrawEllipse(null, new Pen(FreeBrush, Thickness), centre, radius, radius);
        if (Fraction <= 0) {
            return;
        }

        Pen used = new(UsedBrush, Thickness);
        if (Fraction >= 1) {
            context.DrawEllipse(null, used, centre, radius, radius);
            return;
        }

        // A disk that is almost empty still shows a thin line.
        double angle = Math.Max(Fraction, 0.005) * Math.Tau;
        Point end = new(centre.X + radius * Math.Sin(angle), centre.Y - radius * Math.Cos(angle));
        StreamGeometry arc = new();
        using (StreamGeometryContext figure = arc.Open()) {
            figure.BeginFigure(new Point(centre.X, centre.Y - radius), false);
            figure.ArcTo(end, new Size(radius, radius), 0, angle > Math.PI, SweepDirection.Clockwise);
            figure.EndFigure(false);
        }

        context.DrawGeometry(null, used, arc);
    }
}
