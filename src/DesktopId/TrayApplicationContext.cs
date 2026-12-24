using System.Reflection;
using Microsoft.Win32;

namespace DesktopId;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly SynchronizationContext? _uiContext;
    private Icon? _currentIcon;
    private string _currentText = "1";
    private bool _isAboutDialogOpen;
    private bool _disposed;

    public TrayApplicationContext()
    {
        var aboutMenuItem = new ToolStripMenuItem("About...", image: null, OnAboutClick);
        var exitMenuItem = new ToolStripMenuItem("Exit", image: null, OnExitClick);

        _contextMenu = new ContextMenuStrip();
        _contextMenu.Items.Add(aboutMenuItem);
        _contextMenu.Items.Add(exitMenuItem);

        _notifyIcon = new NotifyIcon
        {
            Text = "Desktop ID",
            ContextMenuStrip = _contextMenu,
            Visible = false
        };

        _uiContext = SynchronizationContext.Current;

        UpdateDisplayText(_currentText);
        _notifyIcon.Visible = true;

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    public void UpdateDisplayText(string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        _currentText = text;
        bool isLightTaskbar = TaskbarThemeDetector.IsLightTaskbar();
        Size iconSize = SystemInformation.SmallIconSize;

        Icon nextIcon = TrayIconRenderer.RenderTextIcon(_currentText, isLightTaskbar, iconSize);
        Icon? previousIcon = _currentIcon;

        _currentIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;

        previousIcon?.Dispose();
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color))
        {
            return;
        }

        if (_uiContext is not null)
        {
            _uiContext.Post(_ =>
            {
                if (!_disposed)
                {
                    UpdateDisplayText(_currentText);
                }
            }, null);
        }
        else if (!_disposed)
        {
            UpdateDisplayText(_currentText);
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
            string message = $"Desktop ID\nVersion {version}\n\nDisplays the active desktop ID in the Windows system tray.";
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
