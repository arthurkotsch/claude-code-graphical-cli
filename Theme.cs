using System.Windows;
using System.Windows.Media;

namespace ClaudeCodeGraphicalCLI;

/// <summary>Dunkles und helles Design. Alle Farben der Oberfläche laufen über Ressourcen "C_RRGGBB" bzw. Palette.Ui().</summary>
public static class Theme
{
    public static bool IsLight { get; private set; }
    public static event Action Changed;

    static readonly string[] Keys = { "#161514", "#1C1B1A", "#2D2B29", "#2D2C2A", "#33261F", "#33312F", "#3A2A22", "#3A3836", "#3E3C39", "#44413E", "#4A4844", "#55524D", "#6F6D66", "#77756D", "#7A4A38", "#7FD39B", "#8C8A82", "#C2C0B6", "#D8D6CC", "#D97757", "#E0A458", "#E5B84B", "#E8E6DC", "#E9A98F", "#F2F0EA", "#FAF9F5" };

    static readonly Dictionary<string, string> Light = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#1A1918"] = "#F3F0EA", ["#232220"] = "#FFFFFF", ["#2D2C2A"] = "#ECE8E0", ["#3A3836"] = "#E1DCD2",
        ["#FAF9F5"] = "#1F1D1A", ["#C2C0B6"] = "#4F4D47", ["#8C8A82"] = "#7A776F", ["#D8D6CC"] = "#33312C", ["#E8E6DC"] = "#2A2824",
        ["#161514"] = "#F7F5F0", ["#1C1B1A"] = "#F8F6F1",
        ["#7FD39B"] = "#23915A", ["#99E3B3"] = "#2FA568", ["#E0A458"] = "#B06F0C", ["#E5B84B"] = "#A97A07", ["#F2CB6E"] = "#A97A07",
        ["#E5637E"] = "#D23B5B", ["#F08098"] = "#D23B5B", ["#E9A98F"] = "#BD4F29", ["#E98F6C"] = "#BD4F29",
        ["#7FA6F5"] = "#3566CF", ["#C48BEE"] = "#8647BF", ["#66D4DB"] = "#12979F", ["#B8963F"] = "#8A6A1E",
        ["#3A2A22"] = "#F7E7DE", ["#7A4A38"] = "#E2B8A5", ["#33261F"] = "#F7E7DE", ["#5A3A2E"] = "#EBCBBB",
    };

    /// <summary>Gibt die Farbe fürs aktuelle Design zurück (dunkel = unverändert).</summary>
    public static string Map(string hex)
    {
        if (!IsLight || string.IsNullOrEmpty(hex) || hex[0] != '#' || hex.Length != 7) return hex;
        if (Light.TryGetValue(hex, out var v)) return v;
        var c = (Color)ColorConverter.ConvertFromString(hex);
        RgbToHsl(c, out var h, out var s, out var l);
        if (s > 0.45 && l is >= 0.3 and <= 0.75) return hex;          // kräftige Markenfarben bleiben
        if (l < 0.5) l = 1.0 - l * 0.95;                             // dunkle Fläche -> helle Fläche
        else l = Math.Max(0.12, (1.0 - l) * 1.15 + 0.05);            // helle Schrift -> dunkle Schrift
        return ToHex(HslToRgb(h, s * 0.8, l));
    }

    static bool SystemLight()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int i && i == 1;
        }
        catch { return false; }
    }

    public static void Apply(string mode)
    {
        bool light = mode == "light" || (mode == "system" && SystemLight());
        bool changed = light != IsLight;
        IsLight = light;
        var res = Application.Current.Resources;
        foreach (var k in Keys)
            res["C_" + k.Substring(1).ToUpperInvariant()] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Map(k)));
        void Set(string name, string hex) => res[name] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Map(hex)));
        Set("BgBrush", "#1A1918"); Set("PanelBrush", "#232220"); Set("FieldBrush", "#2D2C2A"); Set("HoverBrush", "#3A3836");
        Set("AccentBrush", "#D97757"); Set("TextBrush", "#FAF9F5"); Set("SubBrush", "#C2C0B6"); Set("DimBrush", "#8C8A82");
        if (changed) Changed?.Invoke();
    }

    static void RgbToHsl(Color c, out double h, out double s, out double l)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
        l = (mx + mn) / 2; h = s = 0;
        if (mx == mn) return;
        double d = mx - mn; s = l > 0.5 ? d / (2 - mx - mn) : d / (mx + mn);
        h = mx == r ? (g - b) / d + (g < b ? 6 : 0) : mx == g ? (b - r) / d + 2 : (r - g) / d + 4; h /= 6;
    }

    static Color HslToRgb(double h, double s, double l)
    {
        double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double F(double t) { if (t < 0) t += 1; if (t > 1) t -= 1; return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p; }
        return s == 0 ? Color.FromRgb((byte)(l * 255), (byte)(l * 255), (byte)(l * 255))
                      : Color.FromRgb((byte)(F(h + 1.0 / 3) * 255), (byte)(F(h) * 255), (byte)(F(h - 1.0 / 3) * 255));
    }

    static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}