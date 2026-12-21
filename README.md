# Hub7

Hub7 is a Windows desktop launcher built with WPF for .NET Framework 4.8. It groups applications into modes, provides a global search window, and stays available from the system tray.

## Requirements

- Windows 7 SP1 or later
- .NET Framework 4.8
- Visual Studio with the .NET desktop development workload, or the .NET SDK and Windows targeting support

The WPF application targets `net48` and must be built and tested on Windows. The Linux Codespace is intended for editing and code review, not running the WPF app or its `net48` tests.

## Appearance

Hub7 uses a custom dark WPF theme with no third-party UI libraries. Its palette uses a charcoal window background, raised cards, blue accent states, and distinct success/error colors. Rounded cards, mode/filter chips, type icons, and short hover/fade transitions are shared by the main window, search, mode editor, and clipboard history. The tray menu uses a matching dark renderer. The application and tray use the generated multi-size Hub7 icon. The interface uses Segoe UI, with Consolas for hotkeys and code-like values.

## Build and run

Open `Hub7.sln` in Visual Studio and build the solution, or run this from a Windows command prompt:

```powershell
dotnet build Hub7.sln
```

Run `Hub7.UI.exe` from `Hub7.UI\bin\Debug\net48\` (or the matching Release directory). For Windows 7 deployment, copy the **entire** `bin\Debug\net48` output directory next to the executable location. Do not copy only the EXE: `Hub7.Core.dll`, `Hub7.Integrations.dll`, and `Hub7.UI.exe.config` are required.

## Using Hub7

- **Modes:** activate a mode from the main window, tray menu, or its configured global hotkey. The default sample mode is `Играть` (`Ctrl+Alt+1`).
- **Application tiles:** when `Apps` is empty, Hub7 seeds Steam, Vesktop, Legacy Launcher, and Internet Explorer example entries. The Vesktop and Legacy Launcher paths use the configured `C:\Users\Admin` locations; update them in `%APPDATA%\Hub7\config.json` if your Windows account or install path differs.
- **Main window:** press `Ctrl+Alt+0` or choose “Открыть Hub7” in the tray.
- **Search:** press `Ctrl+Space`, type a query, use Up/Down, press Enter to execute, or Esc to close. Search includes configured apps, commands, snippets, and Everything results when Everything is available.
- **Clipboard history:** press `Ctrl+Alt+V` or choose “История буфера” in the tray to search, filter, pin, copy, remove, or export saved entries as Markdown. Code-like entries use a monospace preview. Image history is not implemented yet. In global search, clipboard entries copy to the clipboard; snippets paste into the window that was active before search opened.
- **Snippets:** default configurations include a DeepSeek review prompt and Git command template. Existing configurations receive these once and can remove them normally.
- **Tray:** closing the main window hides it to the tray. Double-click the tray icon to show or hide Hub7. Use the tray menu to open modes or exit.
- **Autostart:** select “Запускать с Windows” in the main window to manage the current-user Run key.

VPN and Yandex Music integrations are implemented with platform/API limitations described below. Do Not Disturb remains a placeholder. Minecraft profiles can be edited from the “Minecraft” button in the main window; configure a Legacy Launcher executable and its supported arguments, or provide `javaw.exe`, JVM options, and the complete Java launch arguments (including classpath and main class). Legacy Launcher command-line profile selection is not assumed. `> mc <profile-id>` launches a configured profile. Minecraft backups merge files into the selected `saves` folder on restore; they do not delete worlds absent from the archive. Git actions require `git.exe` on PATH and a configured repository path. The search file provider needs Everything or its `es.exe` command-line client.

Yandex Music login supports OAuth Device Flow and manual token entry. Manually entered tokens and OAuth credentials are encrypted using Windows DPAPI for the current user. Treat copied browser/client tokens as account credentials; Hub7 does not log them. Play/pause/track changes use Windows media keys; reading status depends on the unofficial Yandex Music API. The browser opens only after choosing “Войти”; playlist links are not opened by launching a browser.

Plugins are loaded only from `%APPDATA%\Hub7\plugins\`. Build a plugin against `Hub7.Core`, implement `IHub7Plugin`, and copy its DLL into that directory. To try the included example, build `Hub7.Plugins.Sample\Hub7.Plugins.Sample.csproj` in Release and copy `Hub7.Plugins.Sample.dll` from its `bin\Release\net48` directory. The Sample project demonstrates a mode action, search provider, and tray item. Mode actions use `ActionType.Plugin` with the namespaced action ID displayed in the Plugins window. Plugins are trusted in-process .NET assemblies: they can execute code with Hub7's user permissions. Reload creates new plugin instances, but .NET Framework does not unload the old assemblies; restart Hub7 before replacing a plugin DLL.

## User data and logs

- Configuration: `%APPDATA%\Hub7\config.json`
- Clipboard history: `%APPDATA%\Hub7\clipboard.json`
- Logs: `%APPDATA%\Hub7\logs\hub7-YYYYMMDD.log`; logs older than seven days are removed at application startup.
- WireGuard `.conf` files: `%APPDATA%\Hub7\vpn\`; private keys stay in these files and are excluded from `config.json` and Hub7 logs. The executable path is configurable in VPN settings and defaults to `C:\Program Files\WireGuard\wireguard.exe`.
- Yandex Music OAuth data: `%APPDATA%\Hub7\yandex_token.dat`, encrypted by DPAPI for the current Windows user; the token is not stored in `config.json` or logs.
- Minecraft world backups: `%APPDATA%\Hub7\mc-backups\`; the UI keeps at most ten archives per profile by default.
- Plugins: `%APPDATA%\Hub7\plugins\`; DLLs are loaded locally, not downloaded.
- The current official WireGuard for Windows installer supports Windows 10/11 and listed Windows Server versions, not Windows 7. Hub7 checks the tunnel service and reports failures, but cannot promise WireGuard compatibility on Windows 7; connection and service management also require administrator approval.

## MVP acceptance checklist

Run the Windows-only checks on Windows 7 SP1 with .NET Framework 4.8:

- [ ] Hub7 starts; the system-tray icon appears.
- [ ] The autostart checkbox adds/removes the current-user Run entry and retains its state after restart.
- [ ] The main window opens from the tray and with `Ctrl+Alt+0`; closing it hides it in the tray.
- [ ] Mode tiles show their activity state.
- [ ] `Играть` (`Ctrl+Alt+1`) runs its configured Steam, Minecraft profile, and other mode actions.
- [ ] `Ctrl+Space` opens search; a file can be found with Everything and opened with Enter; Esc closes search.
- [ ] Search commands `> vpn on`, `> mc <profile>`, and `> music play` respond; unavailable providers report their errors.
- [ ] Minecraft profile launch, backup/restore, crash parsing, and Git status/pull/push work with the user's configured paths and executables.
- [ ] Yandex Music sign-in and media controls work with the user's OAuth app and a running media client.
- [ ] Trusted plugin DLLs from `%APPDATA%\Hub7\plugins\` load, contribute search/mode/tray entries, and dispose on application exit.
- [ ] Configuration saves and reloads; the mode editor works and mode hotkeys are re-registered without removing `Ctrl+Space`.
- [ ] Memory remains below 50 MB and idle CPU usage below 1% in a representative run.
- [ ] Log entries are written; handled UI exceptions are logged and surfaced without silently disappearing.
- [ ] The `net48` tests pass on Windows.
