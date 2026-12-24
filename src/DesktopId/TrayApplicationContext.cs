using System.Reflection;
using Microsoft.Win32;

namespace DesktopId;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly IVirtualDesktopMonitor _virtualDesktopMonitor;
    private readonly AppSettingsStore _settingsStore;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly Dictionary<TrayIconStyle, ToolStripMenuItem> _styleMenuItems = new();
    private readonly SynchronizationContext? _uiContext;
    private AppSettings _settings;
    private Icon? _currentIcon;
    private VirtualDesktopInfo _currentDesktop;
    private bool _isAboutDialogOpen;
    private bool _disposed;

    public TrayApplicationContext(
        IVirtualDesktopMonitor virtualDesktopMonitor,
        AppSettingsStore? settingsStore = null)
    {
        ArgumentNullException.ThrowIfNull(virtualDesktopMonitor);

        _virtualDesktopMonitor = virtualDesktopMonitor;
        _settingsStore = settingsStore ?? new AppSettingsStore();
        _settings = _settingsStore.Load();
        _currentDesktop = virtualDesktopMonitor.Current;

        var iconStyleMenu = new ToolStripMenuItem("Icon Style");
        foreach (TrayIconStyle style in Enum.GetValues<TrayIconStyle>())
        {
            TrayIconStyle capturedStyle = style;
            var styleItem = new ToolStripMenuItem(style.GetDisplayName())
            {
                Checked = style == _settings.IconStyle,
            };
            styleItem.Click += (_, _) => OnIconStyleSelected(capturedStyle);
            _styleMenuItems[style] = styleItem;
            iconStyleMenu.DropDownItems.Add(styleItem);
        }

        var aboutMenuItem = new ToolStripMenuItem("About...", image: null, OnAboutClick);
        var exitMenuItem = new ToolStripMenuItem("Exit", image: null, OnExitClick);

        _contextMenu = new ContextMenuStrip();
        _contextMenu.Items.Add(iconStyleMenu);
        _contextMenu.Items.Add(new ToolStripSeparator());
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

        Icon nextIcon = TrayIconRenderer.RenderTextIcon(
            _currentDesktop.DisplayNumber,
            isLightTaskbar,
            iconSize,
            _settings.IconStyle);
        Icon? previousIcon = _currentIcon;

        _currentIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;

        previousIcon?.Dispose();
    }

    private void OnIconStyleSelected(TrayIconStyle style)
    {
        if (_settings.IconStyle == style)
        {
            return;
        }

        _settings = _settings with { IconStyle = style };
        foreach ((TrayIconStyle itemStyle, ToolStripMenuItem item) in _styleMenuItems)
        {
            item.Checked = itemStyle == style;
        }

        RenderCurrentIcon();
        _settingsStore.Save(_settings);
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
