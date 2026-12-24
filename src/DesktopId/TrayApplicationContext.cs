using System.Reflection;
using Microsoft.Win32;

namespace DesktopId;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly IVirtualDesktopMonitor _virtualDesktopMonitor;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly SynchronizationContext? _uiContext;
    private Icon? _currentIcon;
    private VirtualDesktopInfo _currentDesktop;
    private bool _isAboutDialogOpen;
    private bool _disposed;

    public TrayApplicationContext(IVirtualDesktopMonitor virtualDesktopMonitor)
    {
        ArgumentNullException.ThrowIfNull(virtualDesktopMonitor);

        _virtualDesktopMonitor = virtualDesktopMonitor;
        _currentDesktop = virtualDesktopMonitor.Current;

        var aboutMenuItem = new ToolStripMenuItem("About...", image: null, OnAboutClick);
        var exitMenuItem = new ToolStripMenuItem("Exit", image: null, OnExitClick);

        _contextMenu = new ContextMenuStrip();
        _contextMenu.Items.Add(aboutMenuItem);
        _contextMenu.Items.Add(exitMenuItem);

        _notifyIcon = new NotifyIcon
        {
            Text = _currentDesktop.FormatTooltip(),
            ContextMenuStrip = _contextMenu,
            Visible = false
        };

        _uiContext = SynchronizationContext.Current;

        ApplyDesktopInfo(_currentDesktop);
        _notifyIcon.Visible = true;

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _virtualDesktopMonitor.DesktopChanged += OnDesktopChanged;
        _virtualDesktopMonitor.Start();
    }

    public void ApplyDesktopInfo(VirtualDesktopInfo desktop)
    {
        ArgumentNullException.ThrowIfNull(desktop);

        _currentDesktop = desktop;
        _notifyIcon.Text = desktop.FormatTooltip();
        RenderCurrentIcon();
    }

    private void RenderCurrentIcon()
    {
        bool isLightTaskbar = TaskbarThemeDetector.IsLightTaskbar();
        Size iconSize = SystemInformation.SmallIconSize;

        Icon nextIcon = TrayIconRenderer.RenderTextIcon(_currentDesktop.DisplayNumber, isLightTaskbar, iconSize);
        Icon? previousIcon = _currentIcon;

        _currentIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;

        previousIcon?.Dispose();
    }

    private void OnDesktopChanged(object? sender, VirtualDesktopInfo desktop)
    {
        PostToUiThread(() => ApplyDesktopInfo(desktop));
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color))
        {
            return;
        }

        PostToUiThread(RenderCurrentIcon);
    }

    private void PostToUiThread(Action action)
    {
        if (_uiContext is not null)
        {
            _uiContext.Post(_ =>
            {
                if (!_disposed)
                {
                    action();
                }
            }, null);
        }
        else if (!_disposed)
        {
            action();
        }
    }

    private void OnAboutClick(object? sender, EventArgs e)
    {
        if (_isAboutDialogOpen)
        {
            return;
        }

        _isAboutDialogOpen = true;
        try
        {
            string version = GetDisplayVersion();
            string windowsVersion = WindowsVersionInfo.GetDetectedWindowsVersion();
            string message =
                $"Desktop ID\n" +
                $"Version {version}\n" +
                $"OS: {windowsVersion}\n\n" +
                $"Displays the active desktop ID in the Windows system tray.";
            MessageBox.Show(
                message,
                "About Desktop ID",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        finally
        {
            _isAboutDialogOpen = false;
        }
    }

    private void OnExitClick(object? sender, EventArgs e)
    {
        _notifyIcon.Visible = false;
        ExitThread();
    }

    private static string GetDisplayVersion()
    {
        Assembly assembly = typeof(TrayApplicationContext).Assembly;
        string? infoVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(infoVersion))
        {
            int plusIndex = infoVersion.IndexOf('+');
            return plusIndex >= 0 ? infoVersion[..plusIndex] : infoVersion;
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.1.0";
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                _virtualDesktopMonitor.DesktopChanged -= OnDesktopChanged;
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
                _contextMenu.Dispose();
                _currentIcon?.Dispose();
            }

            _disposed = true;
        }

        base.Dispose(disposing);
    }
}
