# Taskbar Toggler

A small Windows tray utility that hides other applications' windows and/or their taskbar buttons, and brings them back with one click or a global hotkey.

## Features

- **Two hiding modes**
  - **Window + icon**: the window and its taskbar button both disappear.
  - **Icon only**: only the taskbar button disappears. The window stays open on screen and keeps working.
- **Window list**: every window that has a taskbar button, with its icon, title, program name and current state. Hidden windows are shown in orange. Select several at once to hide or show them together.
- **Global hotkeys** that work from any application, even while Taskbar Toggler is in the tray:

  | Action                                | Default        |
  | ------------------------------------- | -------------- |
  | Hide the active window                | `Ctrl+Alt+H`   |
  | Show the most recently hidden window  | `Ctrl+Alt+S`   |
  | Show all hidden windows               | *(not set)*    |

  You can change them under **Hotkeys...**. If another program already uses a combination, the status line says so.
- **Runs in the system tray**: closing the main window keeps the app running, so hidden windows can still be restored and icon-only hiding keeps working.
- **Icon-only hiding stays hidden**: Explorer re-adds a taskbar button when a window is activated, flashes or changes its title, or when Explorer restarts. Taskbar Toggler watches for this and removes the button again.
- **Safe exit**: choosing **Exit** from the tray menu restores every hidden window before quitting.
- **Recovery after a crash**: the list of hidden windows is saved to disk, so the next run can still find and restore them.
- **Single instance**: starting a second copy just tells you the app is already running.

## Requirements

- Windows 10 or 11
- [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download), unless you use a self-contained build
- To build from source: the .NET 11 SDK

## Usage

1. Run `TaskbarToggler.exe`. The main window opens and an icon appears in the system tray.
2. Under **When hiding**, pick a mode. Both the buttons and the hotkeys use this mode.
3. Select one or more windows in the list and click **Hide**. To bring them back, select them and click **Show**, or click **Show all hidden**.
4. Press **F5** or click **Refresh** to update the list.
5. Close the window to send the app to the tray. Double-click the tray icon to open it again.
6. Right-click the tray icon and choose **Exit (restores everything)** to quit.

### Changing hotkeys

Click **Hotkeys...** (or use the tray menu), click a box and press the key combination you want.

- A combination needs Ctrl, Alt or Shift, except for F1–F24, which can be used alone.
- **Backspace**, **Delete** or **Esc** clears a hotkey.
- **Defaults** restores the default hotkeys.
- One combination can't be assigned to two actions.

## Building

```powershell
# Debug build
dotnet build

# Release build
dotnet build -c Release

# Single-file, self-contained executable (no runtime needed on the target machine)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

The executable is written to `bin/<Configuration>/net11.0-windows/` (or to `publish/` when you publish).

> Executables in this repository are stored with [Git LFS](https://git-lfs.com/). Run `git lfs install` before cloning to get the real binaries instead of pointer files.

## Data files

Settings and state are kept in `%LOCALAPPDATA%\TaskbarToggler\`:

| File            | Contents                                                       |
| --------------- | -------------------------------------------------------------- |
| `settings.json` | Default hiding mode and hotkey assignments                     |
| `hidden.json`   | Windows hidden at the moment, used to recover them after a crash |

Delete the folder to reset everything.

## How it works

| File                                 | Role                                                                 |
| ------------------------------------ | -------------------------------------------------------------------- |
| [Program.cs](Program.cs)             | Entry point and single-instance check (named mutex)                  |
| [MainForm.cs](MainForm.cs)           | Main window, tray icon, hotkey registration, shell-hook handling     |
| [HotkeysForm.cs](HotkeysForm.cs)     | Hotkey editor dialog and the key-capture text box                    |
| [WindowManager.cs](WindowManager.cs) | Lists windows, hides and shows them, saves hidden-window state       |
| [Settings.cs](Settings.cs)           | Hotkey model and settings stored as JSON                             |
| [Native.cs](Native.cs)               | Win32 P/Invoke declarations and the `ITaskbarList` COM interface     |

- **Window + icon** uses `ShowWindow(SW_HIDE)` / `SW_SHOW`.
- **Icon only** uses the shell's `ITaskbarList.DeleteTab` / `AddTab`.
- A window counts as a taskbar window if it is visible, has a title, has no owner, isn't cloaked, isn't a tool window (unless it also has `WS_EX_APPWINDOW`), and isn't the desktop, the taskbar or Taskbar Toggler itself.
- The app registers as a shell hook window (`RegisterShellHookWindow`) and listens for the `TaskbarCreated` message. This tells it when Explorer re-adds a button, so it can remove it again. A 500 ms timer does the same as a fallback.
- When state is loaded after a restart, a saved window is restored only if its handle still exists and belongs to the same program. This prevents acting on a reused handle.

## Limitations

- Windows of programs running as administrator can't be hidden unless Taskbar Toggler also runs as administrator (Windows UIPI).
- A window hidden in **Window + icon** mode is invisible everywhere, including Alt+Tab. Use the app, the tray menu or a hotkey to bring it back.
- If Taskbar Toggler is killed (not exited normally), windows stay hidden until you run it again and show them.
