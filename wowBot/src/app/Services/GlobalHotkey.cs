using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace cn.felix.wowBot.Client.Services;

/// <summary>全局热键（默认 F8 启动 / F9 停止）。</summary>
public sealed class GlobalHotkey : IDisposable
{
    private const int WmHotkey = 0x0312;

    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = new();
    private readonly List<int> _ids = new();

    public GlobalHotkey(Window window)
    {
        var helper = new WindowInteropHelper(window);
        _source = HwndSource.FromHwnd(helper.Handle)
                  ?? throw new InvalidOperationException("窗口句柄尚未创建，无法注册热键。");
        _source.AddHook(WndProc);
    }

    public bool Register(int id, ModifierKeys modifiers, Key key, Action callback)
    {
        uint flags = 0;
        if (modifiers.HasFlag(ModifierKeys.Alt)) flags |= 0x0001;
        if (modifiers.HasFlag(ModifierKeys.Control)) flags |= 0x0002;
        if (modifiers.HasFlag(ModifierKeys.Shift)) flags |= 0x0004;
        if (modifiers.HasFlag(ModifierKeys.Windows)) flags |= 0x0008;

        var vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (!NativeMethods.RegisterHotKey(_source.Handle, id, flags, vk))
        {
            return false;
        }

        _handlers[id] = callback;
        _ids.Add(id);
        return true;
    }

    public void UnregisterAll()
    {
        foreach (var id in _ids) NativeMethods.UnregisterHotKey(_source.Handle, id);
        _ids.Clear();
        _handlers.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _handlers.TryGetValue(wParam.ToInt32(), out var callback))
        {
            handled = true;
            callback();
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _ids)
        {
            NativeMethods.UnregisterHotKey(_source.Handle, id);
        }

        _ids.Clear();
        _handlers.Clear();
        _source.RemoveHook(WndProc);
    }
}