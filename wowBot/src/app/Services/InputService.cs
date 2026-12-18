using System.Runtime.InteropServices;

namespace cn.felix.wowBot.Client.Services;

/// <summary>模拟键盘输入（SendInput）。</summary>
public static class InputService
{
    public static bool TryGetVirtualKey(string? key, out ushort virtualKey)
    {
        var text = (key ?? "").Trim().ToUpperInvariant().Replace(" ", "");
        virtualKey = 0;
        if (text.Length == 1 && text[0] is >= '0' and <= '9' or >= 'A' and <= 'Z')
            virtualKey = text[0];
        else if (text.StartsWith("F") && int.TryParse(text[1..], out var f) && f is >= 1 and <= 24)
            virtualKey = (ushort)(0x70 + f - 1);
        else if (text.StartsWith("NUMPAD") && int.TryParse(text[6..], out var n) && n is >= 0 and <= 9)
            virtualKey = (ushort)(0x60 + n);
        else if (text.StartsWith("小键盘") && int.TryParse(text[3..], out n) && n is >= 0 and <= 9)
            virtualKey = (ushort)(0x60 + n);
        else if (text is "SPACE" or "空格") virtualKey = 0x20;
        return virtualKey != 0;
    }

    /// <summary>按下并释放一个虚拟键。</summary>
    public static void PressKey(ushort virtualKey, int holdMs = 40)
    {
        var scanCode = (ushort)NativeMethods.MapVirtualKey(virtualKey, 0);

        var down = new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.INPUTUNION
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = virtualKey,
                    wScan = scanCode,
                    dwFlags = 0
                }
            }
        };

        var up = down;
        up.u.ki.dwFlags = NativeMethods.KEYEVENTF_KEYUP;

        var buffer = new[] { down, up };
        NativeMethods.SendInput((uint)buffer.Length, buffer, Marshal.SizeOf<NativeMethods.INPUT>());

        if (holdMs > 0)
        {
            Thread.Sleep(holdMs);
        }
    }

    /// <summary>把配置里的按键文本转成虚拟键码，支持 0-9 / A-Z / F1-F12 / Space / NumPad0-9。</summary>
    public static ushort ToVirtualKey(string? key)
    {
        var text = (key ?? "1").Trim();
        if (text.Length == 0)
        {
            return 0x31; // '1'
        }

        if (text.Length == 1)
        {
            var c = char.ToUpperInvariant(text[0]);
            if (c is >= '0' and <= '9' or >= 'A' and <= 'Z')
            {
                return c;
            }

            if (text[0] == ' ')
            {
                return 0x20;
            }
        }

        var normalized = text.ToUpperInvariant().Replace(" ", string.Empty);

        if (normalized.StartsWith("F", StringComparison.Ordinal)
            && int.TryParse(normalized[1..], out var f) && f is >= 1 and <= 24)
        {
            return (ushort)(0x70 + f - 1);
        }

        if (normalized.StartsWith("NUMPAD", StringComparison.Ordinal)
            && int.TryParse(normalized[6..], out var num) && num is >= 0 and <= 9)
        {
            return (ushort)(0x60 + num);
        }

        if (normalized.StartsWith("小键盘", StringComparison.Ordinal)
            && int.TryParse(normalized[3..], out var cn) && cn is >= 0 and <= 9)
        {
            return (ushort)(0x60 + cn);
        }

        if (normalized is "SPACE" or "空格")
        {
            return 0x20;
        }

        return 0x31;
    }
}
