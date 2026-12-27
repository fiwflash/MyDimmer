using System.Runtime.InteropServices;

namespace MyDimmer.Core;

public sealed class HdrStateInfo
{
    public bool Supported { get; init; }
    public bool Enabled { get; init; }
    public string? Error { get; init; }
    public bool Known => Error == null;
}

public sealed class HdrSetResult
{
    public bool Ok { get; init; }
    public bool Supported { get; init; }
    public bool Enabled { get; init; }
    public bool Changed { get; init; }
    public string? Error { get; init; }
}

public static class HdrManager
{
    private const uint QdcOnlyActivePaths = 2;
    private const int ErrorSuccess = 0;
    private const int ErrorAccessDenied = 5;
    private const int ErrorGenFailure = 31;
    private const int ErrorNotSupported = 50;
    private const int ErrorInvalidParameter = 87;
    private const int InfoGetSourceName = 1;
    private const int InfoGetTargetName = 2;
    private const int InfoGetAdvancedColorInfo = 9;
    private const int InfoSetAdvancedColorState = 10;
    private const int InfoGetAdvancedColorInfo2 = 15;
    private const int InfoSetHdrState = 16;

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigRational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public DisplayConfigRational RefreshRate;
        public uint ScanLineOrdering;
        public int TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PathInfo
    {
        public PathSourceInfo SourceInfo;
        public PathTargetInfo TargetInfo;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfoHeader
    {
        public int Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SourceDeviceName
    {
        public DeviceInfoHeader Header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string ViewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TargetDeviceName
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string MonitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GetAdvancedColorInfo
    {
        public DeviceInfoHeader Header;
        public uint Value;
        public int ColorEncoding;
        public uint BitsPerColorChannel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GetAdvancedColorInfo2
    {
        public DeviceInfoHeader Header;
        public uint Value;
        public int ColorEncoding;
        public uint BitsPerColorChannel;
        public int ActiveColorMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SetAdvancedColorState
    {
        public DeviceInfoHeader Header;
        public uint Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SetHdrState
    {
        public DeviceInfoHeader Header;
        public uint Value;
    }

    private sealed class ActivePath
    {
        public string GdiDeviceName = "";
        public string MonitorDevicePath = "";
        public Luid AdapterId;
        public uint TargetId;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPath, out uint numMode);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint numPath, [Out] PathInfo[] paths, ref uint numMode, [Out] byte[] modes, IntPtr topologyId);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DeviceInfoHeader requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref SourceDeviceName requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref TargetDeviceName requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref GetAdvancedColorInfo requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref GetAdvancedColorInfo2 requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigSetDeviceInfo(ref SetAdvancedColorState setPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigSetDeviceInfo(ref SetHdrState setPacket);

    public static HdrStateInfo Query(string deviceName, string? identity = null)
    {
        if (!TryResolveTarget(deviceName, identity, out var target, out string? error))
        {
            return new HdrStateInfo { Error = error ?? "Display not found." };
        }
        var info = QueryTarget(target);
        return new HdrStateInfo { Supported = info.Supported, Enabled = info.Enabled, Error = info.Error };
    }

    public static HdrSetResult Set(string deviceName, bool enable, string? identity = null)
    {
        if (!TryResolveTarget(deviceName, identity, out var target, out string? error))
        {
            return new HdrSetResult { Ok = false, Error = error ?? "Display not found." };
        }
        var before = QueryTarget(target);
        if (!before.Known)
        {
            return new HdrSetResult { Ok = false, Error = before.Error };
        }
        if (!before.Supported)
        {
            return new HdrSetResult { Ok = false, Supported = false, Enabled = before.Enabled, Error = "HDR is not supported on this display." };
        }
        if (before.Enabled == enable)
        {
            return new HdrSetResult { Ok = true, Supported = true, Enabled = before.Enabled, Changed = false };
        }

        int rc;
        if (before.UsedNewApi)
        {
            var packet = new SetHdrState
            {
                Header = new DeviceInfoHeader
                {
                    Type = InfoSetHdrState,
                    Size = (uint)Marshal.SizeOf<SetHdrState>(),
                    AdapterId = target.AdapterId,
                    Id = target.TargetId
                },
                Value = enable ? 1u : 0u
            };
            rc = DisplayConfigSetDeviceInfo(ref packet);
        }
        else
        {
            var packet = new SetAdvancedColorState
            {
                Header = new DeviceInfoHeader
                {
                    Type = InfoSetAdvancedColorState,
                    Size = (uint)Marshal.SizeOf<SetAdvancedColorState>(),
                    AdapterId = target.AdapterId,
                    Id = target.TargetId
                },
                Value = enable ? 1u : 0u
            };
            rc = DisplayConfigSetDeviceInfo(ref packet);
        }
        if (rc != ErrorSuccess)
        {
            return new HdrSetResult { Ok = false, Supported = true, Enabled = before.Enabled, Error = ErrorText(rc) };
        }

        var after = before;
        for (int attempt = 0; attempt < 24; attempt++)
        {
            after = QueryTarget(target);
            if (after.Known && after.Enabled == enable)
            {
                return new HdrSetResult { Ok = true, Supported = true, Enabled = after.Enabled, Changed = true };
            }
            Thread.Sleep(50);
        }
        return new HdrSetResult
        {
            Ok = false,
            Supported = after.Supported,
            Enabled = after.Enabled,
            Changed = after.Enabled != before.Enabled,
            Error = "Windows did not apply the HDR change in time."
        };
    }

    private sealed class ColorQuery
    {
        public bool Known => Error == null;
        public bool Supported { get; init; }
        public bool Enabled { get; init; }
        public bool UsedNewApi { get; init; }
        public string? Error { get; init; }
    }

    private static ColorQuery QueryTarget(ActivePath target)
    {
        bool tryNewApi = Environment.OSVersion.Version.Build >= 22000;
        if (tryNewApi)
        {
            var info2 = new GetAdvancedColorInfo2
            {
                Header = new DeviceInfoHeader
                {
                    Type = InfoGetAdvancedColorInfo2,
                    Size = (uint)Marshal.SizeOf<GetAdvancedColorInfo2>(),
                    AdapterId = target.AdapterId,
                    Id = target.TargetId
                }
            };
            int rc2 = DisplayConfigGetDeviceInfo(ref info2);
            if (rc2 == ErrorSuccess)
            {
                bool supported = (info2.Value & 0x10) != 0;
                bool enabled = supported && (((info2.Value & 0x20) != 0) || info2.ActiveColorMode == 2);
                return new ColorQuery { Supported = supported, Enabled = enabled, UsedNewApi = true };
            }
            if (rc2 != ErrorInvalidParameter && rc2 != ErrorNotSupported)
            {
                return new ColorQuery { Error = ErrorText(rc2) };
            }
        }

        var info = new GetAdvancedColorInfo
        {
            Header = new DeviceInfoHeader
            {
                Type = InfoGetAdvancedColorInfo,
                Size = (uint)Marshal.SizeOf<GetAdvancedColorInfo>(),
                AdapterId = target.AdapterId,
                Id = target.TargetId
            }
        };
        int rc = DisplayConfigGetDeviceInfo(ref info);
        if (rc != ErrorSuccess)
        {
            return new ColorQuery { Error = "HDR state is not available on this display (" + ErrorText(rc) + ")." };
        }
        bool legacySupported = (info.Value & 0x1) != 0 && (info.Value & 0x8) == 0;
        bool legacyEnabled = legacySupported && (info.Value & 0x2) != 0;
        return new ColorQuery { Supported = legacySupported, Enabled = legacyEnabled, UsedNewApi = false };
    }

    private static bool TryResolveTarget(string deviceName, string? identity, out ActivePath target, out string? error)
    {
        target = new ActivePath();
        error = null;
        int rc = GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out uint pathCount, out uint modeCount);
        if (rc != ErrorSuccess)
        {
            error = "Windows display configuration is unavailable (" + ErrorText(rc) + ").";
            return false;
        }
        var paths = new PathInfo[pathCount];
        var modes = new byte[modeCount * 64];
        rc = QueryDisplayConfig(QdcOnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
        if (rc != ErrorSuccess)
        {
            error = "Could not query active displays (" + ErrorText(rc) + ").";
            return false;
        }

        var active = new List<ActivePath>();
        for (int i = 0; i < pathCount; i++)
        {
            var path = paths[i];
            var source = new SourceDeviceName
            {
                Header = new DeviceInfoHeader
                {
                    Type = InfoGetSourceName,
                    Size = (uint)Marshal.SizeOf<SourceDeviceName>(),
                    AdapterId = path.SourceInfo.AdapterId,
                    Id = path.SourceInfo.Id
                }
            };
            int srcRc = DisplayConfigGetDeviceInfo(ref source);
            var targetName = new TargetDeviceName
            {
                Header = new DeviceInfoHeader
                {
                    Type = InfoGetTargetName,
                    Size = (uint)Marshal.SizeOf<TargetDeviceName>(),
                    AdapterId = path.TargetInfo.AdapterId,
                    Id = path.TargetInfo.Id
                }
            };
            int tgtRc = DisplayConfigGetDeviceInfo(ref targetName);
            var entry = new ActivePath
            {
                GdiDeviceName = srcRc == ErrorSuccess ? source.ViewGdiDeviceName ?? "" : "",
                MonitorDevicePath = tgtRc == ErrorSuccess ? targetName.MonitorDevicePath ?? "" : "",
                AdapterId = path.TargetInfo.AdapterId,
                TargetId = path.TargetInfo.Id
            };
            active.Add(entry);
        }

        var match = active.FirstOrDefault(p => !string.IsNullOrWhiteSpace(deviceName) && string.Equals(p.GdiDeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
        if (match == null && !string.IsNullOrWhiteSpace(identity))
        {
            match = active.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p.MonitorDevicePath) && string.Equals(p.MonitorDevicePath, identity, StringComparison.OrdinalIgnoreCase));
        }
        if (match == null && active.Count == 1)
        {
            match = active[0];
        }
        if (match == null)
        {
            error = "Display not found in the active Windows display configuration.";
            return false;
        }
        target = match;
        return true;
    }

    private static string ErrorText(int code) => code switch
    {
        ErrorInvalidParameter => "HDR control is not supported on this Windows build or display (error 87).",
        ErrorNotSupported => "HDR control is not supported by the display driver (error 50).",
        ErrorAccessDenied => "Access was denied while changing HDR state (error 5).",
        ErrorGenFailure => "Windows failed to change the HDR state (error 31).",
        _ => $"Display configuration error {code}."
    };
}
