// SPDX-License-Identifier: GPL-3.0-only
using Android.Views;

namespace LogicCircuit.AndroidPilot;

public sealed partial class MainActivity
{
    private readonly Dictionary<(int Device, Keycode Key), long> desktopPressedKeys = new();
    private Dictionary<string,string>? desktopShortcutHeadings;

    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e != null && HasWindowFocus && CurrentFocus?.OnCheckIsTextEditor() != true && TryDesktopShortcut(e))
            return true;
        return base.DispatchKeyEvent(e);
    }

    // A focused PopupWindow has its own key dispatch. Its listener calls this same method.
    private bool TryDesktopShortcut(KeyEvent e)
    {
        var key = (e.DeviceId, e.KeyCode);
        if (e.Action == KeyEventActions.Up)
        {
            if (!desktopPressedKeys.TryGetValue(key, out long down) || down != e.DownTime) return false;
            desktopPressedKeys.Remove(key);
            return true;
        }
        if (e.Action != KeyEventActions.Down || e.IsCanceled) return false;
        if (e.RepeatCount != 0)
            return desktopPressedKeys.TryGetValue(key, out long down) && down == e.DownTime;
        if (busy || canvas == null || document == null) return false;

        if (e.HasModifiers(MetaKeyStates.AltOn))
        {
            string? heading = e.KeyCode switch
            {
                Keycode.F => "File", Keycode.E => "Edit", Keycode.C => "Circuit",
                Keycode.T => "Tools", Keycode.H => "Help", _ => null
            };
            if (heading != null)
            {
                desktopPressedKeys[key] = e.DownTime;
                ShowDesktopMenuByHeading(heading);
                return true;
            }
        }

        string? shortcut = null;
        if (e.KeyCode is >= Keycode.A and <= Keycode.Z && e.HasModifiers(MetaKeyStates.CtrlOn))
            shortcut = "Ctrl+" + e.KeyCode;
        else if (e.KeyCode == Keycode.F4 && e.HasModifiers(MetaKeyStates.AltOn))
            shortcut = "Alt+F4";
        else if (e.HasNoModifiers)
            shortcut = e.KeyCode switch { Keycode.F1 => "F1", Keycode.ForwardDel => "Delete", _ => null };
        if (shortcut == null) return false;

        // Remember only the owning menu. Rebuild it on each key press for live selection, power and history.
        desktopShortcutHeadings ??= DesktopHeadings.SelectMany(heading =>
            KeyboardCommands(BuildDesktopMenu(heading)).Select(command => (command.Entry.Shortcut!, heading)))
            .ToDictionary(pair => pair.Item1, pair => pair.heading, StringComparer.Ordinal);
        if (!desktopShortcutHeadings.TryGetValue(shortcut, out string? menu)) return false;
        foreach (var (entry, enabled) in KeyboardCommands(BuildDesktopMenu(menu)))
        {
            if (entry.Shortcut != shortcut) continue;
            desktopPressedKeys[key] = e.DownTime;
            if (enabled && entry.Execute != null)
            {
                CloseDesktopMenu();
                try { entry.Execute(); }
                catch (Exception ex) { Message(menu, ex.Message); }
            }
            return true;
        }
        return false;
    }

    private static IEnumerable<(DesktopMenuEntry Entry, bool Enabled)> KeyboardCommands(
        IReadOnlyList<DesktopMenuEntry> entries, bool parentEnabled = true)
    {
        foreach (var entry in entries)
        {
            bool enabled = parentEnabled && entry.Enabled;
            if (entry.Shortcut != null) yield return (entry, enabled);
            if (entry.Children != null)
                foreach (var child in KeyboardCommands(entry.Children, enabled)) yield return child;
        }
    }
}
