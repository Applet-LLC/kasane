# 16. Troubleshooting and Known Limitations

## If you are stuck or find a bug

If the help does not answer your question and you can use an AI agent, try the kasane-MCP server. The MCP server reads the help and helps you create the key remap settings you want. It has been confirmed to work in the free version of Claude Desktop and in Muse (muse.ai).

- [kasane-mcp - npm](https://www.npmjs.com/package/kasane-mcp)

If the kasane-MCP server cannot help, or you find a bug or want a new feature, post it in GitHub Issues. If the same bug has already been reported, a workaround may be posted there. You can write in Japanese or English.

- [Issues · Applet-LLC/kasane](https://github.com/Applet-LLC/kasane/issues)

For questions about your Gumroad account or purchase, such as being unable to log in to Gumroad, changing your registered email address, or canceling a subscription, contact Gumroad.

For anything else, you can also contact us by email ([appletllc@gmail.com](mailto:appletllc@gmail.com)) for support.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| The keyboard list shows only "(Driver not connected: edit and export only)" | The driver is not loaded, or the license is not active. Check that you restarted after installation, and check the state of [License Manager](03-license.html) |
| You press a key in **Press to identify...** but the keyboard is not found | The driver does not recognize that keyboard. Check that you restarted after activating the license |
| "Cannot apply" is shown | Fix the reason shown and apply again. At that point, the keyboard's settings have not changed. Examples are a `MO(n)` to a layer that does not exist, and the same scan code being recorded for two keys (the latter needs calibration to be redone) |
| You set something up, but a different key is swapped | This is a keyboard that sends a signal different from the standard. In **Calibrate...**, measure that key with single-key calibration and apply again ([6. Calibration](06-calibration.html)) |
| There is a key with a red border | It is a key that cannot be identified. Measure it with single-key calibration only when you want to change it. If you do not change it, you can leave it as it is |
| "It swaps even though it is OFF" or "I set it up but it has no effect" | Look first at the status marks (ON, OFF, No settings) in the status bar at the bottom of the window ([5. Editor Basics](05-editor-basics.html)) |
| A wrong setting left you unable to type | Hold down the emergency-release combination for 3 seconds ([7. Emergency Release](07-emergency.html)) |
| Settings disappeared after you changed the USB port, or re-paired a Bluetooth keyboard | A keyboard is treated as a different keyboard for each port. Put it back in the original port, or move the settings with export and import ([15. Backup and Migration](15-backup-migrate.html)). Also see "Sharing scope" in [13. Settings Dialog](13-settings.html) |
| Right after you restart Windows, the first few characters typed on a Bluetooth keyboard are not remapped | It can take up to about 3 seconds for the tray to turn remapping back ON. If you turn **Remap only while the tray is running** in "General" of the settings dialog OFF, remapping works from the first character ("Remapping linked to the tray" in [4. Tray](04-tray.html)) |
| When you press right Alt, the output is that of a simultaneous press of left Ctrl and left Alt (AltGr) | This is how Windows keyboard layouts work when the Windows language settings use a keyboard layout other than US, Japanese, or Korean. kasane cannot solve it. Review the Windows keyboard layout settings |
| When you select a keyboard, "These settings are shared with "…"." appears at the top of the window and you cannot change the settings | With shared settings (Share across all keyboards, Share across the same model), only the main keyboard can change them. Press **Open "…"** in the banner to switch to the main keyboard, or press **Make this the main keyboard** ([13. Settings Dialog](13-settings.html#scope-main)) |
| You turned one keyboard OFF, and other keyboards turned OFF too | With shared settings, OFF applies to all connected keyboards in the same scope. Press **Apply to keyboard (ON)** on the main keyboard to turn them back on |
| You cannot press Apply to keyboard (ON) | You are in read-only mode. Press **Restart as administrator** at the top of the window. It also cannot be pressed while a keyboard other than the main one is selected with shared settings (see the "shared with" row in this table) |
| You use administrator protection, and a UAC prompt appears at every sign-in | Autostart is still the Run key, not the task. The installer may not have found the signed-in user at installation. Run the installer (repair) while signed in as the user who will use kasane ([4. Tray](04-tray.html)) |
| You use administrator protection, and settings are not saved. When you try to close the editor, it says saving failed | The account whose name starts with `ADMIN_` cannot write to the settings folder. Choose **Fix data folder access…** in the tray menu. One authentication prompt appears. If it does not appear in the menu, install again with the settings folder specified ([15. Backup and Migration](15-backup-migrate.html)) |
| You use administrator protection, and the tray icon stays hidden and does not appear on the taskbar | If autostart is not a task, the setting to show the icon may not be writable. Run the installer (repair), as above |
| The tray still starts from Task Scheduler even after you disabled administrator protection | Choose repair in an overwrite installation, or uninstall and install again. Starting goes back to the Run key |
| Installation failed | See "If something goes wrong" in [1. Installation](01-install.html) |

## Known limitations

These are the limitations known now. Some individual limitations are written in each chapter.

- You cannot use or save separate keyboard settings for each user. The settings are common to all users. You can apply your own settings after you sign in and use them. In that case, it is a good idea to put the settings back before you sign out.
- Even if the Windows keyboard layout setting does not match the legends on the keycaps, you can remap keys by scan code. However, even with the Windows keyboard layout set to "Connected keyboard", Windows may not recognize an ACPI (PS/2) keyboard, or a keyboard that does not support Plug and Play, automatically. Also consider the settings in the i8042prt tab of the settings dialog. You can check the current Windows settings with the keyboard layout tool "Mana" (https://github.com/Applet-LLC/mana).
- Windows may recognize one keyboard as several devices (hardware IDs that differ at the end, such as `MI_00` and `MI_01&Col03`). kasane treats them as separate keyboards and shows them on separate rows in the keyboard list. Set up your remaps on each of them. If you set them up on only one, some keys of the same keyboard (such as media keys, or keys pressed while many keys are held down) may not be remapped. To find out which row a key that is not remapped comes from, use **Press to identify...** in the editor and press that key ("Choosing the keyboard to configure" in [5. Editor Basics](05-editor-basics.html)).
- Some of the screenshots are still from the Japanese version.
- When you are not an administrator, "Input check" in calibration and "Test simultaneous press" in emergency release check with Windows key input (a low-level keyboard hook). There are limits such as right Shift not being handled, and the release not arriving for some keys. When you start as administrator, keys are received directly from the driver, so you can check accurately.
- A keyboard that sends right Shift as `E0 36` may not be handled by calibration (not confirmed on real hardware).
- The feature that reads the IME state with TSF is experimental. The problem that using it makes Explorer start slowly has not been solved ([10. IME Linking and Kana Layouts](10-ime-nicola.html)).

## The environment variable KASANE

This specifies the settings folder. It is valid only when you enter an absolute path. When it is invalid or not set, `%LOCALAPPDATA%\applet\kasane` is used.

- You normally specify it in the installer ([1. Installation](01-install.html)).
- The value is read again each time it is used. After you change it, restart, or sign out and sign in, as needed.

## Command line

You do not use these in normal operation. They are for being called from the installer, from diagnostics, and from other tools.

| Executable | Arguments | Contents |
|---|---|---|
| `kasane.exe` | `--install-import <file>` | Writes a `*.kasane.json` to the driver's registry. Used by the installer |
| `kasane.exe` | `--restore-import-backup [model or --all]` | Restores the settings from before the import at installation |
| `kasane.exe` | `--import-pending` | Imports `kasane-import.json` in the settings folder, only for keyboards without settings. The tray calls it at startup |
| `kasane.exe` | `--prepare-data-dir <folder> <file>` | Creates the settings folder and sets its permissions. Used by the installer |
| `kasane.exe` | `--dump-text <UniqId> [<output>]` | Writes the assignment list as text from saved settings ([5. Editor Basics](05-editor-basics.html#remap-text)). If you omit the output, it writes to standard output, so receive it like `kasane.exe --dump-text 55F70000 > a.txt` |
| `kasane-tray.exe` | `--probe-ime` | Diagnostics. Waits 3 seconds and writes the IME state to `%TEMP%\kasane-ime-probe.txt` |
| `DriverManager.exe` | `install keyboard`, `uninstall keyboard`, `check-pending` | Installs and removes the driver, and checks for a pending removal. Administrator rights are required |
| `KeymapTool.exe` | `--apply-simple` and others | The command-line configuration tool |

How to configure from commands is in [18. KeymapTool and Samples](18-keymaptool.html).

## Logs and files

| Location | Contents |
|---|---|
| `tray.log` in the settings folder | A record of tray problems |
| `editor.log` in the settings folder | A record of editor errors while Windows was shutting down |
| `import.log` in the settings folder | A record of settings imports |
| `%ProgramData%\applet\kasane\import.log` | The result of the import at installation |
| `%ProgramData%\kbdlayer-license\debug.log` | The log of the license service |
| `%ProgramData%\kbdlayer-license\gui-debug.log` | The log of License Manager |
| `%TEMP%\MSI*.LOG` | The installation log |
| The Windows event log (source `kasaneLicenseSvc`) | Events of the license service |

## Internal names

| Name | What it is for |
|---|---|
| `kbdlayer`, `kbdlayer.sys` | The keyboard driver, and its service name |
| `kbdlayer-license` | The license storage location, an internal name used by license management |
