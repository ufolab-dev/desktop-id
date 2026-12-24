namespace DesktopId;

internal interface IVirtualDesktopMonitor : IDisposable
{
    VirtualDesktopInfo Current { get; }
    event EventHandler<VirtualDesktopInfo>? DesktopChanged;
    void Start();
}
