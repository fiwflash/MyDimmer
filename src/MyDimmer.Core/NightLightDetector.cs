using Microsoft.Win32;

namespace MyDimmer.Core;

public static class NightLightDetector
{
    private const string StateKeyPath =
        @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

    public static bool? IsOn() => Decode(ReadStateBytes());

    public static byte[]? ReadStateBytes()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StateKeyPath);
            return key?.GetValue("Data") as byte[];
        }
        catch
        {
            return null;
        }
    }

    public static bool? Decode(byte[]? data)
    {
        if (data == null || data.Length <= 18) return null;
        byte marker = data[18];
        if (marker == 0x15 && data.Length >= 43) return true;
        if (marker == 0x13) return false;
        if (marker == 0x12 && data.Length <= 40) return true;
        return null;
    }

    public static string Describe(bool? state) => state switch
    {
        true => "On",
        false => "Off",
        _ => "Unknown"
    };
}
