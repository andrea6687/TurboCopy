using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace TurboCopy.App;

public sealed class SpeedChart : FrameworkElement
{
    private static readonly Brush BackgroundBrush = Freeze(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly Brush PlaceholderBrush = Freeze(Color.FromRgb(0x99, 0x99, 0x99));
    private static readonly Pen LinePen;

    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples),
        typeof(IReadOnlyList<double>),
        typeof(SpeedChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    static SpeedChart()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x0A, 0x64, 0xC8));
        brush.Freeze();
        LinePen = new Pen(brush, 2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        LinePen.Freeze();
    }

    public IReadOnlyList<double>? Samples
    {
        get => (IReadOnlyList<double>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 2 || ActualHeight < 2)
            return;

        dc.DrawRoundedRectangle(BackgroundBrush, null, new Rect(0, 0, ActualWidth, ActualHeight), 8, 8);
        var samples = Samples;
        if (samples == null || samples.Count < 2)
        {
            DrawPlaceholder(dc);
            return;
        }

        var max = Math.Max(samples.Max(), 10);
        var width = ActualWidth;
        var height = Math.Max(1, ActualHeight - 12);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (var i = 0; i < samples.Count; i++)
            {
                var x = i * (width / (samples.Count - 1));
                var y = 6 + height * (1 - Math.Min(samples[i] / max, 1));
                if (i == 0)
                    ctx.BeginFigure(new Point(x, y), isFilled: false, isClosed: false);
                else
                    ctx.LineTo(new Point(x, y), isStroked: true, isSmoothJoin: false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, LinePen, geo);
    }

    private void DrawPlaceholder(DrawingContext dc)
    {
        var text = new FormattedText(
            Strings.ChartPlaceholder,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            12,
            PlaceholderBrush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var x = Math.Max(0, (ActualWidth - text.Width) / 2);
        var y = Math.Max(0, (ActualHeight - text.Height) / 2);
        dc.DrawText(text, new Point(x, y));
    }

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
