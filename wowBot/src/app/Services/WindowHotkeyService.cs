using System.Windows;
using System.Windows.Input;

namespace cn.felix.wowBot.Client.Services;

public interface IWindowHotkeyService : IDisposable
{
    void Attach(Window window);
    bool Register(int id, ModifierKeys modifiers, Key key, Action callback);
}

/// <summary>Owns the native window hook; the shell supplies its handle after Loaded.</summary>
public sealed class WindowHotkeyService : IWindowHotkeyService
{
    private GlobalHotkey? _hotkey;

    public void Attach(Window window) => _hotkey ??= new GlobalHotkey(window);

    public bool Register(int id, ModifierKeys modifiers, Key key, Action callback) =>
        (_hotkey ?? throw new InvalidOperationException("请先关联主窗口。"))
        .Register(id, modifiers, key, callback);

    public void Dispose()
    {
        _hotkey?.Dispose();
        _hotkey = null;
    }
}
