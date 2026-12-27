using System.Windows.Forms;

namespace MyDimmer.Core;

public sealed class HotkeyManager : IDisposable
{
    public const int ModAlt = 1;
    public const int ModControl = 2;
    public const int ModShift = 4;
    public const int ModWin = 8;
    public const int ModMask = 15;

    private sealed class HotkeyWindow : NativeWindow
    {
        public Action<int>? HotkeyPressed;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)NativeMethods.WM_HOTKEY)
            {
                HotkeyPressed?.Invoke(m.WParam.ToInt32());
                return;
            }
            base.WndProc(ref m);
        }
    }

    private readonly HotkeyWindow _window = new();
    private readonly Dictionary<int, HotkeyBinding> _registered = new();
    private readonly List<string> _errors = new();
    private bool _handleCreated;

    public event Action<HotkeyBinding>? Pressed;
    public IReadOnlyList<string> RegistrationErrors => _errors.ToList();

    private void EnsureHandle()
    {
        if (_handleCreated) return;
        _window.CreateHandle(new CreateParams { Caption = "MyDimmerHotkeys" });
        _window.HotkeyPressed = id =>
        {
            if (_registered.TryGetValue(id, out var binding))
            {
                Pressed?.Invoke(binding);
            }
        };
        _handleCreated = true;
    }

    public void RegisterAll(IEnumerable<HotkeyBinding> bindings, bool enabled)
    {
        UnregisterAll();
        if (!enabled) return;
        EnsureHandle();
        int id = 1000;
        foreach (var binding in bindings)
        {
            if (!binding.Enabled) continue;
            bool repeatable = binding.Action is HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown or HotkeyAction.ContrastUp or HotkeyAction.ContrastDown;
            uint modifiers = (uint)(binding.Modifiers & ModMask);
            if (!repeatable) modifiers |= NativeMethods.MOD_NOREPEAT;
            if (NativeMethods.RegisterHotKey(_window.Handle, id, modifiers, (uint)binding.Key))
            {
                _registered[id] = binding;
            }
            else
            {
                _errors.Add($"{FormatGesture(binding.Modifiers, binding.Key)} could not be registered (already in use by Windows or another app)");
            }
            id++;
        }
    }

    public void UnregisterAll()
    {
        if (_handleCreated)
        {
            foreach (int id in _registered.Keys)
            {
                try
                {
                    NativeMethods.UnregisterHotKey(_window.Handle, id);
                }
                catch
                {
                }
            }
        }
        _registered.Clear();
        _errors.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        if (_handleCreated)
        {
            _window.DestroyHandle();
            _handleCreated = false;
        }
    }

    public static bool IsRepeatable(HotkeyAction action) => action is HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown or HotkeyAction.ContrastUp or HotkeyAction.ContrastDown;

    public static bool IsValueAction(HotkeyAction action) => action is HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown or HotkeyAction.SetBrightness
        or HotkeyAction.ContrastUp or HotkeyAction.ContrastDown or HotkeyAction.SetContrast or HotkeyAction.Warmer or HotkeyAction.Cooler or HotkeyAction.SetTemperature;

    public static bool NeedsTarget(HotkeyAction action) => action is not (HotkeyAction.ApplyPreset or HotkeyAction.ShowHideWindow or HotkeyAction.CycleDisplays);

    public static string ActionLabel(HotkeyAction action) => action switch
    {
        HotkeyAction.BrightnessUp => "Brightness up",
        HotkeyAction.BrightnessDown => "Brightness down",
        HotkeyAction.SetBrightness => "Set brightness",
        HotkeyAction.ContrastUp => "Contrast up",
        HotkeyAction.ContrastDown => "Contrast down",
        HotkeyAction.SetContrast => "Set contrast",
        HotkeyAction.ResetLevels => "Reset levels",
        HotkeyAction.Warmer => "Warmer",
        HotkeyAction.Cooler => "Cooler",
        HotkeyAction.SetTemperature => "Set temperature",
        HotkeyAction.ApplyPreset => "Apply preset",
        HotkeyAction.ShowHideWindow => "Show/hide MyDimmer",
        HotkeyAction.CycleDisplays => "Cycle displays",
        HotkeyAction.ResumeAutomation => "Resume automation",
        _ => action.ToString()
    };

    public static string ValueHint(HotkeyAction action) => action switch
    {
        HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown => "Step 1-100 (%)",
        HotkeyAction.SetBrightness => "Target 0-100 (%)",
        HotkeyAction.ContrastUp or HotkeyAction.ContrastDown => "Step 1-100 (%)",
        HotkeyAction.SetContrast => "Target 0-100 (%)",
        HotkeyAction.Warmer or HotkeyAction.Cooler => "Step 1-100",
        HotkeyAction.SetTemperature => "Target -100..100",
        _ => "No value"
    };

    public static int DefaultValue(HotkeyAction action) => action switch
    {
        HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown => 10,
        HotkeyAction.SetBrightness => 60,
        HotkeyAction.ContrastUp or HotkeyAction.ContrastDown => 5,
        HotkeyAction.SetContrast => 50,
        HotkeyAction.Warmer or HotkeyAction.Cooler => 10,
        HotkeyAction.SetTemperature => 0,
        _ => 0
    };

    public static string KeyName(int key)
    {
        if (key <= 0) return "None";
        Keys k = (Keys)key;
        if (k >= Keys.D0 && k <= Keys.D9) return ((int)(k - Keys.D0)).ToString();
        string name = k.ToString();
        return name switch
        {
            "PageUp" or "Prior" => "Page Up",
            "PageDown" or "Next" => "Page Down",
            "NumPad0" => "Num 0",
            "NumPad1" => "Num 1",
            "NumPad2" => "Num 2",
            "NumPad3" => "Num 3",
            "NumPad4" => "Num 4",
            "NumPad5" => "Num 5",
            "NumPad6" => "Num 6",
            "NumPad7" => "Num 7",
            "NumPad8" => "Num 8",
            "NumPad9" => "Num 9",
            "Add" => "Num +",
            "Subtract" => "Num -",
            "Multiply" => "Num *",
            "Divide" => "Num /",
            "Decimal" => "Num .",
            "OemQuestion" => "/",
            "Oemplus" => "=",
            "OemMinus" => "-",
            "Oemcomma" => ",",
            "OemPeriod" => ".",
            "Oemtilde" => "`",
            "OemOpenBrackets" => "[",
            "OemCloseBrackets" => "]",
            "OemPipe" => "\\",
            "OemSemicolon" => ";",
            "OemQuotes" => "'",
            "Return" => "Enter",
            "Escape" => "Esc",
            "Capital" => "Caps Lock",
            "Scroll" => "Scroll Lock",
            "Snapshot" => "Print Screen",
            _ => name
        };
    }

    public static string FormatGesture(int modifiers, int key)
    {
        var parts = new List<string>();
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(KeyName(key));
        return string.Join(" + ", parts);
    }

    public static bool IsModifierKey(int key)
    {
        Keys k = (Keys)key;
        return k is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
            or Keys.Menu or Keys.LMenu or Keys.RMenu or Keys.LWin or Keys.RWin or Keys.None;
    }

    public static HotkeyValidationResult Validate(HotkeyBinding binding, AppSettings settings, string? ignoreHotkeyId = null)
    {
        int mods = binding.Modifiers & ModMask;
        if (mods == 0) return HotkeyValidationResult.Fail("Use Ctrl, Alt, Shift, or Win with a key.");
        if (binding.Key <= 0 || IsModifierKey(binding.Key)) return HotkeyValidationResult.Fail("Press a non-modifier key.");
        Keys key = (Keys)binding.Key;
        if (key == Keys.Enter) return HotkeyValidationResult.Fail("Enter cannot be used as a global shortcut.");
        if (mods == ModControl && key is Keys.C or Keys.V or Keys.X or Keys.S or Keys.A or Keys.Z or Keys.P)
        {
            return HotkeyValidationResult.Fail("Common app shortcuts like Ctrl+C, Ctrl+V, and Ctrl+S are blocked.");
        }
        if (mods == ModAlt && key == Keys.F4) return HotkeyValidationResult.Fail("Alt+F4 is reserved by Windows.");

        if (binding.Action == HotkeyAction.ApplyPreset)
        {
            if (string.IsNullOrWhiteSpace(binding.PresetId) || !settings.Presets.Any(p => p.Id == binding.PresetId))
            {
                return HotkeyValidationResult.Fail("Choose a saved preset.");
            }
        }
        else if (binding.Action == HotkeyAction.SetBrightness || binding.Action == HotkeyAction.SetContrast)
        {
            if (binding.Value < 0 || binding.Value > 100) return HotkeyValidationResult.Fail("Value must be between 0 and 100.");
        }
        else if (binding.Action == HotkeyAction.SetTemperature)
        {
            if (binding.Value < -100 || binding.Value > 100) return HotkeyValidationResult.Fail("Temperature value must be between -100 (warm) and 100 (cool).");
        }
        else if (binding.Action is HotkeyAction.BrightnessUp or HotkeyAction.BrightnessDown or HotkeyAction.ContrastUp or HotkeyAction.ContrastDown
                 or HotkeyAction.Warmer or HotkeyAction.Cooler)
        {
            if (binding.Value < 1 || binding.Value > 100) return HotkeyValidationResult.Fail("Step must be between 1 and 100.");
        }

        if (binding.Enabled)
        {
            var duplicate = settings.Hotkeys.FirstOrDefault(h =>
                h.Enabled &&
                !ReferenceEquals(h, binding) &&
                !string.Equals(h.Id, binding.Id, StringComparison.OrdinalIgnoreCase) &&
                (h.Modifiers & ModMask) == mods &&
                h.Key == binding.Key);
            if (duplicate != null)
            {
                return HotkeyValidationResult.Fail($"Shortcut already used by {ActionLabel(duplicate.Action)}.");
            }
        }
        return HotkeyValidationResult.Ok();
    }

    public static string DescribeBinding(HotkeyBinding binding, AppSettings settings)
    {
        string gesture = binding.Key > 0 ? FormatGesture(binding.Modifiers, binding.Key) : "Not recorded";
        string action = ActionLabel(binding.Action);
        if (binding.Action == HotkeyAction.ApplyPreset)
        {
            string presetName = settings.Presets.FirstOrDefault(p => p.Id == binding.PresetId)?.Name ?? "(missing preset)";
            return $"{gesture} · {action}: {presetName}";
        }
        string target = NeedsTarget(binding.Action) ? settings.LinkedGroups.FirstOrDefault(g => g.Id == binding.TargetId)?.Name is string gn ? $"Group: {gn}" : settings.Displays.FirstOrDefault(d => d.Id == binding.TargetId)?.Label ?? (binding.TargetId == Scopes.All ? "All displays" : binding.TargetId) : "";
        if (IsValueAction(binding.Action))
        {
            string valueText = binding.Action == HotkeyAction.SetTemperature ? TemperatureMath.Label(binding.Value) : binding.Value.ToString();
            return $"{gesture} · {action} {valueText} · {target}";
        }
        return NeedsTarget(binding.Action) ? $"{gesture} · {action} · {target}" : $"{gesture} · {action}";
    }
}
