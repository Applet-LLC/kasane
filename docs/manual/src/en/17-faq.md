# 17. FAQ

<a id="ll-hook"></a>
## How is kasane different from remapping tools that use a low-level keyboard hook?

Many key remapping tools use the Windows low-level keyboard hook (`WH_KEYBOARD_LL`). The hook runs after Windows has received the key input, inside the desktop of the signed-in user. The tool cancels the key that was pressed and puts in a replacement key with `SendInput`.

kasane rewrites the scan codes that come from the keyboard in a keyboard driver (a filter driver below the keyboard class driver). Because it rewrites them before Windows receives them, Windows sees the keys that kasane sends as input from a real keyboard.

Because of this difference, kasane can do the following remaps, which a low-level keyboard hook cannot.

### Key combinations reserved by Windows

- A hook can neither block nor produce Ctrl+Alt+Del (the security screen). With kasane, you can, for example, turn Delete into another key so that pressing the physical Ctrl+Alt+Del keys does not bring up the security screen. You can also do the reverse and send Ctrl+Alt+Del from a single key.
- Win+L (lock) is not blocked even if a hook cancels Win. If kasane turns Win into another key, Win+L never happens in the first place.
- The same applies to other operations that Windows watches for by itself, such as Sticky Keys (press Shift five times), Filter Keys (hold the right Shift for 8 seconds), and high contrast (Left Alt+Left Shift+PrintScreen).

If you turn these keys into other keys, you lose those operations. kasane asks for confirmation before applying ("Warnings for reserved keys" in [8. Assigning Keys](08-key-assign.html#reserved-keys)).

### The sign-in screen, the lock screen, and UAC prompts

- A hook does not reach a separate desktop (the secure desktop), such as the one for UAC prompts. kasane's remapping works there too.
- On the sign-in screen and the lock screen, you can type your password with Dvorak or with "CapsLock as Ctrl" still in effect. A hook-based tool does not run until you have signed in.
- The driver remembers the settings you applied to the keyboard, so remapping works right after startup, before the tray starts.

However, with the default settings, remapping goes OFF on sign-out, on shutdown, and when the screen is locked. To remap on the sign-in screen and the lock screen as well, turn OFF **Remap only while the tray is running** in "General" of the settings dialog ("Remapping linked to the tray" in [4. Tray](04-tray.html)).

### Windows running as administrator

Keys that a hook-based tool running with normal rights puts in with `SendInput` are stopped by UIPI (the Windows mechanism that protects windows with higher rights) and do not reach windows running as administrator. kasane's output is treated as input from the keyboard, so it reaches windows regardless of their rights.

### Apps that ignore keys put in by programs

Keys put in with `SendInput` carry a mark (`LLKHF_INJECTED`) that says a program put them in. Apps can look at this mark and ignore those keys. Anti-cheat systems in games, some remote-control software, and some virtual machine software may do this. kasane's output does not carry this mark.

### Different remaps for each keyboard

A hook cannot tell which keyboard the input came from. kasane attaches its driver to each keyboard, so each keyboard can have different settings.

- Change only the built-in keyboard of a laptop, and leave an external keyboard as it is
- Turn every key of a numeric keypad or a macro pad into a shortcut
- Stop the other keyboards while you use a specific keyboard ("Priority keyboard" in [13. Settings Dialog](13-settings.html#priority))

You can also use the same settings on several keyboards ("Sharing scope" in [13. Settings Dialog](13-settings.html#scope)).

### Keys that are hard to handle with a hook

Seen through a hook, the right Shift appears as an extended key and is hard to tell apart from the left one, and keys such as Hankaku/Zenkaku, Katakana/Hiragana, and Eisu may not deliver their release, so they look as if they are held down. kasane's "Input check" in calibration also uses a hook when it is not running as administrator, and we have seen these problems on real hardware with it ([6. Calibration](06-calibration.html)).

So if you make these keys work only while held (as modifiers or layer keys), a hook-based tool is unreliable. kasane receives the press and release of each scan code as they are, so an assignment such as "layer 1 while Muhenkan is held" (Layer-Tap in [8. Assigning Keys](08-key-assign.html#mod-tap)) works reliably.

### What kasane cannot do either

- On many keyboards, the Fn key is handled inside the keyboard (on a laptop, by its embedded controller) and never reaches Windows. kasane cannot change it either.
- BIOS and UEFI setup screens, and the BitLocker PIN entry before startup, come before Windows starts, so the driver is not running yet. Remapping does not work there.

<a id="faq-data-folder"></a>
## What are the folders starting with `_` in the settings folder?

In the settings folder (by default `%LOCALAPPDATA%\applet\kasane`), `_config`, `_keyboards`, `_state`, `_logs`, `_recovery`, `_pending`, `_exports` and `_imports` are folders kasane creates to keep things apart by purpose. Their names start with `_` so you can tell them from the per-keyboard folders (named with 8 hexadecimal digits). If they are missing, they are created automatically at installation and whenever the editor and the tray start. What each one holds, and whether it needs to be backed up, is in the table in [15. Backup and Migration](15-backup-migrate.html#data-folder).

### There have always been `tray.json` and `*.kbd` files directly in the settings folder

App files such as `tray.json` are moved automatically to `_config\` and so on the first time this version starts. kasane does not move the `*.kbd`, `*.nodoka`, `*.kasane.json` and other files you exported yourself. Feel free to move them under `_exports\`.

### I went back to an older version of kasane and my settings are gone

Older versions cannot read the files in the new locations. Before going back, export **Everything** in this version, then import it in the older one ([15. Backup and Migration](15-backup-migrate.html#data-folder)).
