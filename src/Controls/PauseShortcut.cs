using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using Controls = System.Windows.Controls;

// Explorer owns this shortcut, including when the portable app isn't running.
static class PauseShortcut
{
    internal static string Link =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            "Snowfall Toggle.lnk"
        );
    internal static string TrayText =>
        "Snowfall · " + (Read(Link) ?? UiLanguage.Text("控制中心")) + UiLanguage.Text(" 開關飄雪");

    internal static string Combination(Key key, ModifierKeys mods)
    {
        var required = ModifierKeys.Control | ModifierKeys.Alt;
        if (mods != required && mods != (required | ModifierKeys.Shift))
            return null;
        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (!(vk >= 'A' && vk <= 'Z' || vk >= '0' && vk <= '9'))
            return null;
        return (mods == required ? "Ctrl + Alt + " : "Ctrl + Alt + Shift + ") + (char)vk;
    }

    static dynamic Open(string path)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
        return shell.CreateShortcut(path);
    }

    internal static string Read(string path)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            dynamic link = Open(path);
            string raw = link.Hotkey;
            if (string.IsNullOrWhiteSpace(raw) || link.Arguments != "toggle")
                return null;
            var mods = ModifierKeys.None;
            Key key = Key.None;
            foreach (var part in raw.ToUpperInvariant().Split('+'))
                switch (part)
                {
                    case "ALT":
                        mods |= ModifierKeys.Alt;
                        break;
                    case "CTRL":
                        mods |= ModifierKeys.Control;
                        break;
                    case "SHIFT":
                        mods |= ModifierKeys.Shift;
                        break;
                    default:
                        if (part.Length != 1)
                            return null;
                        key = KeyInterop.KeyFromVirtualKey(part[0]);
                        break;
                }
            return Combination(key, mods);
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static void Save(string path, string combo)
    {
        string app = System.Reflection.Assembly.GetEntryAssembly().Location;
        dynamic link = Open(path);
        if (
            File.Exists(path)
            && (
                link.Arguments != "toggle"
                || !string.Equals(
                    Path.GetFileName((string)link.TargetPath),
                    Path.GetFileName(app),
                    StringComparison.OrdinalIgnoreCase
                )
            )
        )
            throw new IOException("Shortcut already in use");
        link.TargetPath = app;
        link.Arguments = "toggle";
        link.WorkingDirectory = Path.GetDirectoryName(app);
        link.IconLocation = app + ",0";
        link.Hotkey = combo.Replace(" ", "").ToUpperInvariant();
        link.Save();
        if (Read(path) != combo)
            throw new IOException("Shortcut verification failed");
    }
}

sealed partial class WeatherDesk
{
    Controls.Button ShortcutButton()
    {
        string currentKey = PauseShortcut.Read(PauseShortcut.Link);
        var button = Button(currentKey ?? UiLanguage.Text("設定暫停快捷鍵"));
        button.Margin = new Thickness(18, 5, 18, 0);
        button.FontSize = 12;
        button.Height = 28;
        button.ToolTip = UiLanguage.Text(
            "點一下修改暫停與繼續快捷鍵，可加 Shift。請避開其他程式的快捷鍵，Esc 取消。"
        );
        bool listening = false;
        Action finish = delegate
        {
            listening = false;
            button.Content = currentKey ?? UiLanguage.Text("設定暫停快捷鍵");
            AutomationProperties.SetName(button, UiLanguage.Text("修改暫停快捷鍵 ") + currentKey);
        };
        finish();
        button.Click += delegate
        {
            button.Focus();
            listening = true;
            button.Content = UiLanguage.Text("按 Ctrl + Alt + 字母或數字");
        };
        button.LostKeyboardFocus += delegate
        {
            finish();
        };
        button.PreviewKeyDown += (sender, e) =>
        {
            if (!listening || e.Key == Key.Tab)
                return;
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                finish();
                return;
            }
            string combo = PauseShortcut.Combination(key, Keyboard.Modifiers);
            if (combo == null || e.IsRepeat)
                return;
            try
            {
                PauseShortcut.Save(PauseShortcut.Link, combo);
                currentKey = combo;
                action("shortcut");
                SaveStatus(UiLanguage.Text("已儲存快捷鍵"));
            }
            catch (Exception)
            {
                SaveStatus(UiLanguage.Text("無法寫入快捷鍵，請檢查開始功能表捷徑"));
            }
            finish();
        };
        return button;
    }
}
