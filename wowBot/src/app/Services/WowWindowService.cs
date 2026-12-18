using System.Diagnostics;
using System.Text;

namespace cn.felix.wowBot.Client.Services;

public sealed record WowWindow(IntPtr Handle, string Title, int ClientX, int ClientY, int ClientWidth, int ClientHeight)
{
    public int CenterX => ClientX + ClientWidth / 2;

    public int CenterY => ClientY + ClientHeight / 2;
}

/// <summary>定位《魔兽世界》游戏窗口（正式服 / 怀旧服 / 经典旧世）。</summary>
public static class WowWindowService
{
    private static readonly string[] ProcessNames =
    [
        "Wow",
        "WowClassic",
        "WowClassicT",
        "WowT",
        "WowB"
    ];

    public static bool TryFind(out WowWindow window)
    {
        foreach (var name in ProcessNames)
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(name);
            }
            catch
            {
                continue;
            }

            foreach (var process in processes)
            {
                using (process)
                {
                    var handle = process.MainWindowHandle;
                    if (handle == IntPtr.Zero || !NativeMethods.IsWindow(handle) || !NativeMethods.IsWindowVisible(handle))
                    {
                        continue;
                    }

                    if (TryDescribe(handle, out window))
                    {
                        return true;
                    }
                }
            }
        }

        window = default!;
        return false;
    }

    public static bool TryDescribe(IntPtr handle, out WowWindow window)
    {
        window = default!;

        if (!NativeMethods.GetClientRect(handle, out var client) || client.Right <= 0 || client.Bottom <= 0)
        {
            return false;
        }

        var origin = new NativeMethods.POINT { X = 0, Y = 0 };
        if (!NativeMethods.ClientToScreen(handle, ref origin))
        {
            return false;
        }

        var title = new StringBuilder(256);
        NativeMethods.GetWindowText(handle, title, title.Capacity);

        window = new WowWindow(
            handle,
            title.ToString(),
            origin.X,
            origin.Y,
            client.Right - client.Left,
            client.Bottom - client.Top);

        return true;
    }

    public static bool IsForeground(IntPtr handle) => NativeMethods.GetForegroundWindow() == handle;

    /// <summary>把游戏窗口切到前台（钓鱼点击必须落在游戏窗口上）。</summary>
    public static bool Focus(IntPtr handle)
    {
        if (IsForeground(handle))
        {
            return true;
        }

        NativeMethods.SetForegroundWindow(handle);
        Thread.Sleep(120);
        return IsForeground(handle);
    }
}