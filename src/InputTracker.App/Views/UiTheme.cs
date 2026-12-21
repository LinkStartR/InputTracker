using System.Windows;
using System.Windows.Media;

namespace InputTracker;

internal enum UiThemeKind
{
    Light,
    Dark,
    System
}

internal sealed record UiThemePalette(
    string WindowBackground,
    string CardBackground,
    string SubtleBackground,
    string PrimaryText,
    string SecondaryText,
    string Border,
    string Accent,
    string AccentSoft,
    string SidebarBackground,
    string SidebarText,
    string SidebarMutedText,
    string SidebarSelection,
    string AccentText,
    IReadOnlyList<string> HeatFills,
    IReadOnlyList<string> HeatTexts);

internal static class UiThemeCatalog
{
    public static UiThemePalette Light { get; } = new(
        "#FFFFFFFF", "#FFFFFFFF", "#FFE6EFF9", "#FF112C49", "#FF344F6B",
        "#FFCCDDEF", "#FF115FAF", "#FFD7EAFE", "#FFF3F8FF", "#FF124C8B",
        "#FF344F6B", "#FFFFFFFF", "#FFFFFFFF",
        ["#FFE8EFF9", "#FFCADAFF", "#FF96BEFA", "#FF629FE9", "#FF2265B7", "#FF123C82"],
        ["#FF0F172A", "#FF0F172A", "#FF0F172A", "#FF0F172A", "#FFFFFFFF", "#FFFFFFFF"]);

    public static UiThemePalette Dark { get; } = new(
        "#FF101D35", "#FF1B304E", "#FF293F5D", "#FFEDF6FF", "#FFC5D8F4",
        "#FF38516F", "#FF98CCFF", "#FF284D75", "#FF1D3553", "#FFEDF6FF",
        "#FFC5D8F4", "#FF125599", "#FF092441",
        ["#FF24374F", "#FF2B5079", "#FF33659D", "#FF6EA4F1", "#FF98CCFF", "#FFCEEAFF"],
        ["#FFF8FAFC", "#FFF8FAFC", "#FFF8FAFC", "#FF0F172A", "#FF0F172A", "#FF0F172A"]);
}

internal static class UiThemeController
{
    private static bool _followSystem;

    public static void StopFollowingSystem()
    {
        if (!_followSystem) return;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        _followSystem = false;
    }

    private static void OnPreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs args)
    {
        var app = System.Windows.Application.Current;
        app?.Dispatcher.InvokeAsync(() =>
        {
            if (_followSystem) ApplyPalette(app.Resources, ReadSystemTheme());
        });
    }

    private static UiThemeKind ReadSystemTheme()
    {
        try
        {
            return Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0 ? UiThemeKind.Dark : UiThemeKind.Light;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            return UiThemeKind.Light;
        }
    }

    public static void Apply(ResourceDictionary resources, UiThemeKind theme)
    {
        ArgumentNullException.ThrowIfNull(resources);
        StopFollowingSystem();
        if (theme == UiThemeKind.System)
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            _followSystem = true;
            theme = ReadSystemTheme();
        }
        ApplyPalette(resources, theme);
    }

    private static void ApplyPalette(ResourceDictionary resources, UiThemeKind theme)
    {
        UiThemePalette palette = theme == UiThemeKind.Dark ? UiThemeCatalog.Dark : UiThemeCatalog.Light;

        SetColor(resources, "WindowBackgroundColor", palette.WindowBackground);
        SetColor(resources, "CardBackgroundColor", palette.CardBackground);
        SetColor(resources, "SubtleBackgroundColor", palette.SubtleBackground);
        SetColor(resources, "PrimaryTextColor", palette.PrimaryText);
        SetColor(resources, "SecondaryTextColor", palette.SecondaryText);
        SetColor(resources, "BorderColor", palette.Border);
        SetColor(resources, "AccentColor", palette.Accent);
        SetColor(resources, "AccentSoftColor", palette.AccentSoft);
        SetColor(resources, "SidebarBackgroundColor", palette.SidebarBackground);
        SetColor(resources, "SidebarTextColor", palette.SidebarText);
        SetColor(resources, "SidebarMutedTextColor", palette.SidebarMutedText);
        SetColor(resources, "SidebarSelectionColor", palette.SidebarSelection);
        SetColor(resources, "AccentTextColor", palette.AccentText);

        SetBrush(resources, "LandscapeTint", theme == UiThemeKind.Dark ? "#99102341" : "#22F3FAFF");
        SetBrush(resources, "GlassSurface", theme == UiThemeKind.Dark ? "#DE112641" : "#DDF8FBFF");
        SetBrush(resources, "GlassEdge", theme == UiThemeKind.Dark ? "#364CA4E9" : "#AAFFFFFF");
        SetBrush(resources, "NavigationSurface", theme == UiThemeKind.Dark ? "#77203356" : "#78FFFFFF");
        SetBrush(resources, "RecordingBrush", theme == UiThemeKind.Dark ? "#FF65EDC2" : "#FF067863");
        SetBrush(resources, "WindowBackgroundBrush", palette.WindowBackground);
        SetBrush(resources, "CardBackgroundBrush", palette.CardBackground);
        SetBrush(resources, "SubtleBackgroundBrush", palette.SubtleBackground);
        SetBrush(resources, "PrimaryTextBrush", palette.PrimaryText);
        SetBrush(resources, "SecondaryTextBrush", palette.SecondaryText);
        SetBrush(resources, "BorderBrush", palette.Border);
        SetBrush(resources, "AccentBrush", palette.Accent);
        SetBrush(resources, "MouseAccentBrush", theme == UiThemeKind.Dark ? "#FFFBB7DB" : "#FF913F77");
        SetBrush(resources, "AccentSoftBrush", palette.AccentSoft);
        SetBrush(resources, "SidebarBackgroundBrush", palette.SidebarBackground);
        SetBrush(resources, "SidebarTextBrush", palette.SidebarText);
        SetBrush(resources, "SidebarMutedTextBrush", palette.SidebarMutedText);
        SetBrush(resources, "SidebarSelectionBrush", palette.SidebarSelection);
        SetBrush(resources, "AccentTextBrush", palette.AccentText);

        for (int level = 0; level < KeyboardHeatScale.LevelCount; level++)
        {
            SetBrush(resources, $"HeatmapLevel{level}Brush", palette.HeatFills[level]);
            SetBrush(resources, $"HeatmapLevel{level}TextBrush", palette.HeatTexts[level]);
        }
    }

    private static void SetColor(ResourceDictionary resources, string key, string value) =>
        resources[key] = (System.Windows.Media.Color)
            System.Windows.Media.ColorConverter.ConvertFromString(value)!;

    private static void SetBrush(ResourceDictionary resources, string key, string value)
    {
        var brush = new SolidColorBrush((System.Windows.Media.Color)
            System.Windows.Media.ColorConverter.ConvertFromString(value)!);
        brush.Freeze();
        resources[key] = brush;
    }
}
