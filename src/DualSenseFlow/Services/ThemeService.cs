using System.Windows;
using System.Windows.Media;
using DualSenseFlow.Core.Models;
using Wpf.Ui.Appearance;
using MediaColor = System.Windows.Media.Color;

namespace DualSenseFlow.Services;

public sealed record ThemeDescriptor(
    AppThemeId Id,
    string Name,
    string Description,
    bool IsLight,
    string SwatchCanvas,
    string SwatchCard,
    string SwatchBorder);

public sealed record AccentDescriptor(
    AppAccentId Id,
    string Name,
    string SwatchHex);

/// <summary>
/// Manages instant, restart-free dynamic WPF ResourceDictionary switching across
/// 4 curated eye-comfort themes and 4 tasteful subtle accent presets.
/// </summary>
public sealed class ThemeService
{
    private const string ThemeUriMarker = "Themes/";

    public static IReadOnlyList<ThemeDescriptor> AvailableThemes { get; } =
    [
        new(AppThemeId.StealthOled, "Stealth OLED", "Matte deep black, soft charcoal surfaces, zero glare.", false, "#090A0D", "#13151B", "#232732"),
        new(AppThemeId.ObsidianSlate, "Obsidian Slate", "Calm dark slate-gray tuned for long low-strain sessions.", false, "#11151D", "#1B212E", "#2D3649"),
        new(AppThemeId.BrushedGraphite, "Brushed Graphite", "Neutral dark titanium and machined graphite tones.", false, "#161719", "#222428", "#35383F"),
        new(AppThemeId.PorcelainLight, "Porcelain Light", "Soft warm off-white for bright rooms, never harsh white.", true, "#F2F0EC", "#F8F7F4", "#DAD6CC")
    ];

    public static IReadOnlyList<AccentDescriptor> AvailableAccents { get; } =
    [
        new(AppAccentId.MonochromeSilver, "Monochrome Silver", "#DCE1EA"),
        new(AppAccentId.IceBlue, "Ice Blue", "#7AA8E8"),
        new(AppAccentId.MutedEmerald, "Muted Emerald", "#5CC491"),
        new(AppAccentId.WarmAmber, "Warm Amber", "#E0A458")
    ];

    private readonly ProfileStorageService _profileStorage;
    private ResourceDictionary? _activeThemeDictionary;

    public AppThemeId CurrentTheme { get; private set; } = AppThemeId.StealthOled;
    public AppAccentId CurrentAccent { get; private set; } = AppAccentId.MonochromeSilver;
    public bool IsLightTheme => CurrentTheme == AppThemeId.PorcelainLight;

    public event Action<AppThemeId, AppAccentId>? AppearanceChanged;

    public ThemeService(ProfileStorageService profileStorage)
    {
        _profileStorage = profileStorage;
    }

    public void InitializeFromSettings()
    {
        Apply(_profileStorage.Settings.Theme, _profileStorage.Settings.Accent, persist: false);
    }

    public void SetTheme(AppThemeId theme) => Apply(theme, CurrentAccent, persist: true);

    public void SetAccent(AppAccentId accent) => Apply(CurrentTheme, accent, persist: true);

    public void Apply(AppThemeId theme, AppAccentId accent, bool persist = true)
    {
        CurrentTheme = theme;
        CurrentAccent = accent;

        bool isLight = theme == AppThemeId.PorcelainLight;
        var app = System.Windows.Application.Current;
        if (app is not null)
        {
            // 1. Apply WPF-UI base Light/Dark control chrome (sliders, combos, toggles, scrollbars)
            try
            {
                ApplicationThemeManager.Apply(isLight ? ApplicationTheme.Light : ApplicationTheme.Dark, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);
            }
            catch
            {
                // Ignore if WPF-UI backdrop APIs are unavailable on older shells
            }

            // 2. Swap active Theme surface palette dictionary cleanly
            string uriPath = theme switch
            {
                AppThemeId.ObsidianSlate => "Themes/ObsidianSlate.xaml",
                AppThemeId.BrushedGraphite => "Themes/BrushedGraphite.xaml",
                AppThemeId.PorcelainLight => "Themes/PorcelainLight.xaml",
                _ => "Themes/StealthOled.xaml"
            };

            var merged = app.Resources.MergedDictionaries;
            if (_activeThemeDictionary is not null)
            {
                merged.Remove(_activeThemeDictionary);
            }
            else
            {
                // Remove initial startup theme dictionary declared in App.xaml
                var initial = merged.FirstOrDefault(d =>
                    d.Source is not null &&
                    d.Source.OriginalString.Contains(ThemeUriMarker, StringComparison.OrdinalIgnoreCase));
                if (initial is not null)
                    merged.Remove(initial);
            }

            var newDict = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/{uriPath}", UriKind.Absolute)
            };
            merged.Add(newDict);
            _activeThemeDictionary = newDict;

            // 3. Apply contrast-adapted subtle Accent resources dynamically
            var (accentColor, hoverColor, subtleColor, fgOnAccent) = ResolveAccentPalette(accent, isLight);

            app.Resources["AccentColor"] = accentColor;
            app.Resources["AccentBrush"] = Freeze(new SolidColorBrush(accentColor));
            app.Resources["AccentHoverBrush"] = Freeze(new SolidColorBrush(hoverColor));
            app.Resources["AccentSubtleBrush"] = Freeze(new SolidColorBrush(subtleColor));
            app.Resources["AccentForegroundBrush"] = Freeze(new SolidColorBrush(fgOnAccent));

            // Keep WPF-UI's internal accent controls (ToggleSwitch, Slider, etc.) synced to our subtle accent
            try
            {
                ApplicationAccentColorManager.Apply(accentColor, isLight ? ApplicationTheme.Light : ApplicationTheme.Dark);
            }
            catch
            {
                // Safe fallback
            }
        }

        if (persist)
        {
            _profileStorage.Settings.Theme = theme;
            _profileStorage.Settings.Accent = accent;
            _profileStorage.SaveSettings();
        }

        AppearanceChanged?.Invoke(theme, accent);
    }

    private static (MediaColor Accent, MediaColor Hover, MediaColor Subtle, MediaColor ForegroundOnAccent) ResolveAccentPalette(
        AppAccentId accent,
        bool isLight)
    {
        if (isLight)
        {
            return accent switch
            {
                AppAccentId.IceBlue => (
                    MediaColor.FromRgb(47, 107, 184),
                    MediaColor.FromRgb(37, 89, 158),
                    MediaColor.FromArgb(26, 47, 107, 184),
                    MediaColor.FromRgb(250, 250, 250)),
                AppAccentId.MutedEmerald => (
                    MediaColor.FromRgb(34, 130, 86),
                    MediaColor.FromRgb(26, 109, 71),
                    MediaColor.FromArgb(26, 34, 130, 86),
                    MediaColor.FromRgb(250, 250, 250)),
                AppAccentId.WarmAmber => (
                    MediaColor.FromRgb(178, 110, 30),
                    MediaColor.FromRgb(152, 92, 22),
                    MediaColor.FromArgb(28, 178, 110, 30),
                    MediaColor.FromRgb(250, 250, 250)),
                _ => ( // Monochrome Silver adapts to refined dark graphite ink on Porcelain Light
                    MediaColor.FromRgb(42, 46, 56),
                    MediaColor.FromRgb(28, 31, 38),
                    MediaColor.FromArgb(20, 42, 46, 56),
                    MediaColor.FromRgb(248, 247, 244))
            };
        }

        return accent switch
        {
            AppAccentId.IceBlue => (
                MediaColor.FromRgb(122, 168, 232),
                MediaColor.FromRgb(145, 184, 240),
                MediaColor.FromArgb(32, 122, 168, 232),
                MediaColor.FromRgb(12, 16, 24)),
            AppAccentId.MutedEmerald => (
                MediaColor.FromRgb(92, 196, 145),
                MediaColor.FromRgb(116, 210, 164),
                MediaColor.FromArgb(30, 92, 196, 145),
                MediaColor.FromRgb(11, 20, 16)),
            AppAccentId.WarmAmber => (
                MediaColor.FromRgb(224, 164, 88),
                MediaColor.FromRgb(236, 182, 112),
                MediaColor.FromArgb(32, 224, 164, 88),
                MediaColor.FromRgb(22, 16, 10)),
            _ => ( // Default Monochrome Silver / Soft White
                MediaColor.FromRgb(220, 225, 234),
                MediaColor.FromRgb(238, 241, 246),
                MediaColor.FromArgb(26, 220, 225, 234),
                MediaColor.FromRgb(14, 16, 21))
        };
    }

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        if (brush.CanFreeze) brush.Freeze();
        return brush;
    }
}
