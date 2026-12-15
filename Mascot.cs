using System.Windows;
using System.Windows.Media;

namespace ClaudeCodeGraphicalCLI;

/// <summary>Pixel-Maskottchen im Claude-Code-Stil (eigene Nachzeichnung).</summary>
public class Mascot : FrameworkElement
{
    static readonly string[] Map =
    {
        ".XXXXXXXXXXX.",
        ".XXEXXXXXEXX.",
        "XXXEXXXXXEXXX",
        "XXXXXXXXXXXXX",
        ".XXXXXXXXXXX.",
        "..X.X...X.X..",
        "..X.X...X.X..",
    };
    protected override void OnRender(DrawingContext dc)
    {
        double u = Math.Min(ActualWidth / 13, ActualHeight / 7);
        var b = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x57)); b.Freeze();
        for (int y = 0; y < Map.Length; y++)
            for (int x = 0; x < 13; x++)
                if (Map[y][x] == 'X')
                    dc.DrawRectangle(b, null, new Rect(x * u, y * u, u + 0.4, u + 0.4));
    }
}
