using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

namespace Acortube.UI;

/// <summary>직접 그린 아이콘 (24x24 칸 기준 선 그림). 어떤 화면 배율에서도 선명하고 색을 바꾸기 쉬워요.</summary>
public static class Icons
{
    private static string Circle(double cx, double cy, double r)
    {
        var c = CultureInfo.InvariantCulture;
        return string.Format(c, "M{0},{1} a{2},{2} 0 1,0 {3},0 a{2},{2} 0 1,0 {4},0 Z", cx - r, cy, r, 2 * r, -2 * r);
    }

    private static string Gear()
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        for (int i = 0; i < 8; i++)
        {
            double a = i * 45;
            foreach (var (r, d) in new[] { (7.0, -15.0), (9.6, -9.0), (9.6, 9.0), (7.0, 15.0) })
            {
                double rad = (a + d) * Math.PI / 180;
                double x = 12 + r * Math.Sin(rad), y = 12 - r * Math.Cos(rad);
                sb.Append(sb.Length == 0 ? "M" : " L").Append(x.ToString("0.###", c)).Append(',').Append(y.ToString("0.###", c));
            }
        }
        sb.Append(" Z ").Append(Circle(12, 12, 3));
        return sb.ToString();
    }

    /// <summary>(선 그림, 채운 그림)</summary>
    private static (string? Stroke, string? Fill) Def(string name) => name switch
    {
        "close" => ("M6.5,6.5 L17.5,17.5 M17.5,6.5 L6.5,17.5", null),
        "kebab" => (null, Circle(12, 5.2, 1.9) + " " + Circle(12, 12, 1.9) + " " + Circle(12, 18.8, 1.9)),
        "folder" => ("M3.2,6.8 L9,6.8 L11,9 L20.8,9 L20.8,18.6 L3.2,18.6 Z", null),
        "download" => ("M12,4 L12,14.5 M7.5,10 L12,14.5 L16.5,10 M5,19.5 L19,19.5", null),
        "retry" => ("M19.2,12 A7.2,7.2 0 1 1 17,6.8 M17.6,3.4 L17.6,7.4 L13.6,7.4", null),
        "gear" => (Gear(), null),
        "info" => (Circle(12, 12, 9) + " M12,11 L12,16.6", Circle(12, 7.9, 1.15)),
        "music" => ("M9,17.5 L9,5.8 L19,3.8 L19,15.5 " + Circle(6.6, 17.5, 2.4) + " " + Circle(16.6, 15.5, 2.4), null),
        "video" => ("M3.5,6.5 L15,6.5 L15,17.5 L3.5,17.5 Z M15,10.3 L20.5,7.3 L20.5,16.7 L15,13.7 Z", null),
        "check_circle" => (Circle(12, 12, 9) + " M8,12.4 L10.9,15.2 L16.2,9.4", null),
        "error_circle" => (Circle(12, 12, 9) + " M12,7.4 L12,12.8", Circle(12, 16.3, 1.15)),
        "link_play" => ("M10.2,13.8 L13.8,10.2 M11.4,7.2 L13.2,5.4 A3.8,3.8 0 0 1 18.6,10.8 L16.8,12.6 "
                        + "M7.2,11.4 L5.4,13.2 A3.8,3.8 0 0 0 10.8,18.6 L12.6,16.8", null),
        "chevron" => ("M7,9.5 L12,14.5 L17,9.5", null),
        "plus" => ("M12,6 L12,18 M6,12 L18,12", null),
        "minus" => ("M6,12 L18,12", null),
        "bell" => ("M6,16.5 L6,11 A6,6 0 0 1 18,11 L18,16.5 L19.5,18 L4.5,18 Z M10,20.5 L14,20.5", null),
        _ => ("M4,4 L20,20", null),
    };

    public static Control Make(string name, string color = Look.Icon, double size = 20, double thickness = 1.8)
    {
        var (stroke, fill) = Def(name);
        var brush = Look.Brush(color);
        var canvas = new Canvas { Width = 24, Height = 24 };
        if (stroke != null)
            canvas.Children.Add(new Path
            {
                Data = Geometry.Parse(stroke), Stroke = brush, StrokeThickness = thickness,
                StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            });
        if (fill != null)
            canvas.Children.Add(new Path { Data = Geometry.Parse(fill), Fill = brush });
        return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false };
    }
}
