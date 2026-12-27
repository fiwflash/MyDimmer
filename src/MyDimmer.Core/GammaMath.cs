namespace MyDimmer.Core;

public static class TemperatureMath
{
    public const int WarmestKelvin = 2500;
    public const int NeutralKelvin = 6500;
    public const int CoolestKelvin = 8300;

    public static int ClampNative(int native) => Math.Clamp(native, -100, 100);

    public static int NativeToKelvin(int native)
    {
        native = ClampNative(native);
        if (native <= 0)
        {
            return (int)Math.Round(WarmestKelvin + (native + 100) / 100.0 * (NeutralKelvin - WarmestKelvin));
        }
        return (int)Math.Round(NeutralKelvin + native / 100.0 * (CoolestKelvin - NeutralKelvin));
    }

    public static int KelvinToNative(double kelvin)
    {
        if (kelvin <= NeutralKelvin)
        {
            double value = (kelvin - WarmestKelvin) / (NeutralKelvin - WarmestKelvin) * 100.0 - 100.0;
            return ClampNative((int)Math.Round(value));
        }
        double cool = (kelvin - NeutralKelvin) / (CoolestKelvin - NeutralKelvin) * 100.0;
        return ClampNative((int)Math.Round(cool));
    }

    public static string Label(int native)
    {
        native = ClampNative(native);
        int kelvin = NativeToKelvin(native);
        if (native == 0) return $"Neutral · {kelvin:N0} K";
        return native < 0 ? $"Warm · {kelvin:N0} K" : $"Cool · {kelvin:N0} K";
    }

    public static (double R, double G, double B) ChannelMultipliers(int native)
    {
        native = ClampNative(native);
        if (native == 0) return (1.0, 1.0, 1.0);
        int kelvin = NativeToKelvin(native);
        var current = WhitePoint(kelvin);
        var neutral = WhitePoint(NeutralKelvin);
        double r = current.R / neutral.R;
        double g = current.G / neutral.G;
        double b = current.B / neutral.B;
        double max = Math.Max(r, Math.Max(g, b));
        if (max > 1.0)
        {
            r /= max;
            g /= max;
            b /= max;
        }
        return (Math.Clamp(r, 0, 1), Math.Clamp(g, 0, 1), Math.Clamp(b, 0, 1));
    }

    private static (double R, double G, double B) WhitePoint(int kelvin)
    {
        double t = Math.Clamp(kelvin, 1000, 12000) / 100.0;
        double r;
        double g;
        double b;
        if (t <= 66)
        {
            r = 255;
            g = 99.4708025861 * Math.Log(t) - 161.1195681661;
            b = t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        }
        else
        {
            r = 329.698727446 * Math.Pow(t - 60, -0.1332047592);
            g = 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
            b = 255;
        }
        return (Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
    }
}

public static class GammaMath
{
    public const double MinimumSoftwareScale = 0.20;
    public const double EnhancedMinimumSoftwareScale = 0.08;
    public const int CombinedCrossover = 30;

    public static double SoftwareFloor(bool enhanced = false) => enhanced ? EnhancedMinimumSoftwareScale : MinimumSoftwareScale;

    public static double SoftwareScaleForBrightness(int logicalBrightness, bool combined, bool enhanced = false)
    {
        double floor = SoftwareFloor(enhanced);
        int b = Math.Clamp(logicalBrightness, 0, 100);
        if (combined)
        {
            return b >= CombinedCrossover
                ? 1.0
                : floor + (b / (double)CombinedCrossover) * (1.0 - floor);
        }
        return floor + (b / 100.0) * (1.0 - floor);
    }

    public static int CombinedHardwareLogical(int logicalBrightness) => Math.Clamp(logicalBrightness, CombinedCrossover, 100);

    public static double ContrastFactor(int contrast)
    {
        int c = Math.Clamp(contrast, 0, 100);
        return 0.5 + c / 100.0;
    }

    public static ushort[] BuildRamp(int brightness, int contrast, int temperatureNative, bool combined, bool softwareBrightnessEnabled = true, bool enhanced = false, ushort[]? nightLightBase = null)
    {
        double scale = softwareBrightnessEnabled ? SoftwareScaleForBrightness(brightness, combined, enhanced) : 1.0;
        double cf = ContrastFactor(contrast);
        var mul = TemperatureMath.ChannelMultipliers(temperatureNative);
        var ramp = CreateRamp(scale, cf, mul.R, mul.G, mul.B);
        return nightLightBase == null ? ramp : ComposeOnBase(nightLightBase, ramp);
    }

    public const int GdiIdentityTolerance = 32767;

    public static ushort[] ComposeOnBase(ushort[] baseRamp, ushort[] adjustmentRamp)
    {
        if (baseRamp.Length != 768 || adjustmentRamp.Length != 768) throw new ArgumentException("Gamma ramps must contain 768 entries.");
        var result = new ushort[768];
        double topRatio = adjustmentRamp[255] / 65535.0;
        for (int ch = 0; ch < 3; ch++)
        {
            int offset = ch * 256;
            result[offset] = (ushort)Math.Clamp(Math.Round(baseRamp[offset] * topRatio), 0, 65535);
            for (int i = 1; i < 256; i++)
            {
                double identity = i * 257.0;
                double ratio = adjustmentRamp[offset + i] / identity;
                result[offset + i] = (ushort)Math.Clamp(Math.Round(baseRamp[offset + i] * ratio), 0, 65535);
            }
        }
        return ClampToGdiSafe(result);
    }

    public static ushort[] CreateRamp(double scale, double contrastFactor, double mulR, double mulG, double mulB)
    {
        var ramp = new ushort[3 * 256];
        double[] muls = { mulR, mulG, mulB };
        for (int ch = 0; ch < 3; ch++)
        {
            int offset = ch * 256;
            for (int i = 0; i < 256; i++)
            {
                double x = i / 255.0;
                double v = ((x * scale - 0.5) * contrastFactor + 0.5) * muls[ch];
                v = Math.Clamp(v, 0.0, 1.0);
                ramp[offset + i] = (ushort)Math.Round(v * 65535.0);
            }
        }
        return ClampToGdiSafe(ramp);
    }

    public static ushort[] ClampToGdiSafe(ushort[] ramp)
    {
        var result = new ushort[ramp.Length];
        for (int ch = 0; ch < 3; ch++)
        {
            int offset = ch * 256;
            for (int i = 0; i < 256; i++)
            {
                int identity = i * 257;
                int lower = Math.Max(0, identity - GdiIdentityTolerance);
                int upper = Math.Min(65535, identity + GdiIdentityTolerance);
                result[offset + i] = (ushort)Math.Clamp((int)ramp[offset + i], lower, upper);
            }
        }
        return result;
    }

    public static bool IsGdiSafe(ushort[] ramp)
    {
        if (ramp.Length != 768) return false;
        for (int ch = 0; ch < 3; ch++)
        {
            int offset = ch * 256;
            for (int i = 0; i < 256; i++)
            {
                int identity = i * 257;
                int value = ramp[offset + i];
                if (value < 0 || value > 65535) return false;
                if (Math.Abs(value - identity) > 32768) return false;
                if (i > 0 && value < ramp[offset + i - 1]) return false;
            }
        }
        return true;
    }

    public static ushort[] IdentityRamp()
    {
        var ramp = new ushort[3 * 256];
        for (int ch = 0; ch < 3; ch++)
        {
            int offset = ch * 256;
            for (int i = 0; i < 256; i++)
            {
                ramp[offset + i] = (ushort)Math.Round(i / 255.0 * 65535.0);
            }
        }
        return ramp;
    }

    public static bool IsIdentity(ushort[] ramp)
    {
        var identity = IdentityRamp();
        for (int i = 0; i < ramp.Length; i++)
        {
            if (ramp[i] != identity[i]) return false;
        }
        return true;
    }

    public static bool RampEquals(ushort[] a, ushort[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    public static bool RampApproximatelyEquals(ushort[] a, ushort[] b, int tolerance = 8)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (Math.Abs(a[i] - b[i]) > tolerance) return false;
        }
        return true;
    }

    public static bool IsSoftwareNeutral(int brightness, int contrast, int temperature, bool combined, bool softwareBrightnessEnabled = true, bool enhanced = false)
    {
        if (softwareBrightnessEnabled)
        {
            double scale = SoftwareScaleForBrightness(brightness, combined, enhanced);
            if (Math.Abs(scale - 1.0) > 0.0001) return false;
        }
        return contrast == 50 && temperature == 0;
    }
}
