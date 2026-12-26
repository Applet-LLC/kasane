# 15. Backup and Migration

This explains where kasane's settings are stored, and how to back them up and move them to another PC or keyboard.

## Settings are kept in three places

| Place | What it holds | What writes to it |
|---|---|---|
| The driver's registry | The settings that actually affect key input | When you press **Apply to keyboard (ON)** (administrator rights required) |
| The settings folder | The source data of the settings you edit in the editor, and the tray settings | The editor and the tray |
| `%ProgramData%\kbdlayer-license` | The license token and signing key | The license service |

What actually swaps the keys is the setting in the driver's registry. `project.json` in the settings folder is the source data for editing in the editor, and is written to the driver each time you apply. The editor has no Save button. It saves automatically when you close it, when you switch to another keyboard, and when you apply.

The license is not something to back up or take with you. You can check the license key in your Gumroad library. When you reinstall on the same PC, the service checks again with the saved key. On another PC, or after reinstalling Windows, activate the key again in License Manager.

<a id="data-folder"></a>
## The settings folder

If the environment variable `KASANE` has an absolute path, it is that folder. If not, it is `%LOCALAPPDATA%\applet\kasane`. You can check the current location in the "Data folder" tab of the settings dialog ([13. Settings Dialog](13-settings.html)).

To keep the settings files from becoming a mess, the settings folder is divided into folders by purpose. **Folders that kasane newly creates have names that start with `_` (an underscore)**, so they are easy to tell apart from the per-keyboard folders (named with 8 hexadecimal digits). Missing folders are created automatically at installation and whenever the editor and the tray start.

```
settings folder\
├─ README.txt          A note about this folder (written by kasane)
├─ _config\            App settings (tray.json)
├─ _keyboards\         Per-keyboard settings
│   └─ <UniqId>\       project.json and helper.json
├─ Layouts\            Your own layouts saved with "Add from KLE"
├─ backup\             Backups made automatically before an import or a reset
├─ _recovery\          Recovery file (kasane-recovery.kasane.json)
├─ _pending\           Files left by the installer, waiting to be imported
├─ _state\             State kasane writes by itself (paused keyboards, etc.)
├─ _logs\              Logs (tray.log, migrate.log, ...)
├─ _exports\<format>\  Default save location for exports
└─ _imports\<format>\  A place to put files to import (optional)
```

`<format>` is one of kasane, keymaptool, kanata, karabiner, nodoka, dvorakj, nicola and qmk (and kle for imports). The export and import screens open the folder for their format first.

| Folder | Contents | Back it up? | Safe to delete? |
|---|---|---|---|
| `_keyboards\<UniqId>\project.json` | The settings of one keyboard (layers, macros, combos, tap dances, key overrides, debounce, timing, NICOLA, the layout name, measured scan codes, the name you gave it) | Yes | Deleting it resets that keyboard's settings in the editor |
| `_keyboards\<UniqId>\helper.json` | That keyboard's helper actions, triggers, and per-app layers | Yes | Same as above |
| `_config\tray.json` | The tray settings (IME link, color mode, display language, and so on) and the helper settings shared by all keyboards. **Files in this folder are the ones meant for hand editing** (quit kasane first) | Yes | Deleting it resets the tray settings |
| `Layouts\kle-<name>.json` | Layouts saved with "Add from KLE" | Yes. Without it, settings that use that layout cannot be opened | Please do not delete |
| `backup\` | Backups made automatically before an import or a reset | Good to keep | Old ones can be deleted |
| `_recovery\` | Where a file exported with the recovery settings is kept | Yes | If deleted, the automatic import at reinstall will not work |
| `_pending\` | Files left by the installer, waiting to be imported | Not needed | Yes, once imported (if not yet, they are imported at the next start) |
| `_state\` | Records such as paused keyboards | Not needed | Yes |
| `_logs\` | Logs | Not needed | Yes |
| `_exports\`, `_imports\` | A place for the files you export or want to import | Only what you need | Up to you |

`<UniqId>` is an 8-digit hexadecimal number for each keyboard. Even for the same keyboard, it changes if you plug it into a different USB port. If you put the port back, the original settings can be used as they are.

### Moving from an earlier version

Earlier versions of kasane kept `tray.json`, the `<UniqId>` folders and so on directly in the settings folder. This version moves them to the places above automatically the first time it starts (or at installation). What was moved is recorded in `_logs\migrate.log`.

- Files you exported yourself (`*.kbd`, `*.nodoka`, `*.kasane.json`, and so on) directly in the settings folder are **left alone**. Feel free to move them under `_exports\`.
- A file that could not be moved (for example because it was in use) stays where it is and is moved again at the next start. Until then the file in the old location is used, so no settings are lost.
- If you go back to an older version of kasane, it cannot read the files in the new locations. First export **Everything** in this version, then import it in the older one.

## Making a backup

In **Export** of [14. Export and Import](14-import-export.html), choose **Everything** as the scope. The settings of all keyboards and the tray settings go into a single `*.kasane.json`.

If you choose **Include recovery settings** in the export, these settings for restoring to the same PC are also included: the tray settings (colors, language, how desktop icons are shown, and so on), the emergency-release key combination, the i8042prt settings, the priority keyboard settings, the sharing scope of each keyboard, and layouts you added yourself. A priority keyboard allowlist is handled differently when imported ([13. Settings Dialog](13-settings.html#priority-export)).

The license is not included in the export. Recovery settings are included only when you choose them.

If you only want to restore to the same keyboard on the same PC, you can also copy `_keyboards\`, `_config\`, and `Layouts\` in the settings folder.

## Moving to another PC or another keyboard

1. On the original PC, export **Everything**.
2. Install kasane on the new PC and connect the keyboard.
3. In the editor, import the file with **Export / Import...**. The keyboards in the file are matched to the connected keyboards automatically. Those with the same `UniqId` are assigned first, then those with the same `HardwareId`. If they do not match, you can choose on the screen.
4. When moving to a keyboard with a different layout (JIS and US, one with a numpad, and so on), assignments you did not intend may result. Check the import report.
5. Measured values (the results of calibration) are not carried over to another device. Do the calibration again if needed.

You can also import at installation time ([1. Installation](01-install.html)).

## Quick reference by situation

| Situation | What to do |
|---|---|
| Buying a new PC | Export everything on the old PC and import on the new PC. If you have layouts you added yourself, copy `Layouts\` too |
| Buying a new keyboard | Import the old keyboard's settings into the new keyboard. If the layout differs, check the report and do calibration again |
| You changed the USB port | The editor settings and tray settings are not carried over. Put it back in the original port, or move them with export and import. The driver settings carry over if the sharing scope is "Share across the same model" |
| Reinstalling | With an overwrite, the settings remain. Uninstalling deletes the driver settings. Export everything first |
| Resetting settings | Use the "Reset" tab of Export / Import |
| Using administrator protection | The elevated editor runs as a different user, so the save location differs. Pin the settings folder with the environment variable `KASANE` |

## When you use administrator protection

When Windows 11 administrator protection is enabled, the elevated editor and the tray run as a different account whose name starts with `ADMIN_` (for example, `ADMIN_applet`). The `%LOCALAPPDATA%` of this account is separate from that of the account you normally use.

If you specify the settings folder in the installer (the environment variable `KASANE` is set), the elevated editor and the tray see the same settings as your normal account. When you use administrator protection, specify the settings folder.

If the `ADMIN_` account cannot write to the folder you specified, **Fix data folder access…** appears in the tray menu. When you choose it, a single authentication prompt appears, and then it can be written to. The same guidance also appears in the notification when the tray starts.

If you try to close the editor while it still cannot write, it shows that saving failed, along with the save location and the user it runs as. If you press **Continue without saving (discard changes)**, your current changes are discarded and it closes. If you press **Go back**, you return to the editor.

The installer switches how the tray starts automatically depending on whether administrator protection is on ([4. Tray](04-tray.html)).

> If you want to restore the "i8042prt" and "Desktop" settings of the settings dialog after a reinstall, before you uninstall, export everything with **Include recovery settings** chosen. If you leave the save location at its default (`_recovery\kasane-recovery.kasane.json` in the settings folder), the installer imports it automatically when you specify the settings folder at the reinstall. Importing a file for which you did not choose it does not restore these.
