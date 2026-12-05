using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using MoneyPenny.App.Views;

namespace MoneyPenny.App.Infrastructure.Security;

/// <summary>
/// Sperrt MoneyPenny nach <see cref="AppSettings.AutoLockMinutes"/> ohne Eingabe und wenn Windows gesperrt wird:
/// Das Hauptfenster wird ausgeblendet, der Sperrbildschirm verlangt Passwort oder Windows Hello.
/// Ist gerade ein Dialog offen (z. B. eine halb ausgefüllte Buchung), wartet die Sperre, bis er geschlossen ist,
/// damit keine Eingaben verloren gehen. Die Datenbank bleibt dabei geöffnet.
/// </summary>
public sealed class AppLock(AppSettingsStore settings, IServiceProvider services, ThemeService themes, ILogger<AppLock> log)
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(20);

    private Window? _main;
    private DateTime _lastInput = DateTime.UtcNow;
    private Point _lastMousePosition;
    private bool _lockRequested;
    private bool _isLocked;

    public void Start(Window main)
    {
        _main = main;
        InputManager.Current.PreProcessInput += (_, e) =>
        {
            if (IsUserActivity(e.StagingItem.Input))
            {
                _lastInput = DateTime.UtcNow;
            }
        };
        var timer = new DispatcherTimer { Interval = CheckInterval };
        timer.Tick += (_, _) => LockIfDue();
        timer.Start();

        SystemEvents.SessionSwitch += OnSessionSwitch;
        main.Closed += (_, _) => SystemEvents.SessionSwitch -= OnSessionSwitch;
    }

    /// <summary>
    /// Tasten, Klicks, Mausrad und echte Mausbewegungen. WPF meldet auch Bewegungen, wenn sich nur das Layout unter dem
    /// ruhenden Mauszeiger ändert – die zählen nicht, sonst würde nie gesperrt.
    /// </summary>
    private bool IsUserActivity(InputEventArgs input)
    {
        switch (input)
        {
            case KeyboardEventArgs or MouseButtonEventArgs or MouseWheelEventArgs:
                return true;
            case MouseEventArgs when _main is { IsVisible: true }:
                var position = _main.PointToScreen(Mouse.GetPosition(_main));
                var moved = position != _lastMousePosition;
                _lastMousePosition = position;
                return moved;
            default:
                return false;
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            _lockRequested = true;
            System.Windows.Application.Current.Dispatcher.BeginInvoke(LockIfDue);
        }
    }

    private void LockIfDue()
    {
        var minutes = settings.Current.AutoLockMinutes;
        var idle = minutes > 0 && DateTime.UtcNow - _lastInput >= TimeSpan.FromMinutes(minutes);
        if (_isLocked || _main is null || !(idle || _lockRequested) || HasOpenDialog())
        {
            return;
        }
        Lock(idle ? $"{minutes} Minuten ohne Eingabe" : "Windows gesperrt");
    }

    private bool HasOpenDialog() =>
        System.Windows.Application.Current.Windows.OfType<Window>().Any(w => w != _main && w.IsVisible);

    private void Lock(string reason)
    {
        _isLocked = true;
        _lockRequested = false;
        log.LogInformation("MoneyPenny gesperrt ({Reason})", reason);
        _main!.Hide();

        var login = services.GetRequiredService<LoginWindow>();
        login.ViewModel.SetLockScreen();
        themes.Attach(login);
        if (login.ShowDialog() != true)
        {
            System.Windows.Application.Current.Shutdown();
            return;
        }

        log.LogInformation("Sperre aufgehoben");
        _lastInput = DateTime.UtcNow;
        _isLocked = false;
        _main.Show();
        _main.Activate();
    }
}
