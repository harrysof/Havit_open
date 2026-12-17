using System.Windows.Media;

namespace HavitOpen.ViewModels;

public enum AppPage
{
    Device,
    Settings,
    Restore,
    Help
}

public enum DeviceState
{
    Scanning,
    Healthy,
    NeedsRepair,
    NotFound,
    Error
}

public static class Palette
{
    public static SolidColorBrush Brush(string hex)
    {
        Color color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static readonly SolidColorBrush Ink = Brush("#162133");
    public static readonly SolidColorBrush InkSoft = Brush("#5A6679");
    public static readonly SolidColorBrush InkFaint = Brush("#8A95A8");
    public static readonly SolidColorBrush White = Brush("#FFFFFF");
    public static readonly SolidColorBrush Primary = Brush("#2F5BEA");
    public static readonly SolidColorBrush PrimarySoft = Brush("#E9EFFF");
    public static readonly SolidColorBrush Line = Brush("#E3E8F0");
    public static readonly SolidColorBrush SurfaceMuted = Brush("#F7F9FC");
    public static readonly SolidColorBrush Success = Brush("#0E8A64");
    public static readonly SolidColorBrush SuccessInk = Brush("#0A6B4E");
    public static readonly SolidColorBrush SuccessBg = Brush("#E4F5EE");
    public static readonly SolidColorBrush Warning = Brush("#B96A0C");
    public static readonly SolidColorBrush WarningInk = Brush("#8C4E08");
    public static readonly SolidColorBrush WarningBg = Brush("#FFF2DE");
    public static readonly SolidColorBrush Danger = Brush("#C43E4C");
    public static readonly SolidColorBrush DangerInk = Brush("#9E2C3A");
    public static readonly SolidColorBrush DangerBg = Brush("#FDECEF");
    public static readonly SolidColorBrush DarkCard = Brush("#18263B");
    public static readonly SolidColorBrush DarkCardMuted = Brush("#B6C5D8");
    public static readonly SolidColorBrush Teal = Brush("#5BE6D0");
    public static readonly SolidColorBrush Amber = Brush("#FFB65C");
    public static readonly SolidColorBrush SlateBadge = Brush("#9FB3CB");
    public static readonly SolidColorBrush ScanBlue = Brush("#8BC9FF");
    public static readonly SolidColorBrush DeepNavyText = Brush("#102332");

    public static Brush FromRgb(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public static SolidColorBrush Alpha(string hexColor, byte alpha)
    {
        Color c = (Color)ColorConverter.ConvertFromString(hexColor);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }
}

public sealed class DpiStageItem
{
    public int Number { get; init; }
    public string DpiText { get; init; } = "";
    public string Caption { get; init; } = "";
    public bool IsActive { get; init; }
    public Brush DotBrush { get; init; } = Palette.Ink;
    public Brush DotRingBrush { get; init; } = Palette.Line;
    public Brush Background { get; init; } = Palette.SurfaceMuted;
    public Brush BorderBrush { get; init; } = Palette.Line;
    public Brush ValueBrush { get; init; } = Palette.Ink;
    public Brush CaptionBrush { get; init; } = Palette.InkSoft;
}

public sealed class HealthCheckItem
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string StateText { get; init; } = "";
    public bool Ok { get; init; }
    public Brush BadgeBackground { get; init; } = Palette.SuccessBg;
    public Brush BadgeForeground { get; init; } = Palette.SuccessInk;
    public Brush StateBackground { get; init; } = Palette.SuccessBg;
    public Brush StateForeground { get; init; } = Palette.SuccessInk;
    public Brush GlyphBrush { get; init; } = Palette.Success;
    public string Glyph { get; init; } = "✓";
}

public sealed class ColorSwatchItem
{
    public string Name { get; init; } = "";
    public string Hex { get; init; } = "";
    public Brush Swatch { get; init; } = Palette.Ink;
    public Brush Ring { get; init; } = Palette.Line;
}

public sealed class FireKeyItem
{
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
}

public sealed class DetailRowItem
{
    public string Label { get; init; } = "";
    public string Value { get; init; } = "";
    public bool IsMono { get; init; }
}

public sealed class InsightItem
{
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public string BadgeText { get; init; } = "";
    public Brush Background { get; init; } = Palette.SurfaceMuted;
    public Brush BorderBrush { get; init; } = Palette.Line;
    public Brush BadgeBackground { get; init; } = Palette.SuccessBg;
    public Brush BadgeForeground { get; init; } = Palette.SuccessInk;
    public Brush GlyphBrush { get; init; } = Palette.Success;
    public string Glyph { get; init; } = "✓";
}

public sealed class FindingItem
{
    public string Title { get; init; } = "";
    public string Explanation { get; init; } = "";
    public string NextStepsText { get; init; } = "";
    public string Technical { get; init; } = "";
    public bool HasNextSteps { get; init; }
    public bool HasTechnical { get; init; }
    public string SeverityLabel { get; init; } = "";
    public Brush BadgeBackground { get; init; } = Palette.PrimarySoft;
    public Brush BadgeForeground { get; init; } = Palette.Primary;
}

public sealed class CompareRowItem
{
    public string Label { get; init; } = "";
    public string Before { get; init; } = "";
    public string After { get; init; } = "";
    public bool Changes { get; init; }
    public Brush AfterForeground { get; init; } = Palette.Ink;
}

public sealed class RestoreStepItem
{
    public string Label { get; init; } = "";
    public string Glyph { get; init; } = "";
    public Brush CircleBackground { get; init; } = Palette.SurfaceMuted;
    public Brush CircleForeground { get; init; } = Palette.InkFaint;
    public Brush LabelForeground { get; init; } = Palette.InkFaint;
    public Brush LineBrush { get; init; } = Palette.Line;
    public bool ShowLine { get; init; }
}
