kasane - Installation Guide 1.04 2026-12-28 Applet LLC
==============================================================

This package installs a key remapping tool named kasane. The installer
installs "kbdlayer.sys", a Windows kernel-mode keyboard class filter driver,
and the settings tool. The driver itself emulates what keyboard layers can do
(layer switching, Mod-Tap, Layer-Tap, and so on). Remapping works with the
device driver alone, but IME state detection is handled by a resident app in
the taskbar notification area (the tray), which lets layers change while the
IME is on.

kasane's device identification is forked from kbdaddid.sys and keeps its
per-device identification mechanism as it is. A layer keymap can be applied to
one specific keyboard even when several keyboards are connected at once
(except with the Free edition).

The features become available according to the license key you enter in
License Manager. There are four kinds of keys, and all of them work with kasane
installed by this installer.
- Free: the same features as the other editions, but all keyboards use the same
  settings (you can't use different settings for each keyboard). The license is
  checked at startup and about once every 24 hours.
- Trial: all features for 6 days.
- Subscription: all features. The license is checked at startup and about once
  every 24 hours.
- Pro (one-time purchase): all features. Checked only at activation; no expiry.

You can get a license key from these pages.
- Free:          https://applet.gumroad.com/l/izijw
- Trial:         https://applet.gumroad.com/l/nbmmf
- Subscription:  https://applet.gumroad.com/l/crijiq
- Pro:           https://applet.gumroad.com/l/icbqj


Requirements
------------
- Windows 11 25H2 (x64 or ARM64)
- Administrator privileges for installation
- An internet connection. At activation, and for Subscription and Free about
  once every 24 hours, the license management service connects to the license
  server (operated by Applet LLC) to check whether your license is valid. Your
  license key and a computer identifier are sent; the server neither stores nor
  logs them. It uses the last successful check, so the feature keeps working
  for up to 7 days even without a network connection. Pro does not connect
  after activation.
  It connects to https://kasane-license.applet-llc.workers.dev (HTTPS, port 443).
  If a corporate network or security software blocks it, activation fails.


Installation
------------

Note: Upgrading from Pro 1.02 or earlier (installing over it) is stopped by a
check in the installer and fails. Export your settings, uninstall, and then
install this version. You can restore the settings with Import afterwards.
See also the following URL.
https://appletllc.com/web/kasane-doc/en/01-install.html#upgrade-from-pro

1. Run "Install-kasane.exe".

2. Follow the instructions of the setup wizard. The keyboard driver, the
   license management service (kasaneLicenseSvc), the license management tool,
   and the apps are installed.
   The installation folder is fixed to C:\Program Files\applet\kasane.

3. Settings folder (optional)
   You can specify where settings files (per-keyboard settings, tray settings,
   logs) are stored with the environment variable KASANE.
   If left empty, they are stored in each user's %LOCALAPPDATA%\applet\kasane.
   The specified folder is created if it does not exist.

4. Import a settings file (optional; off by default)
   A settings file (*.kasane.json) exported from kasane is applied to the
   driver during installation.

5. A system restart is required to complete the installation.

6. After the restart, "kasane License Manager" starts automatically. Enter the
   license key you purchased (or obtained) on Gumroad to activate it.
   To switch to another key later (for example, from Free to Subscription or
   Pro), press "Use another key" in License Manager.

7. Restart once more, or reconnect your keyboard, and the feature becomes
   usable.


Tray icon
---------
After you sign in, the kasane icon appears in the notification area of the
taskbar (inside the "^" flyout when hidden).
- Left click: opens the kasane editor.
- Right click: a menu with "Settings/Editor", "Pause", "Layers", "License",
  "Help", "About", and "Exit".
  "Pause" temporarily stops the remapping on all keyboards. Press it again to
  resume.
- If you use NICOLA (thumb-shift input), NICOLA is switched on automatically
  when the IME is enabled. You can turn this on and off at the bottom of
  kasane's "Settings..." > "IME link" tab.
- Helper actions: a key can launch a program, type text, operate the mouse,
  switch layers, and more. Create them from "Helper actions" in kasane's
  "Assign key" window (the tray must be running). Actions triggered by keys
  such as F13-F24 are under "Settings..." > "Helper actions" tab.
- Per-app layers: switch layers, or stop the remapping, depending on the
  foreground app. This is under "Settings..." > "Per-app layers" tab.
- Export / import: in kasane, "Export / Import..." saves your settings to a
  file (*.kasane.json) and loads them back. You can
  move settings to another keyboard or another PC. A nodoka settings file can
  also be converted and imported.

Without a valid license (for example, after the subscription ends or the trial
expires), the layer remapping feature stops working. Basic keyboard input keeps
working as it is.


Help
----
The kasane help opens from the "Help" button (F1 key) in the editor and from
"Help" in the tray menu. It is in the manual folder of the installation folder.
The help is available in English and Japanese, and opens in the display
language you chose (Settings... > General > Display language).


Files in this package
---------------------
- Install-kasane.exe
  The installer launcher.

- KasaneSetup-en-US.msi
- KasaneSetup-ja-JP.msi
  The launcher automatically selects and runs the right one.

- License.en-US.txt
- License.ja-JP.txt
- License.en-US.rtf
- License.ja-JP.rtf
  The license agreement covering your subscription.
  The .txt files have the same content as the .rtf files, in plain text (UTF-8).

- README.en-US.txt
- README.ja-JP.txt
  This README.

- THIRD-PARTY-NOTICES.txt
- third-party folder
  The list of third-party software included in kasane
  (THIRD-PARTY-NOTICES.txt) and the full text of each license (the
  third-party folder).

The license agreements (License.*.txt and License.*.rtf), the README, THIRD-PARTY-NOTICES.txt,
and the third-party folder are also placed directly in the installation folder
(C:\Program Files\applet\kasane).


Uninstallation
--------------
1. First open kasane and press "OFF". The keyboard remapping is disabled.
2. Remove "kasane" from "Installed apps" in Windows Settings
   (administrator rights are required).
3. Restart your PC. The driver is in use by your keyboard, so its removal
   completes at the restart. Until then the driver may keep running (if you
   pressed OFF in step 1, no key assignments take effect).

What is removed:
- The program (C:\Program Files\applet\kasane) and its Start menu entries
- The license management service (kasaneLicenseSvc)
- The driver (kbdlayer) and the settings stored in the driver (keymaps,
  macros, combos, timing, NICOLA, the emergency release key combination, and
  so on)

What is kept:
  So that a reinstall picks them up again, the following are kept.
- %ProgramData%\kbdlayer-license ... your license key and logs. After a
  reinstall the license is re-verified automatically with this license key, so
  you do not need to activate again.
- The files in the %LOCALAPPDATA%\applet\kasane folder, or in the folder
  specified by the KASANE environment variable.

To remove everything, delete these folders by hand after uninstalling and
restarting.

Installing a newer version over an existing one (without uninstalling) keeps
the driver settings and the license. You do not need to uninstall first.
However, you cannot install over Pro 1.02 or earlier (see the note in
"Installation").


Support / Purchase
------------------
You can check your purchased license key, manage your subscription, and
re-download the zip file from your Gumroad library at any time.


License
-------
kasane is licensed for use on a single PC only.
Transferring or reselling the files or the license key is not permitted.
See License.ja-JP.txt / License.en-US.txt for details.

kasane contains parts derived from the following third-party software and data.
- nodoka4 (のどか): Eclipse Public License 2.0
- 窓使いの憂鬱 (mayu) / YAMY: BSD-3-Clause (via nodoka4)
- Microsoft .NET (runtime and libraries): MIT License
- Layout data (keyboard diagrams): Keyboard Layout Editor and others
- WiX Toolset 3.14 (installer): Microsoft Reciprocal License (MS-RL)
- 天狼 (sirius): MIT License
The full text of each license is in THIRD-PARTY-NOTICES.txt and the
third-party folder.


Release History
---------------
2026-12-28 1.04
Overview
  - Key overrides can now match the physical key you press, and more actions
    can be assigned to keys.
  - The icons have a new design.
  - We took on exporting and importing settings files for other key remapping
    apps, keyboard layout apps, and QMK.
  - Debounce can now be set for each key on a keyboard.
  - Tap dance can now change layers depending on how many times you tap.
  - Text macros turn the text you want to type into key presses for you.
  - We also improved accessibility, brought in the fixes from nodoka 4.35,
    and extended per-app layers.

New features and changes
 Before you update
  - Some of the new features need the 1.04 driver. Restart Windows after
    installing. If the editor is open, close it before you install.
  - The settings folder is now organized into folders such as _config and
    _keyboards. Settings from an earlier version are moved automatically the
    first time you start this version. Version 1.03 and earlier cannot read the
    new locations, so export with "Everything" before you go back (see chapter
    15 of the help).

 Key assignments
  - Added Debounce. Register a key that types twice because its switch is worn,
    and the driver drops presses that come too soon. Also available in
    KeymapTool (--set-debounce, --get-debounce).
  - Key overrides can now match the physical key you press. Even when two keys
    output the same key, each can have its own override.
  - Added two setup examples (samples\locale) for typing what is printed on the
    keycaps when the keyboard does not match the Windows input language.
  - Each box of a tap dance can now hold a layer operation (TO, TG, DF, OSL).
  - Added text macros. Write the text you want to type, and it is turned into
    keys for the output layout (JIS, US, and others) when you apply.
  - Mark mode (MARK) can now turn on a layer while the mark is active.
  - Macros now wait between steps (15 ms by default), because some apps, such as
    Notepad in Windows 11, drop characters when keys arrive with no gap. You can
    change the interval on the Timing tab of the Settings dialog or with
    KeymapTool (--set-config).
  - OSL is no longer released when you press only a modifier key such as Ctrl
    or Shift.
  - kasane now warns you, when you set up a key and when you apply, about
    assignments that make Windows reserved key operations (such as
    Ctrl+Alt+Del) unusable.

 Kana layouts
  - Kana layouts other than NICOLA are now supported. Layouts that use
    simultaneous presses of character keys, or prefix keys, can be imported
    from DvorakJ layout files.
  - Added the "Kana layout" tab to the Settings dialog. The NICOLA settings
    moved there from the "IME link" tab.
  - KeymapTool: added --set-kana, --get-kana, and --clear-kana.

 IME and per-app layers
  - Added a setting that restores the IME state (on/off and input mode) when
    you switch windows. You can remember it per window or carry over the last
    state (by default nothing is done).
  - Per-app layer rules have new conditions: the Windows input language,
    whether text is selected, and the class name of the focused control.

 Export and import
  - Added export and import of DvorakJ settings.
  - Added export to nodoka settings.
  - Added export and import of Kanata, Karabiner-Elements, and QMK
    (keymap.json) settings, and export of a set of QMK keymap.c files (all
    experimental implementations).
  - Reset can now target all keyboards, including keyboards that are not
    connected.

 Windows and operation
  - The editor, License Manager, the tray, and the installer can be used with
    the keyboard alone, and support screen readers and high contrast.
  - Added a setting that announces changes of the tray's state with an app
    notification (OFF by default).
  - The size of the keyboard view can be changed from 50% to 300%.
  - In the confirmations for reset, import, and similar operations, pressing
    Enter now goes back by default.
  - About now shows the versions of the editor, the tray, and the driver.
  - Changed the icon.

 Help
  - Added the FAQ chapter.
  - Added how to use kasane with the keyboard alone.
  - Added a reference for writing settings files (CONFIG-REFERENCE.md).

Bug fixes
  - On some Bluetooth LE keyboards, the hardware ID was empty and "Share across
    the same model" could not be used (Issue #7).
  - After you changed the sharing scope, the first reconnection of the keyboard
    or restart of Windows turned remapping OFF and reset the timing settings to
    their defaults.
  - When you released Ctrl after a key override or a helper action sequence,
    software that starts on a double press of Ctrl could react (Issue #9). The
    wait before a released modifier is pressed again can be changed in "Timing"
    of the Settings dialog.
  - The key inserted for key overrides and helper actions that use Alt or Win
    could collide with other shortcuts (Issue #10).
  - OSL was not released by a tap of MT or LT, or by the output of a tap dance.
  - When a keyboard was unplugged while the screen was locked and plugged in
    again after unlocking, its remapping stayed OFF.
  - When the screen was locked, the state of keys used for calibration or
    triggers could be left over.
  - When kasane was installed with the editor open, a later restart of Windows
    could be blocked.
  - Importing with "Add" did not import the NICOLA layout.
  - The help links in the README opened pages without images (Issue #8). They
    now open the published help.

2026-12-04 1.03
New features and changes
 License and installation
  - Added the Free edition. In the Free edition, keyboards cannot be told
    apart, but every other feature works, so it can be used as an ordinary key
    remapping tool. The i8042prt settings can be changed.
  - The Subscription and Pro editions now use the same binaries. In License
    Manager, you can switch the license by entering another license key (Free,
    Trial, Subscription, or Pro).
  - License Manager and About show the edition of the current license. License
    Manager can be started from About.
  - KeymapTool: added --license-status (license state and edition).
  - The installer's product name is now "kasane" (the words "Pro" and
    "Subscription" were removed). The distributed zip is named kasane_1.03.zip.
  - Revised the license agreement to match the four kinds of license keys.
  - Pro no longer checks its license again every 24 hours.
  - Because the Free edition was added, keyboards now need to keep their
    sharing scope when you move to a paid edition, so the editor records the
    sharing scope when it starts and when you apply.
  - Upgrading from Pro 1.02 or earlier requires uninstalling first. Added the
    steps to chapter 1 of the help.

 Priority keyboard
  - Added the priority keyboard settings. Input can be stopped from keyboards
    other than the priority keyboard in use, and from keyboards that are not
    registered. The built-in keyboard can also be stopped only while an
    external keyboard is in use. It can be turned on and off with a helper
    action, and set from KeymapTool (--priority-status, --priority-set, and
    others).

 Shared settings and the main keyboard
  - Settings shared with "Share across all keyboards" or "Share across the same
    model" are now made on one keyboard, the main keyboard (Issue #5). When you
    select a keyboard other than the main one, the main keyboard's settings are
    shown read-only. You can move the main keyboard with "Make this the main
    keyboard".
  - Apply and OFF in the editor reach all connected keyboards in the same
    scope. When you change the sharing scope, the main keyboard's settings of
    the new scope are applied right away.
  - The Sharing scope tab of the Settings dialog now has a list of the
    connected keyboards and their sharing scope.
  - The editor now opens with the keyboard you selected last time (before, with
    the first keyboard in the list).

 Text input and IME operations
  - Text input can now output the date and time ({date} {time} {now:format}
    {ampm}).
  - Added the "Typing speed" tab. You can set the interval per character,
    jitter, the wait before switching the IME, and overrides per layer.
  - The default interval per character for text input is now 30 ms. After
    typing, kasane waits once for "Wait before IME operations" (20 ms by
    default) before turning the IME back.
  - The way keys are sent to the IME can be chosen (Automatic, Through the
    driver, or SendInput). The IME can also be left off after text input.

 Key override extensions
  - Key overrides now have "Active layers". An override can work only while a
    layer you chose is on (the editor, layers= in KeymapTool, and exchange
    files) (Issue #4).
  - Nodoka import: assignments with a modifier held, inside window and &Prefix
    keymaps, are now converted to key overrides with active layers.
  - Emacs-style setup example: added a version for switching Excel sheets
    (emacs-excel.kasane.json).

 Choosing the first layer on import
  - When you import a per-keyboard settings file, you can choose the first
    layer to import into. Settings can be added while your existing layers are
    kept.

 Help
  - Added where to ask (the kasane-MCP server, GitHub Issues, and email) and a
    note about the keyboard layout setting tool "Mana".
  - Added "In this chapter" (a list of links to the subheadings) at the top of
    each chapter. Added a print layout.
  - Updated the screenshots for the 1.03 screens.

Bug fixes
  - When an exchange file was imported with "Append", the MACRO and HLP numbers
    in the replacement of a key override were not renumbered.
  - In English, the Ro key (KC_RO) showed "Ro" instead of "_" (Issue #3).
  - Editor: some keys with a key override that has active layers did not get
    the "R" mark.
  - In shared settings, selecting a keyboard other than the main one and
    applying replaced the shared settings with that keyboard's old contents
    (Issue #5).
  - When applying, old macros and key overrides left in the saved settings were
    not cleared, so the screen and the actual behavior disagreed.
  - "Press to identify" could not recognize a keyboard when you reopened it right
    after closing it.
  - When the tray turned remapping OFF temporarily (for example for a per-app
    layer rule), other keyboards sharing the settings stayed OFF.
  - Fixed a wrong description in TUTORIAL-CLI.md of the response of --list when
    the license is not valid (Issue #6).

2026-11-17 1.02
New features
  - Installer: added a "Browse..." button to the settings folder page (when the
    box already holds a path, or the KASANE environment variable is already
    set, the dialog opens with that folder selected)
  - Added the English version of the help (it opens when the display language
    is English)
  - Added plain-text versions of the license agreement (License.ja-JP.txt,
    License.en-US.txt)
  - Emacs-style setup example: added C-q (send the next key as it is)
  - Bundled the layout of the ThinkPad Japanese keyboard (THINKPAD_JP)

Improvements
  - Tray menu: "Settings" is now "Settings/Editor"
  - Editor: the buttons at the bottom are now in the order "Assignment list..."
    then "Settings..."
  - The KC_RO key (Ro) is now shown as "_" instead of the kana "ろ" on key
    caps in the Japanese display
  - The installer (Install-kasane.exe) can no longer be started twice at once
  - The source license was inconsistent, so the source headers are now unified
    to Apache-2.0
  - License Manager, the license service, the installer, and the other
    programs now carry version 1.02

Bug fixes
  - After a key override with Alt or Win as its condition, a lone Alt press
    could reach the app and make the menu bar react in Notepad and similar
    apps (Issue #2). The driver now inserts a Ctrl tap right after it puts the
    released Alt or Win back

2026-11-10 1.01
New features
  - Import of settings files that enable Emacs-style operation; mark mode (MARK)
    and the KillLine (C-k) helper action
  - Increased the number of key overrides from 32 to 128
  - Helper actions: added a choice of how the IME is turned on/off, and
    names for triggers
  - Added a button that lists the assigned settings, and --dump-text for the CLI

Improvements
  - When you assign a key, its current setting is now filled in beforehand
  - Macros, combos, tap dances, key overrides: added delete, duplicate, and
    reorder
  - Removed explanatory text from the dialogs; added help buttons and status
    indicators
  - Moved the license management server to another server. Stated what is sent
    and that it is not stored

Bug fixes
  - Macros: modifier keys that were physically held were released after the
    macro ran

2026-11-01 1.00  Initial release.


Vendor / Developer
------------------
Applet LLC
https://appletllc.com/ appletllc@gmail.com
