using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace MoneyPenny.App.Infrastructure;

public sealed class ThemeService
{
    /// <summary>Markenfarbe (Indigo wie der Hero-Bereich) statt der Windows-Akzentfarbe.</summary>
    private static readonly Color BrandAccent = Color.FromRgb(0x63, 0x66, 0xF1);

    private readonly AppSettingsStore _settings;
    private readonly HashSet<Window> _watchedWindows = [];
    private bool _applyingAccent;

    public ThemeService(AppSettingsStore settings)
    {
        _settings = settings;
        // WPF-UI setzt bei jedem Themewechsel (auch durch den SystemThemeWatcher) wieder die Systemakzentfarbe.
        ApplicationThemeManager.Changed += (theme, _) => ApplyBrandAccent(theme);
    }

    public AppTheme Current => _settings.Current.Theme;

    public void Apply(AppTheme theme)
    {
        _settings.Current.Theme = theme;
        _settings.Save();
        ApplyCurrent();
    }

    public void ApplyCurrent()
    {
        if (Current == AppTheme.System)
        {
            ApplicationThemeManager.ApplySystemTheme(true);
        }
        else
        {
            ApplicationThemeManager.Apply(Current == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.Mica);
        }
        ApplyBrandAccent(ApplicationThemeManager.GetAppTheme());
    }

    /// <summary>Folgt bei "System" dem Windows-Farbmodus, auch wenn er sich zur Laufzeit ändert.</summary>
    public void Attach(Window window)
    {
        if (_watchedWindows.Add(window))
        {
            SystemThemeWatcher.Watch(window, WindowBackdropType.Mica, true);
            window.Closed += (_, _) => _watchedWindows.Remove(window);
        }
    }

    private void ApplyBrandAccent(ApplicationTheme theme)
    {
        if (_applyingAccent)
        {
            return;
        }
        _applyingAccent = true;
        try
        {
            ApplicationAccentColorManager.Apply(BrandAccent, theme);
        }
        finally
        {
            _applyingAccent = false;
        }
    }
}
