using System.Windows;
using System.Windows.Media;
using DualSenseFlow.Core.Hid;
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
/// 4 curated eye-comfort themes, 4 subtle accent presets, and a fully customizable HEX accent
/// with dynamically computed hover, pressed, subtle, glow, and contrast-aware foreground shades.
/// </summary>
public sealed class ThemeService
{
    private const string ThemeUriMarker = "Themes/";
    private const string ControlOverridesMarker = "ControlOverrides.xaml";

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

    private readonly IpcClientService _ipc;
    private ResourceDictionary? _activeThemeDictionary;
    private ResourceDictionary? _controlOverridesDictionary;

    public AppThemeId CurrentTheme { get; private set; } = AppThemeId.StealthOled;
    public AppAccentId CurrentAccent { get; private set; } = AppAccentId.MonochromeSilver;
    public string CustomAccentHex { get; private set; } = "#7AA8E8";
    public bool IsLightTheme => CurrentTheme == AppThemeId.PorcelainLight;

    public event Action<AppThemeId, AppAccentId>? AppearanceChanged;

    public ThemeService(IpcClientService ipc)
    {
        _ipc = ipc;
    }

    public void InitializeFromSettings()
    {
        CustomAccentHex = string.IsNullOrWhiteSpace(_ipc.Settings.CustomAccentHex)
            ? "#7AA8E8"
            : _ipc.Settings.CustomAccentHex;
        Apply(_ipc.Settings.Theme, _ipc.Settings.Accent, CustomAccentHex, persist: false);
    }

    public void SetTheme(AppThemeId theme) => Apply(theme, CurrentAccent, CustomAccentHex, persist: true);

    public void SetAccent(AppAccentId accent) => Apply(CurrentTheme, accent, CustomAccentHex, persist: true);

    public void SetCustomAccent(string hex)
    {
        if (!SwitchSpiColorProtocol.TryParseHexRgb(hex, out byte r, out byte g, out byte b))
            return;

        string normalized = SwitchSpiColorProtocol.FormatHex(r, g, b);
        CustomAccentHex = normalized;
        Apply(CurrentTheme, AppAccentId.Custom, normalized, persist: true);
    }

    public void Apply(AppThemeId theme, AppAccentId accent, string? customHex = null, bool persist = true)
    {
        CurrentTheme = theme;
        CurrentAccent = accent;
        if (!string.IsNullOrWhiteSpace(customHex))
            CustomAccentHex = customHex;

        bool isLight = theme == AppThemeId.PorcelainLight;
        var app = System.Windows.Application.Current;
        if (app is not null)
        {
            try
            {
                ApplicationThemeManager.Apply(isLight ? ApplicationTheme.Light : ApplicationTheme.Dark, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);
            }
            catch { /* safe fallback */ }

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
                var initial = merged.FirstOrDefault(d =>
                    d.Source is not null &&
                    d.Source.OriginalString.Contains(ThemeUriMarker, StringComparison.OrdinalIgnoreCase) &&
                    !d.Source.OriginalString.Contains(ControlOverridesMarker, StringComparison.OrdinalIgnoreCase));
                if (initial is not null)
                    merged.Remove(initial);
            }

            var newDict = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/{uriPath}", UriKind.Absolute)
            };
            merged.Add(newDict);
            _activeThemeDictionary = newDict;

            var (accentColor, hoverColor, pressedColor, subtleColor, glowColor, fgOnAccent) =
                ResolveAccentPalette(accent, CustomAccentHex, isLight);

            app.Resources["AccentColor"] = accentColor;
            app.Resources["AccentGlowColor"] = glowColor;
            app.Resources["AccentBrush"] = Freeze(new SolidColorBrush(accentColor));
            app.Resources["AccentHoverBrush"] = Freeze(new SolidColorBrush(hoverColor));
            app.Resources["AccentPressedBrush"] = Freeze(new SolidColorBrush(pressedColor));
            app.Resources["AccentSubtleBrush"] = Freeze(new SolidColorBrush(subtleColor));
            app.Resources["AccentForegroundBrush"] = Freeze(new SolidColorBrush(fgOnAccent));

            // Dynamic tokens for Modern Crisp White Pill Slider & Proposal 02 Dropdown Chevron
            if (isLight)
            {
                app.Resources["SliderFillBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(27, 29, 35)));
                app.Resources["SliderGlowColor"] = MediaColor.FromArgb(90, 27, 29, 35);
                app.Resources["SliderTrackRecessedBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(227, 223, 214)));
                app.Resources["SliderTrackBorderBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(197, 192, 180)));
                app.Resources["SliderThumbBorderBrush"] = Freeze(new SolidColorBrush(MediaColor.FromArgb(40, 255, 255, 255)));
                app.Resources["ChevronInkBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(27, 29, 35)));
                app.Resources["ChevronGlowColor"] = MediaColor.FromArgb(110, 27, 29, 35);
                app.Resources["ChevronHoverBorderBrush"] = Freeze(new SolidColorBrush(MediaColor.FromArgb(90, 27, 29, 35)));
            }
            else
            {
                app.Resources["SliderFillBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(255, 255, 255)));
                app.Resources["SliderGlowColor"] = MediaColor.FromRgb(255, 255, 255);
                app.Resources["SliderTrackRecessedBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(18, 20, 26)));
                app.Resources["SliderTrackBorderBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(44, 49, 64)));
                app.Resources["SliderThumbBorderBrush"] = Freeze(new SolidColorBrush(MediaColor.FromArgb(40, 0, 0, 0)));
                app.Resources["ChevronInkBrush"] = Freeze(new SolidColorBrush(MediaColor.FromRgb(244, 247, 252)));
                app.Resources["ChevronGlowColor"] = MediaColor.FromRgb(255, 255, 255);
                app.Resources["ChevronHoverBorderBrush"] = Freeze(new SolidColorBrush(MediaColor.FromArgb(72, 255, 255, 255)));
            }

            try
            {
                ApplicationAccentColorManager.Apply(accentColor, isLight ? ApplicationTheme.Light : ApplicationTheme.Dark);
            }
            catch { /* safe fallback */ }

            // CRITICAL: Re-insert ControlOverrides.xaml LAST so WPF-UI NEVER overrides our custom Slider/ComboBox/Expander styles
            EnsureControlOverridesLast(merged);
        }

        if (persist)
        {
            _ipc.Settings.Theme = theme;
            _ipc.Settings.Accent = accent;
            _ipc.Settings.CustomAccentHex = CustomAccentHex;
            _ipc.PushAppSettings();
        }

        AppearanceChanged?.Invoke(theme, accent);
    }

    private void EnsureControlOverridesLast(ICollection<ResourceDictionary> merged)
    {
        if (_controlOverridesDictionary is not null)
        {
            merged.Remove(_controlOverridesDictionary);
        }
        else
        {
            var existing = merged.FirstOrDefault(d =>
                d.Source is not null &&
                d.Source.OriginalString.Contains(ControlOverridesMarker, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                merged.Remove(existing);
        }

        var overrides = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Themes/ControlOverrides.xaml", UriKind.Absolute)
        };
        merged.Add(overrides);
        _controlOverridesDictionary = overrides;
    }

    public static (MediaColor Accent, MediaColor Hover, MediaColor Pressed, MediaColor Subtle, MediaColor Glow, MediaColor ForegroundOnAccent)
        ComputeDynamicShades(byte r, byte g, byte b, bool isLight)
    {
        var accent = MediaColor.FromRgb(r, g, b);
        var hover = isLight ? AdjustBrightness(r, g, b, -0.12) : AdjustBrightness(r, g, b, +0.12);
        var pressed = isLight ? AdjustBrightness(r, g, b, -0.22) : AdjustBrightness(r, g, b, -0.14);
        var subtle = MediaColor.FromArgb(isLight ? (byte)28 : (byte)34, r, g, b);
        var glow = MediaColor.FromArgb(140, r, g, b);

        // WCAG relative luminance check for crisp foreground legibility
        double luminance = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
        var fg = luminance > 0.58
            ? MediaColor.FromRgb(14, 16, 21)
            : MediaColor.FromRgb(248, 249, 252);

        return (accent, hover, pressed, subtle, glow, fg);
    }

    private static MediaColor AdjustBrightness(byte r, byte g, byte b, double delta)
    {
        byte Adj(byte c) => delta >= 0
            ? (byte)Math.Clamp((int)Math.Round(c + (255 - c) * delta), 0, 255)
            : (byte)Math.Clamp((int)Math.Round(c * (1.0 + delta)), 0, 255);
        return MediaColor.FromRgb(Adj(r), Adj(g), Adj(b));
    }

    private static (MediaColor Accent, MediaColor Hover, MediaColor Pressed, MediaColor Subtle, MediaColor Glow, MediaColor ForegroundOnAccent)
        ResolveAccentPalette(AppAccentId accent, string customHex, bool isLight)
    {
        if (accent == AppAccentId.Custom &&
            SwitchSpiColorProtocol.TryParseHexRgb(customHex, out byte cr, out byte cg, out byte cb))
        {
            return ComputeDynamicShades(cr, cg, cb, isLight);
        }

        if (isLight)
        {
            return accent switch
            {
                AppAccentId.IceBlue => ComputeDynamicShades(47, 107, 184, true),
                AppAccentId.MutedEmerald => ComputeDynamicShades(34, 130, 86, true),
                AppAccentId.WarmAmber => ComputeDynamicShades(178, 110, 30, true),
                _ => ComputeDynamicShades(42, 46, 56, true)
            };
        }

        return accent switch
        {
            AppAccentId.IceBlue => ComputeDynamicShades(122, 168, 232, false),
            AppAccentId.MutedEmerald => ComputeDynamicShades(92, 196, 145, false),
            AppAccentId.WarmAmber => ComputeDynamicShades(224, 164, 88, false),
            _ => ComputeDynamicShades(220, 225, 234, false)
        };
    }

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        if (brush.CanFreeze) brush.Freeze();
        return brush;
    }
}
