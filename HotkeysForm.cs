namespace TaskbarToggler;

/// <summary>A text box that records the key combination pressed in it.</summary>
internal sealed class HotkeyBox : TextBox
{
    private Hotkey _hotkey = Hotkey.None;

    public HotkeyBox()
    {
        ReadOnly = true;
        BackColor = SystemColors.Window;
        ShortcutsEnabled = false;
        Cursor = Cursors.Hand;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Hotkey Hotkey
    {
        get => _hotkey;
        set { _hotkey = value; Text = value.ToString(); }
    }

    protected override bool IsInputKey(Keys keyData) => true;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Let plain Tab / Shift+Tab move focus; capture everything else (including Alt combos).
        if (keyData is Keys.Tab or (Keys.Tab | Keys.Shift)) return base.ProcessCmdKey(ref msg, keyData);
        HandleKey(keyData);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // Releasing modifiers without a key: show the saved value again.
        if (Text.EndsWith("+ ")) Text = _hotkey.ToString();
    }

    private void HandleKey(Keys keyData)
    {
        Keys key = keyData & Keys.KeyCode;
        Keys mods = keyData & Keys.Modifiers;

        if (mods == Keys.None && key is Keys.Back or Keys.Delete or Keys.Escape)
        {
            Hotkey = Hotkey.None;
            return;
        }

        if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.None)
        {
            Text = new Hotkey(mods, Keys.A).ToString()[..^1] + " "; // show "Ctrl + Alt + " while holding
            return;
        }

        bool isFunctionKey = key is >= Keys.F1 and <= Keys.F24;
        if (mods == Keys.None && !isFunctionKey)
        {
            Text = "Add Ctrl, Alt or Shift";
            return;
        }

        Hotkey = new Hotkey(mods, key);
    }
}

internal sealed class HotkeysForm : Form
{
    private readonly Dictionary<HotkeyAction, HotkeyBox> _boxes = new();

    public Dictionary<HotkeyAction, Hotkey> Result { get; } = new();

    public HotkeysForm(Settings settings, Icon icon)
    {
        Text = "Hotkeys";
        Icon = icon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9f);

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12), Dock = DockStyle.Fill };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));

        var help = new Label
        {
            Text = "Click a box and press the key combination. Backspace / Delete clears it.\n" +
                   "Hotkeys work everywhere, even while this app is in the tray.",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 0, 3, 10),
        };
        table.Controls.Add(help, 0, 0);
        table.SetColumnSpan(help, 2);

        int row = 1;
        foreach (HotkeyAction action in Enum.GetValues<HotkeyAction>())
        {
            table.Controls.Add(new Label { Text = Settings.Describe(action), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 12, 6) }, 0, row);
            var box = new HotkeyBox { Dock = DockStyle.Fill, Hotkey = settings.Hotkeys.GetValueOrDefault(action, Hotkey.None) };
            _boxes[action] = box;
            table.Controls.Add(box, 1, row);
            row++;
        }

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(80, 28) };
        var ok = new Button { Text = "Save", AutoSize = true, MinimumSize = new Size(80, 28) };
        var reset = new Button { Text = "Defaults", AutoSize = true, MinimumSize = new Size(80, 28) };
        ok.Click += (_, _) => Save();
        reset.Click += (_, _) =>
        {
            foreach (var (action, key) in new Settings().Hotkeys) _boxes[action].Hotkey = key;
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        buttons.Controls.Add(reset);
        table.Controls.Add(buttons, 0, row);
        table.SetColumnSpan(buttons, 2);

        Controls.Add(table);
        AcceptButton = null; // Enter must be recordable as a hotkey key
        CancelButton = cancel;
    }

    private void Save()
    {
        var used = _boxes.Where(b => b.Value.Hotkey.IsSet).GroupBy(b => b.Value.Hotkey).FirstOrDefault(g => g.Count() > 1);
        if (used != null)
        {
            MessageBox.Show(this, $"{used.Key} is assigned to more than one action.", "Hotkeys", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        foreach (var (action, box) in _boxes) Result[action] = box.Hotkey;
        DialogResult = DialogResult.OK;
    }
}
