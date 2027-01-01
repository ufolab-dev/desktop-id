using System.Reflection;
using Microsoft.Win32;

namespace DesktopId;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private const int MinHighlightFadeStepDurationMs = 25;
    private const int MaxHighlightFadeStepDurationMs = 90;
    private static readonly float[] HighlightAfterglowSteps = [0.75f, 0.42f, 0.16f];

    private readonly IVirtualDesktopMonitor _virtualDesktopMonitor;
    private readonly AppSettingsStore _settingsStore;
    private readonly bool _ownsSettingsStore;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly Dictionary<TrayIconStyle, ToolStripMenuItem> _styleMenuItems = new();
    private readonly ToolStripMenuItem _highlightMenuItem;
    private readonly System.Windows.Forms.Timer _highlightTimer;
    private readonly SynchronizationContext? _uiContext;
    private AppSettings _settings;
    private Icon? _currentIcon;
    private VirtualDesktopInfo _currentDesktop;
    private float _currentHighlightLevel;
    private int _afterglowStepIndex = -1;
    private bool _isAboutDialogOpen;
    private bool _disposed;

    public TrayApplicationContext(
        IVirtualDesktopMonitor virtualDesktopMonitor,
        AppSettingsStore? settingsStore = null)
    {
        ArgumentNullException.ThrowIfNull(virtualDesktopMonitor);

        _virtualDesktopMonitor = virtualDesktopMonitor;
        _ownsSettingsStore = settingsStore is null;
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

        _highlightMenuItem = new ToolStripMenuItem("Highlight on Desktop Switch")
        {
            Checked = _settings.HighlightOnSwitch,
        };
        _highlightMenuItem.Click += OnHighlightOnSwitchClick;

        var aboutMenuItem = new ToolStripMenuItem("About...", image: null, OnAboutClick);
        var exitMenuItem = new ToolStripMenuItem("Exit", image: null, OnExitClick);

        _contextMenu = new ContextMenuStrip();
        _contextMenu.Items.Add(iconStyleMenu);
        _contextMenu.Items.Add(_highlightMenuItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(aboutMenuItem);
        _contextMenu.Items.Add(exitMenuItem);

        _highlightTimer = new System.Windows.Forms.Timer();
        _highlightTimer.Tick += OnHighlightTimerTick;

        _notifyIcon = new NotifyIcon
        {
            Text = _currentDesktop.FormatTooltip(),
            ContextMenuStrip = _contextMenu,
            Visible = false
        };

        _uiContext = SynchronizationContext.Current;

        ApplyDesktopInfo(_currentDesktop, triggerSwitchHighlight: false);
        _notifyIcon.Visible = true;

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        _settingsStore.SettingsChanged += OnSettingsChanged;
        _settingsStore.StartWatching();
        _virtualDesktopMonitor.DesktopChanged += OnDesktopChanged;
        _virtualDesktopMonitor.Start();
    }

    public void ApplyDesktopInfo(VirtualDesktopInfo desktop, bool triggerSwitchHighlight = false)
    {
        ArgumentNullException.ThrowIfNull(desktop);

        VirtualDesktopInfo previous = _currentDesktop;
        _currentDesktop = desktop;
        _notifyIcon.Text = desktop.FormatTooltip();

        if (triggerSwitchHighlight && _settings.HighlightOnSwitch && IsDesktopSwitch(previous, desktop))
        {
            StartSwitchHighlight();
            return;
        }

        RenderCurrentIcon();
    }

    internal static bool IsDesktopSwitch(VirtualDesktopInfo previous, VirtualDesktopInfo current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        if (previous.Id.HasValue && current.Id.HasValue)
        {
            return previous.Id.Value != current.Id.Value || previous.Index != current.Index;
        }

        return previous.Index != current.Index;
    }

    private void StartSwitchHighlight()
    {
        _highlightTimer.Stop();
        _afterglowStepIndex = 0;
        _currentHighlightLevel = 1f;
        RenderCurrentIcon();

        _highlightTimer.Interval = AppSettings.NormalizeHighlightDurationMs(_settings.HighlightDurationMs);
        _highlightTimer.Start();
    }

    private void StopSwitchHighlight()
    {
        _highlightTimer.Stop();
        _afterglowStepIndex = -1;
        if (_currentHighlightLevel != 0f)
        {
            _currentHighlightLevel = 0f;
            RenderCurrentIcon();
        }
    }

    private void OnHighlightTimerTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            _highlightTimer.Stop();
            return;
        }

        if (_afterglowStepIndex >= 0 && _afterglowStepIndex < HighlightAfterglowSteps.Length)
        {
            _currentHighlightLevel = HighlightAfterglowSteps[_afterglowStepIndex];
            _afterglowStepIndex++;
            int holdDurationMs = AppSettings.NormalizeHighlightDurationMs(_settings.HighlightDurationMs);
            _highlightTimer.Interval = Math.Clamp(
                holdDurationMs / 7,
                MinHighlightFadeStepDurationMs,
                MaxHighlightFadeStepDurationMs);
            RenderCurrentIcon();
            return;
        }

        StopSwitchHighlight();
    }

    private void RenderCurrentIcon()
    {
        bool isLightTaskbar = TaskbarThemeDetector.IsLightTaskbar();
        Size iconSize = SystemInformation.SmallIconSize;

        Icon nextIcon = TrayIconRenderer.RenderTextIcon(
            _currentDesktop.DisplayNumber,
            isLightTaskbar,
            iconSize,
            _settings.IconStyle,
            _currentHighlightLevel);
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

    private void OnHighlightOnSwitchClick(object? sender, EventArgs e)
    {
        bool enabled = !_settings.HighlightOnSwitch;
        _settings = _settings with { HighlightOnSwitch = enabled };
        _highlightMenuItem.Checked = enabled;
        _settingsStore.Save(_settings);

        if (enabled)
        {
            StartSwitchHighlight();
        }
        else
        {
            StopSwitchHighlight();
        }
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        PostToUiThread(() => ApplyExternalSettings(settings));
    }

    internal void ApplyExternalSettings(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings == _settings)
        {
            return;
        }

        bool styleChanged = settings.IconStyle != _settings.IconStyle;
        bool highlightDisabled = _settings.HighlightOnSwitch && !settings.HighlightOnSwitch;

        _settings = settings;

        foreach ((TrayIconStyle itemStyle, ToolStripMenuItem item) in _styleMenuItems)
        {
            item.Checked = itemStyle == _settings.IconStyle;
        }

        _highlightMenuItem.Checked = _settings.HighlightOnSwitch;

        if (highlightDisabled)
        {
            StopSwitchHighlight();
        }
        else if (styleChanged)
        {
            RenderCurrentIcon();
        }
    }

    private void OnDesktopChanged(object? sender, VirtualDesktopInfo desktop)
    {
        PostToUiThread(() => ApplyDesktopInfo(desktop, triggerSwitchHighlight: true));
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
                _settingsStore.SettingsChanged -= OnSettingsChanged;
                if (_ownsSettingsStore)
                {
                    _settingsStore.Dispose();
                }

                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                _highlightTimer.Stop();
                _highlightTimer.Tick -= OnHighlightTimerTick;
                _highlightTimer.Dispose();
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
