namespace TaskbarToggler;

public sealed class MainForm : Form
{
    private static readonly Icon AppIcon =
        new(typeof(MainForm).Assembly.GetManifestResourceStream("TaskbarToggler.app.ico")!);

    private readonly WindowManager _manager = new();
    private readonly Settings _settings = Settings.Load();
    private readonly List<int> _registeredHotkeys = new();
    private readonly ListView _list = new();
    private readonly ImageList _icons = new();
    private readonly RadioButton _modeWindowAndIcon = new();
    private readonly RadioButton _modeIconOnly = new();
    private readonly NotifyIcon _tray = new();
    private readonly System.Windows.Forms.Timer _enforceTimer = new();
    private readonly Label _status = new();
    private uint _shellHookMsg;
    private uint _taskbarCreatedMsg;
    private bool _exiting;
    private bool _trayTipShown;

    public MainForm()
    {
        Text = "Taskbar Toggler";
        Icon = AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(560, 380);
        Size = new Size(720, 500);
        Font = new Font("Segoe UI", 9f);

        BuildUi();
        BuildTray();

        _enforceTimer.Interval = 500;
        _enforceTimer.Tick += (_, _) => _manager.EnforceIconOnly();
        _enforceTimer.Start();

        _manager.Load();
        RefreshList();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(10),
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // --- mode selection ---
        var modeBox = new GroupBox { Text = "When hiding", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(10, 4, 10, 8) };
        var modeFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        _modeWindowAndIcon.Text = "Hide the window AND its taskbar icon";
        _modeWindowAndIcon.AutoSize = true;
        _modeWindowAndIcon.Checked = _settings.DefaultMode != HideMode.IconOnly;
        _modeIconOnly.Text = "Hide ONLY the taskbar icon (window stays open on screen)";
        _modeIconOnly.AutoSize = true;
        _modeIconOnly.Checked = _settings.DefaultMode == HideMode.IconOnly;
        _modeIconOnly.CheckedChanged += (_, _) => { _settings.DefaultMode = SelectedMode; _settings.Save(); };
        modeFlow.Controls.Add(_modeWindowAndIcon);
        modeFlow.Controls.Add(_modeIconOnly);
        modeBox.Controls.Add(modeFlow);
        root.Controls.Add(modeBox, 0, 0);

        // --- window list ---
        _icons.ColorDepth = ColorDepth.Depth32Bit;
        _icons.ImageSize = new Size(LogicalToDeviceUnits(16), LogicalToDeviceUnits(16));
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = true;
        _list.HideSelection = false;
        _list.SmallImageList = _icons;
        _list.Dock = DockStyle.Fill;
        _list.Columns.Add("Window", 330);
        _list.Columns.Add("Program", 150);
        _list.Columns.Add("State", 170);
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.F5) RefreshList(); };
        root.Controls.Add(_list, 0, 1);

        // --- buttons ---
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        buttons.Controls.Add(MakeButton("Hide", (_, _) => HideSelected()));
        buttons.Controls.Add(MakeButton("Show", (_, _) => ShowSelected()));
        buttons.Controls.Add(MakeButton("Show all hidden", (_, _) => { _manager.ShowAll(); RefreshList(); }));
        buttons.Controls.Add(MakeButton("Refresh", (_, _) => RefreshList()));
        buttons.Controls.Add(MakeButton("Hotkeys...", (_, _) => EditHotkeys()));
        root.Controls.Add(buttons, 0, 2);

        _status.AutoSize = true;
        _status.ForeColor = SystemColors.GrayText;
        root.Controls.Add(_status, 0, 3);

        Controls.Add(root);
    }

    private static Button MakeButton(string text, EventHandler onClick)
    {
        var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(90, 30) };
        b.Click += onClick;
        return b;
    }

    private void BuildTray()
    {
        _tray.Icon = new Icon(AppIcon, SystemInformation.SmallIconSize);
        _tray.Text = "Taskbar Toggler";
        _tray.Visible = true;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => ShowFromTray());
        menu.Items.Add("Hotkeys...", null, (_, _) => { ShowFromTray(); EditHotkeys(); });
        menu.Items.Add("Show all hidden windows", null, (_, _) => { _manager.ShowAll(); RefreshList(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit (restores everything)", null, (_, _) => ExitApp());
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    private HideMode SelectedMode => _modeIconOnly.Checked ? HideMode.IconOnly : HideMode.WindowAndIcon;

    private List<WindowInfo> SelectedWindows() =>
        _list.SelectedItems.Cast<ListViewItem>().Select(i => (WindowInfo)i.Tag!).ToList();

    private void HideSelected()
    {
        foreach (var w in SelectedWindows()) _manager.Hide(w, SelectedMode);
        RefreshList();
    }

    private void ShowSelected()
    {
        foreach (var w in SelectedWindows()) _manager.Show(w);
        RefreshList();
    }

    private void RefreshList()
    {
        var selected = SelectedWindows().Select(w => w.Handle).ToHashSet();
        IntPtr? focused = (_list.FocusedItem?.Tag as WindowInfo)?.Handle;

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (Image img in _icons.Images) img.Dispose();
        _icons.Images.Clear();

        foreach (var w in _manager.GetWindows())
        {
            string key = w.Handle.ToString();
            IntPtr hIcon = Native.GetWindowIcon(w.Handle);
            if (hIcon != IntPtr.Zero)
            {
                try { using var ico = Icon.FromHandle(hIcon); _icons.Images.Add(key, ico.ToBitmap()); }
                catch { /* icon unavailable */ }
            }

            var item = new ListViewItem(w.Title) { Tag = w, ImageKey = key };
            item.SubItems.Add(w.Process);
            item.SubItems.Add(w.Mode switch
            {
                HideMode.WindowAndIcon => "Hidden (window + icon)",
                HideMode.IconOnly => "Hidden (icon only)",
                _ => "Visible",
            });
            if (w.Mode != HideMode.None) item.ForeColor = Color.DarkOrange;
            item.Selected = selected.Contains(w.Handle);
            _list.Items.Add(item);
            if (focused == w.Handle) item.Focused = true;
        }
        _list.EndUpdate();

        int hidden = _manager.Hidden.Count;
        _tray.Text = hidden == 0 ? "Taskbar Toggler" : $"Taskbar Toggler – {hidden} hidden";
    }

    // ---------------- hotkeys ----------------

    private void RegisterHotkeys()
    {
        foreach (int id in _registeredHotkeys) Native.UnregisterHotKey(Handle, id);
        _registeredHotkeys.Clear();

        var failed = new List<string>();
        foreach (var (action, key) in _settings.Hotkeys)
        {
            if (!key.IsSet) continue;
            int id = (int)action;
            if (Native.RegisterHotKey(Handle, id, key.NativeModifiers | Native.MOD_NOREPEAT, (uint)key.Key))
                _registeredHotkeys.Add(id);
            else
                failed.Add(key.ToString());
        }
        UpdateStatus(failed);
    }

    private void UpdateStatus(List<string>? failed = null)
    {
        var hk = _settings.Hotkeys;
        string text = $"Hotkeys:  {hk[HotkeyAction.HideActiveWindow]} = hide active window   •   " +
                      $"{hk[HotkeyAction.ShowLastHidden]} = show last hidden";
        if (hk[HotkeyAction.ShowAllHidden].IsSet) text += $"   •   {hk[HotkeyAction.ShowAllHidden]} = show all";
        if (failed is { Count: > 0 })
        {
            text += $"\nIn use by another app (not active): {string.Join(", ", failed)}. Choose others via Hotkeys...";
            _status.ForeColor = Color.Firebrick;
        }
        else
        {
            text += "\nClosing this window keeps the app running in the tray.";
            _status.ForeColor = SystemColors.GrayText;
        }
        _status.Text = text;
    }

    private void EditHotkeys()
    {
        // Release our hotkeys while editing so they can be pressed into the boxes.
        foreach (int id in _registeredHotkeys) Native.UnregisterHotKey(Handle, id);
        _registeredHotkeys.Clear();

        using var dlg = new HotkeysForm(_settings, AppIcon);
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _settings.Hotkeys = dlg.Result;
            _settings.Save();
        }
        RegisterHotkeys();
    }

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.HideActiveWindow:
            {
                var w = _manager.GetInfo(Native.GetForegroundWindow());
                if (w == null || w.Mode != HideMode.None) return; // desktop, taskbar, this app, already hidden
                _manager.Hide(w, SelectedMode);
                break;
            }
            case HotkeyAction.ShowLastHidden:
                if (_manager.LastHidden is { } last) _manager.Show(last);
                break;
            case HotkeyAction.ShowAllHidden:
                _manager.ShowAll();
                break;
        }
        RefreshList();
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        RefreshList();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        RefreshList();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _shellHookMsg = Native.RegisterWindowMessage("SHELLHOOK");
        _taskbarCreatedMsg = Native.RegisterWindowMessage("TaskbarCreated");
        Native.RegisterShellHookWindow(Handle);
        RegisterHotkeys();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY)
        {
            var action = (HotkeyAction)m.WParam.ToInt32();
            BeginInvoke(() => OnHotkey(action));
        }
        else if (_shellHookMsg != 0 && m.Msg == (int)_shellHookMsg)
        {
            int code = m.WParam.ToInt32();
            IntPtr hwnd = m.LParam;
            if (code is Native.HSHELL_WINDOWCREATED or Native.HSHELL_WINDOWACTIVATED or Native.HSHELL_REDRAW
                    or Native.HSHELL_RUDEAPPACTIVATED or Native.HSHELL_FLASH
                && _manager.IsIconOnlyHidden(hwnd))
            {
                // Let Explorer finish re-adding the button, then remove it again.
                BeginInvoke(() => _manager.EnforceIconOnly(hwnd));
            }
        }
        else if (_taskbarCreatedMsg != 0 && m.Msg == (int)_taskbarCreatedMsg)
        {
            // Explorer restarted: every button came back.
            BeginInvoke(() => _manager.EnforceIconOnly());
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exiting && e.CloseReason == CloseReason.UserClosing)
        {
            // Keep running in the tray so hidden windows stay recoverable and icon-only hiding stays enforced.
            e.Cancel = true;
            Hide();
            if (!_trayTipShown)
            {
                _tray.ShowBalloonTip(3000, "Taskbar Toggler", "Still running here. Right-click → Exit to restore everything and quit.", ToolTipIcon.Info);
                _trayTipShown = true;
            }
            return;
        }

        _enforceTimer.Stop();
        _manager.ShowAll();
        Native.DeregisterShellHookWindow(Handle);
        foreach (int id in _registeredHotkeys) Native.UnregisterHotKey(Handle, id);
        _tray.Visible = false;
        _tray.Dispose();
        base.OnFormClosing(e);
    }
}
