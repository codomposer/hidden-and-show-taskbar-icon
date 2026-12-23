using System.Text.Json;

namespace TaskbarToggler;

public enum HideMode
{
    /// <summary>Visible normally.</summary>
    None = 0,
    /// <summary>The window and its taskbar button are both hidden.</summary>
    WindowAndIcon = 1,
    /// <summary>Only the taskbar button is hidden; the window stays on screen.</summary>
    IconOnly = 2,
}

public sealed class WindowInfo
{
    public IntPtr Handle { get; init; }
    public string Title { get; set; } = "";
    public string Process { get; set; } = "";
    public HideMode Mode { get; set; }
    public DateTime HiddenAt { get; set; }
}

/// <summary>
/// Hides and shows other applications' windows and taskbar buttons, and remembers what it has hidden.
/// </summary>
public sealed class WindowManager
{
    private readonly ITaskbarList _taskbar;
    private readonly Dictionary<IntPtr, WindowInfo> _hidden = new();
    private readonly string _statePath;
    private readonly IntPtr _ownProcessId;

    public WindowManager()
    {
        var type = Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090"))!;
        _taskbar = (ITaskbarList)Activator.CreateInstance(type)!;
        _taskbar.HrInit();

        _ownProcessId = Environment.ProcessId;
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarToggler");
        Directory.CreateDirectory(dir);
        _statePath = Path.Combine(dir, "hidden.json");
    }

    public IReadOnlyCollection<WindowInfo> Hidden => _hidden.Values;

    /// <summary>The most recently hidden window that still exists, or null.</summary>
    public WindowInfo? LastHidden
    {
        get { PruneDead(); return _hidden.Values.MaxBy(w => w.HiddenAt); }
    }

    /// <summary>
    /// Info for the top-level window that owns <paramref name="hWnd"/>, if it is one we track or one
    /// that has a taskbar button; otherwise null (desktop, taskbar, this app, tool windows...).
    /// </summary>
    public WindowInfo? GetInfo(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero) return null;
        IntPtr root = Native.GetAncestor(hWnd, Native.GA_ROOTOWNER);
        if (root != IntPtr.Zero) hWnd = root;
        if (_hidden.TryGetValue(hWnd, out var tracked)) return tracked;
        if (!IsTaskbarWindow(hWnd)) return null;
        return new WindowInfo { Handle = hWnd, Title = Native.GetTitle(hWnd), Process = Native.GetProcessName(hWnd) };
    }

    public bool IsIconOnlyHidden(IntPtr hWnd) =>
        _hidden.TryGetValue(hWnd, out var w) && w.Mode == HideMode.IconOnly;

    /// <summary>Windows that currently have (or, if hidden by us, would have) a taskbar button.</summary>
    public List<WindowInfo> GetWindows()
    {
        PruneDead();
        var result = new List<WindowInfo>();

        Native.EnumWindows((hWnd, _) =>
        {
            if (_hidden.TryGetValue(hWnd, out var tracked))
            {
                tracked.Title = Native.GetTitle(hWnd) is { Length: > 0 } t ? t : tracked.Title;
                result.Add(tracked);
            }
            else if (IsTaskbarWindow(hWnd))
            {
                result.Add(new WindowInfo
                {
                    Handle = hWnd,
                    Title = Native.GetTitle(hWnd),
                    Process = Native.GetProcessName(hWnd),
                    Mode = HideMode.None,
                });
            }
            return true;
        }, IntPtr.Zero);

        return result;
    }

    private bool IsTaskbarWindow(IntPtr hWnd)
    {
        if (!Native.IsWindowVisible(hWnd)) return false;
        if (Native.GetWindowTextLength(hWnd) == 0) return false;
        if (Native.GetWindow(hWnd, Native.GW_OWNER) != IntPtr.Zero) return false;
        if (Native.IsCloaked(hWnd)) return false;

        long ex = Native.GetWindowLongPtr(hWnd, Native.GWL_EXSTYLE).ToInt64();
        if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) return false;

        Native.GetWindowThreadProcessId(hWnd, out uint pid);
        if (pid == (uint)_ownProcessId) return false;

        string cls = Native.GetClass(hWnd);
        if (cls is "Progman" or "Shell_TrayWnd" or "WorkerW") return false;

        return true;
    }

    public void Hide(WindowInfo w, HideMode mode)
    {
        if (mode == HideMode.None) { Show(w); return; }
        if (w.Mode == mode) return;
        if (w.Mode != HideMode.None) Show(w); // switching modes: restore first

        if (mode == HideMode.WindowAndIcon)
        {
            Native.ShowWindow(w.Handle, Native.SW_HIDE);
        }
        else
        {
            _taskbar.DeleteTab(w.Handle);
        }

        w.Mode = mode;
        w.HiddenAt = DateTime.UtcNow;
        _hidden[w.Handle] = w;
        Save();
    }

    public void Show(WindowInfo w)
    {
        if (Native.IsWindow(w.Handle))
        {
            if (w.Mode == HideMode.WindowAndIcon)
            {
                Native.ShowWindow(w.Handle, Native.IsIconic(w.Handle) ? Native.SW_RESTORE : Native.SW_SHOW);
                Native.SetForegroundWindow(w.Handle);
            }
            else if (w.Mode == HideMode.IconOnly)
            {
                _taskbar.AddTab(w.Handle);
            }
        }

        w.Mode = HideMode.None;
        _hidden.Remove(w.Handle);
        Save();
    }

    public void ShowAll()
    {
        foreach (var w in _hidden.Values.ToList()) Show(w);
    }

    /// <summary>
    /// Explorer re-adds a taskbar button when the window is activated, retitled, flashes, or when
    /// Explorer restarts. Remove it again for every window in icon-only mode.
    /// </summary>
    public void EnforceIconOnly(IntPtr? only = null)
    {
        foreach (var w in _hidden.Values)
        {
            if (w.Mode != HideMode.IconOnly) continue;
            if (only is { } h && h != w.Handle) continue;
            if (Native.IsWindow(w.Handle)) _taskbar.DeleteTab(w.Handle);
        }
    }

    private void PruneDead()
    {
        var dead = _hidden.Keys.Where(h => !Native.IsWindow(h)).ToList();
        foreach (var h in dead) _hidden.Remove(h);
        if (dead.Count > 0) Save();
    }

    // ---- persistence: so windows hidden by a previous run (e.g. after a crash) can be recovered ----

    private sealed record SavedWindow(long Handle, string Title, string Process, HideMode Mode);

    private void Save()
    {
        try
        {
            var data = _hidden.Values.Select(w => new SavedWindow(w.Handle.ToInt64(), w.Title, w.Process, w.Mode)).ToList();
            File.WriteAllText(_statePath, JsonSerializer.Serialize(data));
        }
        catch { /* best effort */ }
    }

    public void Load()
    {
        try
        {
            if (!File.Exists(_statePath)) return;
            var data = JsonSerializer.Deserialize<List<SavedWindow>>(File.ReadAllText(_statePath)) ?? new();
            foreach (var s in data)
            {
                var h = new IntPtr(s.Handle);
                // Guard against handle reuse: the window must still exist and belong to the same program.
                if (!Native.IsWindow(h) || Native.GetProcessName(h) != s.Process) continue;
                _hidden[h] = new WindowInfo { Handle = h, Title = s.Title, Process = s.Process, Mode = s.Mode };
            }
            Save();
        }
        catch { /* ignore a corrupt state file */ }
    }
}
