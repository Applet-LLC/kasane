# 13. Settings Dialog

Press **Settings...** at the bottom of the editor window to open the settings dialog, which has tabs.

![The settings dialog](../img/ja/settings-general.png)

| Tab | Contents | Chapter that explains it |
|---|---|---|
| General | Linking with the tray, showing the layer number, color mode, display language | This chapter |
| Features | Turning macros, combos, tap dances, and key overrides ON and OFF | This chapter |
| Timing | The detection times for hold, simultaneous press, and consecutive taps | This chapter |
| IME link | Switching layers to match the IME | [10. IME Linking and Kana Layouts](10-ime-nicola.html) |
| Kana layout | Thumb-shift (NICOLA) and kana layouts imported from DvorakJ | [10. IME Linking and Kana Layouts](10-ime-nicola.html#kana-layout) |
| Helper actions | Launching programs and the like with a key | [11. Helper Actions and Per-App Layers](11-helper-apprules.html) |
| Per-app layers | Switching layers to match the foreground app | [11. Helper Actions and Per-App Layers](11-helper-apprules.html) |
| Typing speed | The gap, jitter, and wait before IME operations when helper actions type text | [11. Helper Actions and Per-App Layers](11-helper-apprules.html#helper-text-speed) |
| Emergency release | The emergency-release key combination | [7. Emergency Release](07-emergency.html) |
| Priority keyboard | While a certain keyboard is in use, stop the other keyboards | This chapter |
| Sharing scope | The unit in which the driver stores settings | This chapter |
| Data folder | The settings folder, restoring pre-import settings | This chapter |
| i8042prt | The layout of PS/2 keyboards | This chapter |
| Desktop | How desktop icons are shown | This chapter |
| About | The versions of the editor, the tray, and the driver, and the license edition | This chapter |

Close the dialog with **OK** and **Cancel** at the bottom. The moment when a setting takes effect differs by tab.

| Tab | When it takes effect |
|---|---|
| General, Desktop | Saved with **OK**. The tray reads it again within a few seconds |
| Features, Timing, Kana layout | When you press **Apply to keyboard (ON)** in the editor after **OK** |
| Helper actions, Per-app layers, Typing speed | Saved with **OK**. The tray reads it again within a few seconds |
| Emergency release | When you move to another tab, or press **OK** (only when started as administrator) |
| Priority keyboard | When you press **Save** in the tab, or when you press **OK** (only when started as administrator) |
| Sharing scope | When you press the button in the tab (unrelated to **OK** and **Cancel**) |
| i8042prt | When you press **Save** in the tab (unrelated to **OK** and **Cancel**) |

<a id="general"></a>
## General

![General](../img/ja/settings-general.png)

### Tray

- **Remap only while the tray is running**: when ON, remapping goes OFF when the tray exits, on sign-out, on shutdown, and when the screen is locked, and goes back ON when the tray starts and when the screen is unlocked (ON by default). For details, see [4. Tray](04-tray.html).
- **Show the layer number on the tray icon**: the number of the current layer is shown at the lower right of the icon. It is not shown when only the base layer is active. It hides most of the icon, so clear the check if you do not want it.
- **Notify state changes with an app notification**: also announces a layer change, pausing, resuming, and so on with an app notification (OFF by default). What is announced, and what is shown whatever this setting is, are written in [State notifications](#notify-app) below.

<a id="notify-app"></a>
### State notifications (app notifications and screen readers)

**Notify state changes with an app notification** makes the tray also announce a change of its state with an app notification (a Windows notification that appears at the lower right of the screen) (OFF by default).

An app notification is different from the tooltip that appears when you hold the mouse over the tray icon (the display of the state). The tooltip appears whatever this setting is ([4. Tray](04-tray.html)).

**State changes announced with an app notification** (only while this setting is ON)

- When the layer changes ("Switched to layer 1"), and when it goes back to the base layer
- When remapping is paused, and when it is resumed
- When the tray connects to the driver, and when it can no longer connect
- When no keyboards are being remapped any more (remapping stopped, for example by an emergency release)

The first state right after the tray starts is not announced.

**What is shown with an app notification whatever this setting is**

- When the editor, License Manager, or the help could not be opened
- When the settings folder cannot be written to (when the tray starts). Click the app notification to fix the permissions
- The result of fixing the permissions of the settings folder (it is now writable, or it could not be fixed)
- When pausing or resuming failed
- When the priority keyboard is switched by a helper action (turned on, turned off, or could not be done)

Failures, and things you need to act on again, would be a problem to miss, so they are shown even if you turn this setting OFF.

**Notifications to a screen reader (such as Narrator)** convey every one of the state changes above, and everything shown whatever this setting is, regardless of this setting. Clearing the check does not stop the reading. Narrator does not read the contents of an app notification by itself, so kasane sends the same wording to the screen reader as well. Failures are always read out. If you do not use a screen reader, you do not need to think about this.

App notifications may not appear depending on the Windows notification settings (Focus, and per-app notifications).

### Keyboard view

With **Display size**, you can choose the size of the keyboard diagram from 50% to 300%, in steps of 10% (100% by default). The same size is used for the key map in the main window, the keyboard diagram in key assignment, and the keyboard diagram in calibration. When you save with **OK**, it also applies at once to the main window that is open.

A size you change in the main window with Ctrl+Plus, Ctrl+Minus, Ctrl+0, or Ctrl+mouse wheel is kept here too. The next time you start, it starts at the same size. If you use "Text size" in Windows, this size is multiplied by that scale.

### Colors

With **Color mode**, you can choose **Light (default)** or **Dark**. When you save with **OK**, it applies to every window, both those already open and those you open from now on: the main window, settings, every editing window, key assignment, and so on. The title bar also becomes dark.

![Dark mode](../img/ja/settings-dark.png)

- It also applies to the tray (the right-click menu and About) and to License Manager. The tray reads it each time you open a menu or dialog. License Manager reads it each time it starts. After you change the setting, it changes from the next time you open them. Reopen a License Manager that is already open.
- It does not follow the Windows mode setting. What you choose here takes priority.
- The colors of confirmation screens that Windows shows (messages, file selection screens) do not change.

### Display language

With **Language**, you choose the display language of kasane and the tray from **Auto (default)**, **Japanese**, and **English**. Auto follows the Windows display language. The change takes effect after kasane and the tray are restarted. When you save, a confirmation recommends restarting kasane. The tray restarts automatically after a few seconds.

The help also follows this language. When you choose English, the English help opens.

![The confirmation after changing the display language](../img/ja/settings-language-restart.png)

<a id="features"></a>
## Features

You can turn macros, combos, tap dances, and key overrides OFF if you do not use them. The screen also shows the keyboard's current values ("Macro ON / Combo ON / …").

![Features](../img/ja/settings-features.png)

- Keys of a feature you turned OFF do nothing. The keys that make up a combo work as ordinary keys.
- Even if you turn a feature OFF, its contents (such as macro definitions) are not deleted.
- Layers and key replacement, Mod-Tap and Layer-Tap, and keys with modifiers cannot be turned OFF. They are always available.
- If you have never touched a check box, applying does not change the keyboard's settings. Values you changed with the command-line version (`--set-features`) remain as they are.

<a id="timing"></a>
## Timing

You change the detection times for hold, simultaneous press, and consecutive taps, and similar settings.

![Timing](../img/ja/settings-timing.png)

| Item | Contents |
|---|---|
| TapTerm | For Mod-Tap and Layer-Tap, the time after which pressing longer counts as a hold (default 200) |
| ComboTerm | For combos, the upper limit of the interval between pressing the two keys (default 50) |
| TapDanceTerm | For tap dances, the tap interval and the time for detecting a hold (default 200) |
| Tap-hold mode | How Mod-Tap and Layer-Tap are detected. Three ways: **Hold when another key is pressed** (default), **Hold when another key is pressed and released**, and **Tap if released in time**. Tap dances always use the default mode |
| Quick Tap | A feature that repeats the key if you keep holding it right after a short press. Switch it ON and OFF with **Enable**. With a time of 0, it is the same as TapTerm |
| TT count | The number of taps needed to lock `TT(n)` (0 is the default of 5) |
| Re-press wait | How long to wait before pressing a modifier key again after Key Override or a helper sequence has released it (default 600). 0 means no wait: the key is pressed again at once |
| Macro interval | How long a macro waits after each key press and release (default 15). 0 means no wait. Needs the 1.04 driver or later |

The unit is milliseconds, and you enter an integer from 0 to 10000. With 0, the default value is used (there are two exceptions: the re-press wait takes an integer from 0 to 2000, the macro interval takes an integer from 0 to 50, and for both, 0 means no wait). The current values of the keyboard are also shown at the top of the screen. If Mod-Tap is unintentionally treated as a hold when you type fast, try the second or third mode.

<a id="priority"></a>
## Priority keyboard

While a certain keyboard is in use, input from the other keyboards is stopped. When you put an external keyboard on top of a laptop's built-in keyboard, this keeps keys of the built-in keyboard from being pressed and typing characters. You can also make sure that a keyboard you have not registered can't type even when it is plugged in (allowlist).

This is one setting for the whole driver. It works regardless of whether remapping is on or off, the license state, and whether the tray is running. Input from a stopped keyboard does not reach any app. The on-screen keyboard is never stopped.

| Method | What it does |
|---|---|
| Priority order | Of the registered keyboards, only the highest one in use can type. Other keyboards (including ones that are not registered) are stopped. If none of the registered keyboards is in use, every keyboard can type |
| Allowlist | Only registered keyboards can type, always. A keyboard that is not registered can't type even when plugged in. If you check **Always allow the built-in keyboard**, the built-in keyboard can type too |
| Stop the built-in keyboard while an external one is in use | While at least one external keyboard is in use, the built-in keyboard is stopped. No registration is needed |
| Don't use | No keyboard is stopped. The registered keyboards are kept |

"In use" means a keyboard on which at least one key has been pressed since it was connected. A keyboard that is only connected, or a mouse or receiver that also has keyboard functions, does not stop the other keyboards. After you reconnect an external keyboard, the built-in keyboard can type until you press a key on the external keyboard once.

![Priority keyboard (opened as administrator)](../img/ja/settings-priority-admin.png)

![Priority keyboard (read-only mode)](../img/ja/settings-priority.png)

### How to set it up

1. Choose a **Method**.
2. For priority order and allowlist, choose a keyboard in **Connected keyboards** and press **Register this keyboard** or **Register this model**. **Register this keyboard** means only that keyboard on that port. If you change the port, it is treated as another keyboard. **Register this model** means every keyboard of the same model.
3. For priority order, set the order of **Registered keyboards** with **Up** and **Down**. Higher comes first.
4. Check **Turn on** and press **Save**. It takes effect immediately.

Each row of **Connected keyboards** shows the current state (can type, stopped), and whether it is built-in, in use, and which number it is registered as. When one keyboard appears as several devices, they are shown on one row. If any one of those devices is registered, the whole keyboard is treated as registered. **Refresh list** gets the current state again.

When you are not an administrator, changes aren't possible because of read-only mode. Only turning it on and off can be done without being an administrator, with the helper action "Priority keyboard on/off" (except for an allowlist; see [11. Helper Actions and Per-App Layers](11-helper-apprules.html)).

### Notes on the allowlist

- A setting that would leave none of the keyboards connected now able to type is not saved.
- If you unplug the allowed keyboards, no keyboard may be able to type. In that case, use the on-screen keyboard, or connect an allowed keyboard again. The emergency release ([7. Emergency Release](07-emergency.html)) works only from an allowed keyboard.
- Keyboard IDs (VID, PID, device instance ID) can be imitated by a malicious device. This does not fully protect against BadUSB. It also does not stop input from anything other than keyboards (the on-screen keyboard or other apps).
- An allowlist can be turned on and off only in the settings started as administrator.

### Relation to the emergency release

When you press the emergency release combination, the priority keyboard is turned off together with remapping. The registered keyboards and the method are kept, so you can go back by checking **Turn on** in this tab and saving. With priority order and "Stop the built-in keyboard while an external one is in use", you can use the emergency release even from a keyboard that is stopped.

<a id="priority-export"></a>
### Export and import

The priority keyboard settings are included in the file when you export with the scope **Everything** and choose **Include recovery settings** ([14. Export and Import](14-import-export.html#export)). The IDs of the registered keyboards belong to that PC, so use the file to restore to the same PC.

When you import it, the method, the registered keyboards, and whether it is turned on are restored as they were. However, a setting with the allowlist turned on could leave no keyboard able to type the moment it is restored, so it is handled as follows.

| How it is imported | A setting with the allowlist turned on |
|---|---|
| Import in the editor | If no keyboard connected now would be allowed, it is not imported and an error is shown. The other items are imported |
| Import during installation ([1. Installation](01-install.html)) | It is written with the allowlist turned off. After installation, check which keyboards can type, then check **Turn on** in this tab and save |

In the editor, it is imported only when the editor is opened as administrator. If you import it on another PC, the keyboards registered for priority order do not match the keyboards of that PC, so no keyboard is stopped.

<a id="scope"></a>
## Sharing scope

A keyboard is treated as a different keyboard for each place it is connected (such as the USB port). The settings you made in the editor (`project.json`) and the tray settings are not carried over when you change ports (you can move them with export and import).

The sharing scope is the unit in which the driver stores settings. It is a setting for each keyboard, and the scope you choose here applies only to the one keyboard selected in the editor. "Share across all keyboards" means that this keyboard uses the setting shared across all keyboards. It does not change the sharing scope of the other keyboards.

![Sharing scope (opened as administrator)](../img/ja/settings-scope-admin.png)

When you are not an administrator, you are in read-only mode and **Change** cannot be pressed.

![Sharing scope (read-only mode)](../img/ja/settings-scope.png)

| Choice | Contents |
|---|---|
| Share across the same model (default) | For the same model, the same settings are used even if you change ports |
| This keyboard only | The settings apply only to the keyboard in this connector |
| Share across all keyboards | One setting is used for all keyboards |

Choose one and press **Change** to apply it. At the bottom of the screen, the current scope and the keyboard's identifiers (InstanceKey, ModelKey) are shown. In read-only mode, you cannot change it.

With a Free license, only "Share across all keyboards" can be chosen. The other two cannot be selected, and the screen shows why. When you press **Apply to keyboard** in the editor, all connected keyboards are set to "Share across all keyboards" and get the same settings. A keyboard you plug in later is also put in this scope automatically (see "Free edition" in [3. License Activation](03-license.html)). For a keyboard with no recorded sharing scope, the editor records "Share across all keyboards". That keyboard keeps working with the same settings after you switch to a Subscription or Pro key.

<a id="scope-list"></a>
### The list of connected keyboards

The list at the bottom of the screen shows the connected keyboards, divided into groups by sharing scope. Keyboards in the same group use one setting.

![The list of connected keyboards on the Sharing scope tab](../img/ja/settings-scope-list.png)

| Group | Keyboards in it |
|---|---|
| Share across all keyboards | All keyboards whose sharing scope is "Share across all keyboards" |
| Share across the same model (model xxxxxxxx) | The keyboards of that model among those whose sharing scope is "Share across the same model". One group per model |
| Share across the same model (the model could not be read, so each keyboard has its own settings) | Keyboards whose hardware ID could not be read and whose model is 0. They are not shared with another keyboard of the same model, and each has its own settings |
| This keyboard only | Keyboards whose sharing scope is "This keyboard only". Each has its own settings |

The square brackets on each row show these marks.

- main: the keyboard where the settings of that group are made ([Shared settings and the main keyboard](#scope-main)). There is none in the "This keyboard only" group.
- ON, OFF, no settings: the current state of that keyboard. Even among keyboards that share settings, only the keyboard you turned OFF may be OFF.
- selected now: the keyboard selected in the editor. The radio buttons above and **Change** apply to this keyboard.

When you hold the mouse over a row, the hardware ID, InstanceKey, and ModelKey are shown. The list is for viewing only. To change a sharing scope, select the keyboard in the editor and press **Change** above.

The list is reloaded when you open the tab and after you press **Change**. If you plug or unplug a keyboard while the dialog is open, press **Refresh list**. In the Free edition, all keyboards are listed in the "Share across all keyboards" group.

The two identifiers shown on the screen are 8-digit hexadecimal numbers, made from the keyboard's information as follows.

| Identifier | What it is calculated from | Properties |
|---|---|---|
| InstanceKey | The device instance ID (including the connection location) | Different for each keyboard, and it changes when you change the USB port. It is the same value as `DeviceId` and `UniqId`, and becomes the name of the `<UniqId>` folder in the settings folder |
| ModelKey | The first of the hardware IDs | The same value for the same model, and it does not change when you change ports. A different revision number (`REV_xxxx`) is treated as a different model |

Both are made from a 16-bit calculation result, so they occasionally match those of another keyboard.

- "Share across all keyboards" gives unintended assignments if you mix keyboards with different layouts (such as JIS and a numeric keypad). If a keyboard of a different model is connected, a confirmation appears.
- If the new scope has a main keyboard (see the next section), that keyboard's settings are applied to this keyboard right away. If it has none, you are asked whether to make this keyboard's settings the shared settings (the screen below). If you press **Use this keyboard's settings**, this keyboard becomes the main keyboard, and the same settings are also applied to the connected keyboards in the same scope.
- For a keyboard whose model (ModelKey) cannot be read (such as some Bluetooth keyboards), "Share across the same model" works as settings for this keyboard only.

![Confirmation after changing the sharing scope](../img/ja/scope-change-confirm.png)

<a id="scope-main"></a>
### Shared settings and the main keyboard

With "Share across all keyboards" and "Share across the same model", the keyboards in the same scope use one setting in the driver. Settings made on different keyboards are not merged. Whatever was applied last becomes the settings of every keyboard in that scope.

So you make shared settings on one keyboard. This keyboard is called the main keyboard. The main keyboard is the one where **Apply to keyboard** was last pressed for those shared settings.

When you select a keyboard other than the main one in the editor, a banner saying "These settings are shared with "(name of the main keyboard)"." appears at the top of the window, and the keyboard view shows the main keyboard's settings. On this keyboard, you cannot edit key assignments, layers, macros and so on, calibrate, import, apply, or turn it OFF.

![The window when a keyboard other than the main one is selected](../img/ja/editor-shared-banner.png)

- Press **Open "(name of the main keyboard)"** in the banner to switch to the main keyboard. It cannot be pressed when the main keyboard is not connected.
- Press **Make this the main keyboard** in the banner to copy the main keyboard's settings to this keyboard so you can change them here. Use it when you want to change the settings while the main keyboard is disconnected.
- In the Settings dialog, the **Features** and **Timing** tabs and the NICOLA settings cannot be changed either. The reason is shown above the tab. Per-keyboard settings such as the sharing scope and helper actions can still be changed.

![The Settings dialog opened on a keyboard other than the main one](../img/ja/settings-features-shared.png)

When you press **Apply to keyboard** on the main keyboard, the same settings are applied to all connected keyboards in the same scope. A keyboard that was not connected gets them the next time it is connected.

**OFF** also applies to all connected keyboards in the same scope, because the driver keeps ON and OFF as one value in the shared settings. To turn them back on, press **Apply to keyboard (ON)** on the main keyboard.

If you apply in a scope that has no main keyboard yet, you are asked whether to replace the settings of the other keyboards. If you press **Replace**, this keyboard becomes the main keyboard.

![Confirmation when applying](../img/ja/apply-replace-shared-confirm.png)

<a id="data-dir"></a>
## Data folder

This shows the folder where the settings files (the settings for each keyboard, the tray settings, and the logs) are stored, and the value of the environment variable `KASANE`.

![Data folder](../img/ja/settings-datadir-admin.png)

- If an absolute path is set in `KASANE`, that folder is used. If not, `%LOCALAPPDATA%\applet\kasane` is used.
- You change the value in "Settings folder" in the installer ([1. Installation](01-install.html)). After the change, restart, or sign out and sign in, as needed.
- The settings folder is divided into folders by purpose. **Folder structure** lists them and shows what needs to be backed up ([15. Backup and Migration](15-backup-migrate.html#data-folder)).
- With **Open folder**, you can open it in Explorer.

### Restore pre-import settings

Models whose settings were replaced by importing a settings file at installation are listed at the bottom of this tab. **Restore pre-import settings** swaps the kept settings with the current settings. Press it again to undo.

It writes the driver's registry, so it can be pressed only after you use **Restart as administrator**. It takes effect after you reconnect the keyboard (or after you restart the PC).

<a id="i8042"></a>
## i8042prt

The layout of a PS/2 (ACPI) keyboard can be specified only with values in the registry `HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\i8042prt\Parameters`. For HID keyboards, if these values remain, per-keyboard specification stops working.

Use this setting when the built-in keyboard of a laptop is a PS/2 (ACPI) keyboard and you also use an external keyboard. It is for when you want to use different keyboard layouts for the built-in and the external keyboards. When enabled, the specified layout is applied at PC startup, when the PS/2 (ACPI) keyboard is recognized. Try it when the layout of the PS/2 (ACPI) keyboard does not become JIS even if you set the keyboard layout to "Connected keyboard" in the Windows "Language & region" options.

If it is an external keyboard, not the built-in one, whose layout does not match the keycaps, check the layout setting of each keyboard with the keyboard layout setting tool "Mana" ([6. Calibration](06-calibration.html)).

![i8042prt (opened as administrator)](../img/ja/settings-i8042-admin.png)

When you are not an administrator, the input boxes and **Save** cannot be pressed.

![i8042prt (read-only mode)](../img/ja/settings-i8042.png)

When you enable **Reset the i8042prt values on connection**, every time a keyboard is connected (including at startup), the values are rewritten as follows.

- For a model that has a profile, the values you set are written (blank values are deleted).
- For a model that has no profile, `OverrideKeyboardType`, `OverrideKeyboardSubtype`, `OverrideKeyboardIdentifier`, `LayerDriver JPN`, and `LayerDriver KOR` are deleted, which restores the OS defaults.

When disabled (the default), nothing is done. When you select **Use the settings below for this keyboard**, the values below are used as the profile for the model of the selected keyboard. Choose from **Region/layout preset**, or enter **Type**, **Subtype**, `OverrideKeyboardIdentifier`, `LayerDriver JPN`, and `LayerDriver KOR` (the layout DLL name, for example `kbd106.dll`) by hand. When other models are registered, they appear in the list. While disabled, you cannot set a profile, but what was saved remains and is used when you enable it. This is a driver-wide setting, and it is saved immediately when you press **Save**. The rewriting is done from the next time a keyboard is connected (reconnecting, or restarting).

At the top of the screen, the `DeviceId` of the selected keyboard and the `ModelKey`, which represents its model, are shown. Profiles are stored per `ModelKey`, so they are shared by keyboards of the same model. For the two identifiers, see the earlier section "Sharing scope".

<a id="desktop"></a>
## Desktop

This changes how desktop icons are shown (Icons, Details, Small icons, List, Tiles). It has nothing to do with key remapping; it carries over a feature that was in the nodoka settings.

![Desktop](../img/ja/settings-desktop.png)

If you leave it at **Don't change (default)**, nothing is done. The view you choose is applied when you save with **OK** and when the tray starts. Depending on the OS and the state of the desktop, the view you chose may not be applied.

<a id="about"></a>
## About

The product name, the website, and the version and location of each of the editor, the tray, and the driver are shown, together with the license edition that is running now (Free, Trial, Subscription, or Pro). For Trial, the days left are shown too. If the license service cannot be reached, "could not check" is shown.

Press **Open License Manager** to open License Manager. There you can see the license state or enter another key ([3. License Activation](03-license.html)).

You can also open it from **About...** in the menu you get by pressing Shift+F10 on an empty part of the main window, and from **About** in the tray. From either place, the editor, the tray, and the driver are all listed. The driver version is that of the installed `kbdlayer.sys`. A component that cannot be found is shown as "not found". **Copy version info** copies all three at once.

![About](../img/ja/settings-about.png)
