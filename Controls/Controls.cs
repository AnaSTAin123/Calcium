using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Calcium.Controls;

/// <summary>Circular progress arc drawn clockwise from 12 o'clock.</summary>
public class Arc : Shape
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(Arc),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    protected override Geometry DefiningGeometry
    {
        get
        {
            var w = double.IsNaN(Width) ? ActualWidth : Width;
            var h = double.IsNaN(Height) ? ActualHeight : Height;
            var r = (Math.Min(w, h) - StrokeThickness) / 2;
            var p = Math.Clamp(Progress, 0, 1);
            if (r <= 0 || p <= 0.0005) return Geometry.Empty;

            var c = new Point(w / 2, h / 2);
            if (p >= 0.9995) return new EllipseGeometry(c, r, r);

            var angle = p * 360;
            var rad = (angle - 90) * Math.PI / 180;
            var start = new Point(c.X, c.Y - r);
            var end = new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));

            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }
    }
}

/// <summary>Numbered step indicator. State: Todo | Active | Done.</summary>
public class StepButton : Button
{
    public static readonly DependencyProperty NumberProperty = DependencyProperty.Register(
        nameof(Number), typeof(string), typeof(StepButton), new PropertyMetadata("1"));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(string), typeof(StepButton), new PropertyMetadata("Todo"));

    public string Number
    {
        get => (string)GetValue(NumberProperty);
        set => SetValue(NumberProperty, value);
    }

    public string State
    {
        get => (string)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }
}
