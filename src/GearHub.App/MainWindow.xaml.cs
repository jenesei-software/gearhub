using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GearHub.App.ViewModels;

namespace GearHub.App;

/// <summary>
/// Invisible host window: GearHub lives in the tray. A single click opens the mini card with
/// battery levels; the tray menu offers refresh and exit.
/// </summary>
public partial class MainWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;

    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _trayFlyoutTimer;
    private TrayFlyoutWindow? _trayFlyout;
    private DateTime _trayFlyoutClosedAt;
    private DateTime _lastTrayUpAt;
    private bool _exiting;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        UpdateTrayIcon();
        _viewModel = viewModel;
        DataContext = viewModel;

        // A short delay before showing the card: a double click must not flash it.
        _trayFlyoutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) };
        _trayFlyoutTimer.Tick += (_, _) =>
        {
            _trayFlyoutTimer.Stop();
            ShowTrayFlyout();
        };
    }

    /// <summary>
    /// Windows-style tray icon: white on a dark taskbar, dark on a light one.
    /// Called at startup and on system theme changes (see App.ApplyTheme).
    /// </summary>
    public void UpdateTrayIcon()
    {
        Tray.IconSource = (ImageSource)FindResource(App.IsDarkTaskbar() ? "TrayIconDark" : "TrayIconLight");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // The host is invisible but must stay out of Alt+Tab.
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | WsExToolWindow);
    }

    protected override void OnClosed(EventArgs e)
    {
        _trayFlyoutTimer.Stop();
        base.OnClosed(e);
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => _ = _viewModel.RefreshAsync();

    private void OnExitClick(object sender, RoutedEventArgs e) => ExitApp();

    private void ExitApp()
    {
        _exiting = true;
        Application.Current.Shutdown();
    }

    /// <summary>
    /// A single click on the tray icon shows a mini card with device battery levels (like system flyouts).
    /// A repeated click closes it.
    /// </summary>
    private void OnTrayLeftMouseUp(object sender, RoutedEventArgs e)
    {
        if (_exiting)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var sinceLastUp = now - _lastTrayUpAt;
        _lastTrayUpAt = now;

        if (_trayFlyout is { IsVisible: true })
        {
            _trayFlyout.Close();
            return;
        }

        // The second click of a double click: do not show the card.
        if (sinceLastUp.TotalMilliseconds < 350)
        {
            _trayFlyoutTimer.Stop();
            return;
        }

        // The click closed the card that just appeared (it lost focus) — do not flash it again.
        if ((now - _trayFlyoutClosedAt).TotalMilliseconds < 350)
        {
            return;
        }

        _trayFlyoutTimer.Stop();
        _trayFlyoutTimer.Start();
    }

    private void ShowTrayFlyout()
    {
        if (_exiting || _trayFlyout is { IsVisible: true })
        {
            return;
        }

        var flyout = new TrayFlyoutWindow(_viewModel);
        flyout.Closed += (_, _) =>
        {
            _trayFlyoutClosedAt = DateTime.UtcNow;
            if (ReferenceEquals(_trayFlyout, flyout))
            {
                _trayFlyout = null;
            }
        };

        _trayFlyout = flyout;
        flyout.Show();
    }

    private void OnTrayDoubleClick(object sender, RoutedEventArgs e)
    {
        _trayFlyoutTimer.Stop();

        if (_trayFlyout is { IsVisible: true })
        {
            _trayFlyout.Close();
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr handle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr handle, int index, int newStyle);
}
