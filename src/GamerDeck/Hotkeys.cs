using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace GamerDeck;

/// <summary>Keybinds that work while another window (like a game) is in front.</summary>
public sealed class Hotkeys
{
    private const int WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000;

    private readonly IntPtr _window;
    private readonly Dictionary<int, Action> _actions = new();
    private int _nextId = 1;

    public Hotkeys(IntPtr window)
    {
        _window = window;
        HwndSource.FromHwnd(window)!.AddHook(Hook);
    }

    public bool Add(KeyBind bind, Action action)
    {
        int id = _nextId++;
        if (!RegisterHotKey(_window, id, bind.Modifiers | NoRepeat, bind.VirtualKey)) return false;
        _actions[id] = action;
        return true;
    }

    public void Clear()
    {
        foreach (int id in _actions.Keys) UnregisterHotKey(_window, id);
        _actions.Clear();
    }

    /// <summary>Turns a key press into a bind, or null with the reason it can't be used.</summary>
    public static KeyBind? FromPress(Key key, ModifierKeys modifiers, out string? problem)
    {
        problem = null;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return null; // still waiting for the main key

        bool safeAlone = key is >= Key.F1 and <= Key.F24 or >= Key.NumPad0 and <= Key.Divide
                             or Key.Pause or Key.Scroll or Key.Insert;
        if (modifiers == ModifierKeys.None && !safeAlone)
        {
            problem = "Add Ctrl, Alt or Shift, or use an F key or number pad key. " +
                      "Otherwise that key would stop working everywhere else.";
            return null;
        }

        var text = modifiers == ModifierKeys.None ? key.ToString()
            : $"{modifiers.ToString().Replace("Control", "Ctrl").Replace(", ", "+")}+{key}";
        // ModifierKeys uses the same bit values as Windows (Alt 1, Ctrl 2, Shift 4, Win 8).
        return new KeyBind { Modifiers = (uint)modifiers, VirtualKey = (uint)KeyInterop.VirtualKeyFromKey(key), Text = text };
    }

    private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && _actions.TryGetValue(wParam.ToInt32(), out var action))
        {
            action();
            handled = true;
        }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
