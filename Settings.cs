using System.Text.Json;

namespace TaskbarToggler;

/// <summary>A key plus Ctrl/Alt/Shift modifiers. Key == Keys.None means "not set".</summary>
public sealed record Hotkey(Keys Modifiers, Keys Key)
{
    public static readonly Hotkey None = new(Keys.None, Keys.None);

    public bool IsSet => Key != Keys.None;

    public uint NativeModifiers =>
        ((Modifiers & Keys.Alt) != 0 ? 0x1u : 0) |
        ((Modifiers & Keys.Control) != 0 ? 0x2u : 0) |
        ((Modifiers & Keys.Shift) != 0 ? 0x4u : 0);

    public override string ToString()
    {
        if (!IsSet) return "(none)";
        var parts = new List<string>();
        if ((Modifiers & Keys.Control) != 0) parts.Add("Ctrl");
        if ((Modifiers & Keys.Alt) != 0) parts.Add("Alt");
        if ((Modifiers & Keys.Shift) != 0) parts.Add("Shift");
        parts.Add(KeyName(Key));
        return string.Join(" + ", parts);
    }

    public static string KeyName(Keys k) => k switch
    {
        >= Keys.D0 and <= Keys.D9 => ((char)('0' + (k - Keys.D0))).ToString(),
        >= Keys.NumPad0 and <= Keys.NumPad9 => "Num " + (k - Keys.NumPad0),
        Keys.Oemtilde => "`",
        Keys.OemMinus => "-",
        Keys.Oemplus => "=",
        Keys.OemOpenBrackets => "[",
        Keys.OemCloseBrackets => "]",
        Keys.OemPipe => "\\",
        Keys.OemSemicolon => ";",
        Keys.OemQuotes => "'",
        Keys.Oemcomma => ",",
        Keys.OemPeriod => ".",
        Keys.OemQuestion => "/",
        Keys.Next => "PageDown",
        Keys.Prior => "PageUp",
        _ => k.ToString(),
    };
}

public enum HotkeyAction
{
    HideActiveWindow = 1,
    ShowLastHidden = 2,
    ShowAllHidden = 4,
}

public sealed class Settings
{
    public HideMode DefaultMode { get; set; } = HideMode.WindowAndIcon;

    public Dictionary<HotkeyAction, Hotkey> Hotkeys { get; set; } = new()
    {
        [HotkeyAction.HideActiveWindow] = new(Keys.Control | Keys.Alt, Keys.H),
        [HotkeyAction.ShowLastHidden] = new(Keys.Control | Keys.Alt, Keys.S),
        [HotkeyAction.ShowAllHidden] = Hotkey.None,
    };

    public static string Describe(HotkeyAction a) => a switch
    {
        HotkeyAction.HideActiveWindow => "Hide the active window",
        HotkeyAction.ShowLastHidden => "Show the most recently hidden window",
        HotkeyAction.ShowAllHidden => "Show all hidden windows",
        _ => a.ToString(),
    };

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarToggler", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                // Drop hotkeys for actions that no longer exist (e.g. the old "ToggleSelected"),
                // otherwise the whole file would fail to load.
                var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(FilePath))!;
                if (node["Hotkeys"] is System.Text.Json.Nodes.JsonObject hotkeys)
                    foreach (var name in hotkeys.Select(p => p.Key).ToList())
                        if (!Enum.TryParse<HotkeyAction>(name, out _)) hotkeys.Remove(name);
                var s = node.Deserialize<Settings>();
                if (s != null)
                {
                    // Fill in actions added in newer versions.
                    foreach (var (action, key) in new Settings().Hotkeys)
                        s.Hotkeys.TryAdd(action, key);
                    return s;
                }
            }
        }
        catch { /* fall back to defaults */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* best effort */ }
    }
}
