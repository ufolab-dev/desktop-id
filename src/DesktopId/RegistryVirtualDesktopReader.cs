using System.Diagnostics;
using Microsoft.Win32;

namespace DesktopId;

internal static class RegistryVirtualDesktopReader
{
    internal const string VirtualDesktopsRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    internal const string VirtualDesktopIdsValueName = "VirtualDesktopIDs";
    internal const string CurrentVirtualDesktopValueName = "CurrentVirtualDesktop";
    internal const string DesktopsSubKeyName = "Desktops";
    internal const string DesktopNameValueName = "Name";

    private const int GuidByteLength = 16;

    public static string GetSessionVirtualDesktopsRegistryPath()
    {
        int sessionId = Process.GetCurrentProcess().SessionId;
        return $@"Software\Microsoft\Windows\CurrentVersion\Explorer\SessionInfo\{sessionId}\VirtualDesktops";
    }

    public static VirtualDesktopInfo ReadCurrent()
    {
        try
        {
            using RegistryKey? primaryKey = Registry.CurrentUser.OpenSubKey(VirtualDesktopsRegistryPath);
            byte[]? desktopIdsBytes = primaryKey?.GetValue(VirtualDesktopIdsValueName) as byte[];
            byte[]? currentDesktopBytes = primaryKey?.GetValue(CurrentVirtualDesktopValueName) as byte[];

            if (currentDesktopBytes is null || currentDesktopBytes.Length < GuidByteLength)
            {
                using RegistryKey? sessionKey = Registry.CurrentUser.OpenSubKey(GetSessionVirtualDesktopsRegistryPath());
                byte[]? sessionCurrentBytes = sessionKey?.GetValue(CurrentVirtualDesktopValueName) as byte[];
                if (sessionCurrentBytes is not null && sessionCurrentBytes.Length >= GuidByteLength)
                {
                    currentDesktopBytes = sessionCurrentBytes;
                }
            }

            return ParseSnapshot(
                desktopIdsBytes,
                currentDesktopBytes,
                resolveCustomName: id => ReadDesktopCustomName(primaryKey, id));
        }
        catch
        {
            return VirtualDesktopInfo.Default;
        }
    }

    internal static VirtualDesktopInfo ParseSnapshot(
        byte[]? desktopIdsBytes,
        byte[]? currentDesktopBytes,
        Func<Guid, string?>? resolveCustomName = null)
    {
        List<Guid> desktopIds = ParseGuidArray(desktopIdsBytes);
        Guid? currentId = TryParseSingleGuid(currentDesktopBytes);

        if (desktopIds.Count == 0)
        {
            string? fallbackName = currentId is Guid id ? NormalizeName(resolveCustomName?.Invoke(id)) : null;
            return new VirtualDesktopInfo(
                Index: 1,
                TotalCount: 1,
                Id: currentId,
                CustomName: fallbackName);
        }

        int zeroBasedIndex = currentId is Guid activeId ? desktopIds.IndexOf(activeId) : -1;
        if (zeroBasedIndex < 0)
        {
            zeroBasedIndex = 0;
            currentId = desktopIds[0];
        }

        string? customName = currentId is Guid resolvedId
            ? NormalizeName(resolveCustomName?.Invoke(resolvedId))
            : null;

        return new VirtualDesktopInfo(
            Index: zeroBasedIndex + 1,
            TotalCount: desktopIds.Count,
            Id: currentId,
            CustomName: customName);
    }

    private static List<Guid> ParseGuidArray(byte[]? bytes)
    {
        if (bytes is null || bytes.Length < GuidByteLength)
        {
            return [];
        }

        int count = bytes.Length / GuidByteLength;
        var result = new List<Guid>(count);
        ReadOnlySpan<byte> span = bytes;

        for (int i = 0; i < count; i++)
        {
            result.Add(new Guid(span.Slice(i * GuidByteLength, GuidByteLength)));
        }

        return result;
    }

    private static Guid? TryParseSingleGuid(byte[]? bytes)
    {
        if (bytes is null || bytes.Length < GuidByteLength)
        {
            return null;
        }

        return new Guid(bytes.AsSpan(0, GuidByteLength));
    }

    private static string? ReadDesktopCustomName(RegistryKey? primaryKey, Guid desktopId)
    {
        if (primaryKey is null)
        {
            return null;
        }

        try
        {
            using RegistryKey? desktopKey = primaryKey.OpenSubKey($@"{DesktopsSubKeyName}\{desktopId:B}");
            return desktopKey?.GetValue(DesktopNameValueName) as string;
        }
        catch
        {
            return null;
        }
    }

    private static string? NormalizeName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : name.Trim();
}
