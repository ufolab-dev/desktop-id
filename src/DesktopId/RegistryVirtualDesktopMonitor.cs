using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace DesktopId;

internal sealed partial class RegistryVirtualDesktopMonitor : IVirtualDesktopMonitor
{
    private const uint RegNotifyChangeName = 0x00000001;
    private const uint RegNotifyChangeLastSet = 0x00000004;
    private const uint WatchFilter = RegNotifyChangeName | RegNotifyChangeLastSet;
    private const int FallbackResyncIntervalMs = 2000;

    private readonly CancellationTokenSource _cts = new();
    private readonly Lock _stateLock = new();
    private VirtualDesktopInfo _current;
    private Thread? _watcherThread;
    private bool _started;
    private bool _disposed;

    public RegistryVirtualDesktopMonitor()
    {
        _current = RegistryVirtualDesktopReader.ReadCurrent();
    }

    public VirtualDesktopInfo Current
    {
        get
        {
            lock (_stateLock)
            {
                return _current;
            }
        }
    }

    public event EventHandler<VirtualDesktopInfo>? DesktopChanged;

    public void Start()
    {
        lock (_stateLock)
        {
            if (_started || _disposed)
            {
                return;
            }

            _started = true;
            _watcherThread = new Thread(WatchLoop)
            {
                IsBackground = true,
                Name = "VirtualDesktopRegistryWatcher"
            };
            _watcherThread.Start();
        }
    }

    private void WatchLoop()
    {
        CancellationToken token = _cts.Token;
        var registrations = new List<WatchedKeyRegistration>(2);

        try
        {
            TryRegisterWatch(
                RegistryVirtualDesktopReader.VirtualDesktopsRegistryPath,
                watchSubtree: true,
                registrations);

            TryRegisterWatch(
                RegistryVirtualDesktopReader.GetSessionVirtualDesktopsRegistryPath(),
                watchSubtree: false,
                registrations);

            // Initial refresh right after arming watchers so changes between constructor and Start() are never missed.
            RefreshAndNotifyIfChanged();

            WaitHandle[] waitHandles = new WaitHandle[registrations.Count + 1];
            waitHandles[0] = token.WaitHandle;
            for (int i = 0; i < registrations.Count; i++)
            {
                waitHandles[i + 1] = registrations[i].Signal;
            }

            while (!token.IsCancellationRequested)
            {
                int signaledIndex = WaitHandle.WaitAny(waitHandles, FallbackResyncIntervalMs);
                if (signaledIndex == 0 || token.IsCancellationRequested)
                {
                    break;
                }

                if (signaledIndex >= 1 && signaledIndex <= registrations.Count)
                {
                    WatchedKeyRegistration reg = registrations[signaledIndex - 1];
                    ArmWatcher(reg);
                }

                RefreshAndNotifyIfChanged();
            }
        }
        finally
        {
            foreach (WatchedKeyRegistration reg in registrations)
            {
                reg.Dispose();
            }
        }
    }

    private void RefreshAndNotifyIfChanged()
    {
        VirtualDesktopInfo latest = RegistryVirtualDesktopReader.ReadCurrent();
        bool changed;

        lock (_stateLock)
        {
            if (_disposed || latest == _current)
            {
                return;
            }

            _current = latest;
            changed = true;
        }

        if (changed)
        {
            DesktopChanged?.Invoke(this, latest);
        }
    }

    private static void TryRegisterWatch(
        string subKeyPath,
        bool watchSubtree,
        List<WatchedKeyRegistration> registrations)
    {
        RegistryKey? key = null;
        AutoResetEvent? signal = null;
        try
        {
            key = Registry.CurrentUser.OpenSubKey(subKeyPath);
            if (key is null)
            {
                return;
            }

            signal = new AutoResetEvent(initialState: false);
            var registration = new WatchedKeyRegistration(key, watchSubtree, signal);
            if (ArmWatcher(registration))
            {
                registrations.Add(registration);
                key = null;
                signal = null;
            }
            else
            {
                registration.Dispose();
                key = null;
                signal = null;
            }
        }
        catch
        {
            signal?.Dispose();
            key?.Dispose();
        }
    }

    private static bool ArmWatcher(WatchedKeyRegistration registration)
    {
        int result = RegNotifyChangeKeyValue(
            registration.Key.Handle,
            registration.WatchSubtree,
            WatchFilter,
            registration.Signal.SafeWaitHandle,
            fAsynchronous: true);

        return result == 0;
    }

    public void Dispose()
    {
        Thread? threadToJoin;

        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            threadToJoin = _watcherThread;
        }

        _cts.Cancel();
        threadToJoin?.Join(TimeSpan.FromMilliseconds(500));
        _cts.Dispose();
    }

    private sealed class WatchedKeyRegistration(RegistryKey key, bool watchSubtree, AutoResetEvent signal) : IDisposable
    {
        public RegistryKey Key { get; } = key;
        public bool WatchSubtree { get; } = watchSubtree;
        public AutoResetEvent Signal { get; } = signal;

        public void Dispose()
        {
            Signal.Dispose();
            Key.Dispose();
        }
    }

    [LibraryImport("advapi32.dll")]
    private static partial int RegNotifyChangeKeyValue(
        SafeRegistryHandle hKey,
        [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
        uint dwNotifyFilter,
        SafeWaitHandle hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous);
}
