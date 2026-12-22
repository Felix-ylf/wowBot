using System.Windows;
using System.Windows.Input;

namespace cn.felix.wowBot.Client.Services;

public interface IWindowHotkeyService : IDisposable
{
    void Attach(Window window);
    bool SetActive(bool active);
    bool ReplaceKeys(IReadOnlyList<Key> keys);
    bool Register(int id, ModifierKeys modifiers, Key key, Action callback);
}

/// <summary>Owns the native window hook; the shell supplies its handle after Loaded.</summary>
public sealed class WindowHotkeyService : IWindowHotkeyService
{
    private GlobalHotkey? _hotkey;
    private bool _active;

    public bool SetActive(bool active)
    {
        if (_active == active) return true;
        if (_hotkey == null) return false;
        _active = active;
        if (!active)
        {
            _hotkey.UnregisterAll();
            return true;
        }
        var success = true;
        foreach (var entry in _bindings)
            success &= _hotkey.Register(entry.Key, entry.Value.Modifiers, entry.Value.Key, entry.Value.Callback);
        return success;
    }
    private readonly Dictionary<int, (ModifierKeys Modifiers, Key Key, Action Callback)> _bindings = new();

    public bool ReplaceKeys(IReadOnlyList<Key> keys)
    {
        if (!_active || _hotkey == null || _bindings.Count != keys.Count) return false;
        var previous = _bindings.OrderBy(x => x.Key).ToArray();
        _hotkey.UnregisterAll();
        for (var i = 0; i < previous.Length; i++)
        {
            var entry = previous[i];
            if (_hotkey.Register(entry.Key, entry.Value.Modifiers, keys[i], entry.Value.Callback)) continue;
            _hotkey.UnregisterAll();
            foreach (var old in previous)
                _hotkey.Register(old.Key, old.Value.Modifiers, old.Value.Key, old.Value.Callback);
            return false;
        }
        for (var i = 0; i < previous.Length; i++)
            _bindings[previous[i].Key] = (previous[i].Value.Modifiers, keys[i], previous[i].Value.Callback);
        return true;
    }

    public void Attach(Window window) => _hotkey ??= new GlobalHotkey(window);

    public bool Register(int id, ModifierKeys modifiers, Key key, Action callback)
    {
        _bindings[id] = (modifiers, key, callback);
        return !_active || (_hotkey ?? throw new InvalidOperationException("请先关联主窗口。"))
            .Register(id, modifiers, key, callback);
    }

    public void Dispose()
    {
        _hotkey?.Dispose();
        _hotkey = null;
        _active = false;
        _bindings.Clear();
    }
}
