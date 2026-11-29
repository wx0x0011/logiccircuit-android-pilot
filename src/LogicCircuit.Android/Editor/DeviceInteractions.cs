// SPDX-License-Identifier: GPL-3.0-only
using Android.App;
using Android.Content;
using Android.Media;
using Android.Text;
using Android.Views;
using Android.Widget;
using LogicCircuit.Editor;
using System.Globalization;

namespace LogicCircuit.AndroidPilot;

// The shared looping WAV is LogicCircuit.org's Properties/default.wav (upstream aec3418d).
internal sealed class DeviceInteractions(Activity activity) {
    private MediaPlayer? player;
    private AlertDialog? inputDialog;

    public void SetAudio(bool active) {
        if (!active) {
            if (player != null && player.IsPlaying) { player.Pause(); player.SeekTo(0); }
            return;
        }
        if (player == null) {
            int resource = activity.Resources!.GetIdentifier("logic_sound", "raw", activity.PackageName);
            if (resource == 0) return;
            player = MediaPlayer.Create(activity,resource);
            if (player == null) return;
            player.Looping = true;
        }
        if (!player.IsPlaying) player.Start();
    }

    public void Deactivate() {
        inputDialog?.Dismiss();
        inputDialog = null;
        if (player != null) { player.Release(); player.Dispose(); player = null; }
    }

    public void OpenSensor(CircuitElement element, CircuitSimulation simulation, Action changed, Guid? runtimeId = null) {
        Guid inputId = runtimeId ?? element.Id;
        string mode = element.Get("SensorType") switch {
            "3" => "Manual", "4" => "KeyCode", "5" => "ASCII", var name => name
        };
        if (mode is not ("Manual" or "KeyCode" or "ASCII")) return;
        inputDialog?.Dismiss();
        var entry = new EditText(activity);
        entry.SetSingleLine(true);
        entry.InputType = InputTypes.ClassText | InputTypes.TextFlagNoSuggestions;
        void Send(uint value) {
            if (simulation.SetInput(inputId,value)) changed();
        }
        var builder = new AlertDialog.Builder(activity).SetTitle(element.Label)!.SetView(entry)!;
        if (mode == "Manual") {
            entry.Text = simulation.ReadSymbol(inputId).Replace("0x","",StringComparison.OrdinalIgnoreCase);
            entry.SelectAll();
            builder.SetMessage(UiLanguage.Text("Enter a hexadecimal value."));
            builder.SetNegativeButton(UiLanguage.Key("TitleCancel", "Cancel"),(_,_)=>{});
            builder.SetPositiveButton(UiLanguage.Key("TitleApply", "Apply"),(_,_)=>{});
        } else {
            builder.SetMessage(mode=="ASCII" ? UiLanguage.Text("Type a character or hold down a hardware key. The output returns to zero when you release the key.") :
                UiLanguage.Text("Hold down a hardware key or type a letter or number on the on-screen keyboard. The output uses LogicCircuit desktop key codes."));
            builder.SetPositiveButton(UiLanguage.Text("Done"),(_,_)=>{});
        }
        var dialog = builder.Create()!;
        inputDialog = dialog;
        int generation = 0;
        uint? held = null;
        if (mode != "Manual") {
            // A hardware key has distinct press and release events. Android IMEs may supply
            // only committed text, so synthesize a short pulse for one committed character.
            entry.KeyPress += (_,args) => {
                var key = args.Event;
                if (key == null || args.KeyCode == Keycode.Back) { args.Handled = false; return; }
                uint code = mode == "KeyCode" ? DesktopKey(args.KeyCode) : (uint)Math.Max(0,key.UnicodeChar);
                if (key.Action == KeyEventActions.Down && code != 0) {
                    generation++; held = code; Send(code); args.Handled = true;
                } else if (key.Action == KeyEventActions.Up && held.HasValue) {
                    generation++; held = null; Send(0); args.Handled = true;
                } else args.Handled = false;
            };
            entry.AfterTextChanged += (_,_) => {
                if (string.IsNullOrEmpty(entry.Text) || dialog != inputDialog) return;
                char c = entry.Text[0];
                entry.Text = "";
                uint code = mode == "ASCII" ? c : TypedDesktopKey(c);
                if (code == 0) return;
                int serial = ++generation;
                held = code;
                Send(code);
                entry.PostDelayed(() => {
                    if (serial == generation && dialog == inputDialog) { held=null; Send(0); }
                }, 120);
            };
        }
        dialog.DismissEvent += (_,_) => {
            generation++;
            if (inputDialog == dialog) inputDialog=null;
            if (held.HasValue) { held=null; Send(0); }
        };
        dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysVisible);
        dialog.Show();
        if (mode == "Manual") {
            dialog.GetButton((int)DialogButtonType.Positive)!.Click += (_,_) => {
                string raw = (entry.Text ?? "").Trim();
                if (raw.StartsWith("0x",StringComparison.OrdinalIgnoreCase)) raw = raw[2..];
                if (!uint.TryParse(raw,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out uint value)) {
                    entry.Error = UiLanguage.Text("Enter 1 to 8 hexadecimal digits."); return;
                }
                Send(value);
                dialog.Dismiss();
            };
        }
        entry.RequestFocus();
    }

    // WPF's System.Windows.Input.Key is what native project files were authored against.
    internal static uint DesktopKey(Keycode key) {
        if (OperatingSystem.IsAndroidVersionAtLeast(36) && key >= Keycode.F13 && key <= Keycode.F24)
            return (uint)(102 + (int)key - (int)Keycode.F13);
        return key switch {
            >= Keycode.A and <= Keycode.Z => (uint)(44+(int)key-(int)Keycode.A),
            >= Keycode.Num0 and <= Keycode.Num9 => (uint)(34+(int)key-(int)Keycode.Num0),
            >= Keycode.Numpad0 and <= Keycode.Numpad9 => (uint)(74+(int)key-(int)Keycode.Numpad0),
            >= Keycode.F1 and <= Keycode.F12 => (uint)(90+(int)key-(int)Keycode.F1),
            Keycode.Del=>2, Keycode.Tab=>3, Keycode.Clear=>5, Keycode.Enter or Keycode.NumpadEnter=>6,
            Keycode.Break=>7, Keycode.CapsLock=>8, Keycode.Kana=>9, Keycode.Escape=>13,
            Keycode.Henkan=>14, Keycode.Muhenkan=>15, Keycode.Space=>18, Keycode.PageUp=>19,
            Keycode.PageDown=>20, Keycode.MoveEnd=>21, Keycode.MoveHome=>22, Keycode.DpadLeft=>23,
            Keycode.DpadUp=>24, Keycode.DpadRight=>25, Keycode.DpadDown=>26, Keycode.DpadCenter=>27,
            Keycode.Sysrq=>30, Keycode.Insert=>31, Keycode.ForwardDel=>32, Keycode.Help=>33,
            Keycode.MetaLeft=>70, Keycode.MetaRight=>71, Keycode.Menu=>72, Keycode.Sleep=>73,
            Keycode.NumpadMultiply=>84, Keycode.NumpadAdd=>85, Keycode.NumpadComma=>86,
            Keycode.NumpadSubtract=>87, Keycode.NumpadDot=>88, Keycode.NumpadDivide=>89,
            Keycode.NumLock=>114, Keycode.ScrollLock=>115, Keycode.ShiftLeft=>116, Keycode.ShiftRight=>117,
            Keycode.CtrlLeft=>118, Keycode.CtrlRight=>119, Keycode.AltLeft=>120, Keycode.AltRight=>121,
            Keycode.Search=>126, Keycode.Bookmark=>127, Keycode.VolumeMute=>129, Keycode.VolumeDown=>130,
            Keycode.VolumeUp=>131, Keycode.MediaNext=>132, Keycode.MediaPrevious=>133, Keycode.MediaStop=>134,
            Keycode.MediaPlayPause=>135, Keycode.Envelope=>136, Keycode.Semicolon=>140,
            Keycode.Equals or Keycode.Plus=>141, Keycode.Comma=>142, Keycode.Minus=>143,
            Keycode.Period=>144, Keycode.Slash=>145, Keycode.Grave=>146, Keycode.LeftBracket=>149,
            Keycode.Backslash=>150, Keycode.RightBracket=>151, Keycode.Apostrophe=>152, _=>0
        };
    }

    private static uint TypedDesktopKey(char c) => char.ToUpperInvariant(c) switch {
        >= 'A' and <= 'Z' and var letter => (uint)(44+letter-'A'),
        >= '0' and <= '9' and var digit => (uint)(34+digit-'0'),
        ' '=>18, '\t'=>3, '\r' or '\n'=>6, ';' or ':'=>140, '=' or '+'=>141, ',' or '<'=>142,
        '-' or '_'=>143, '.' or '>'=>144, '/' or '?'=>145, '`' or '~'=>146,
        '[' or '{'=>149, '\\' or '|'=>150, ']' or '}'=>151, '\'' or '"'=>152, _=>0
    };
}
