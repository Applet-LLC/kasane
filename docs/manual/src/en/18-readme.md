# 18. README and Background

The kasane README is directly under the installation folder. It explains how to use the installer, the system requirements, and the installation steps. When you click a link, it opens in the Windows default app (such as Notepad).

| File | Contents |
|---|---|
| [README.en-US.txt](../../README.en-US.txt) | The README in English |
| [README.ja-JP.txt](../../README.ja-JP.txt) | The README in Japanese |

The installation steps are also in [1. Installation](01-install.html) of this help, with screenshots.

<a id="history"></a>
## Version history

### 2026-12-04 1.03

New features and changes

#### License and installation

- Added the Free edition. Keyboards cannot be told apart, but every other feature works, so it can be used as an ordinary key remapping tool. The i8042prt settings are supported too.
- The Subscription and Pro editions now use the same binaries. In License Manager, you can switch the license by entering another license key (Free, Trial, Subscription, or Pro).
- License Manager and About show the edition of the current license. License Manager can be started from About.
- KeymapTool: added `--license-status` (license state and edition).
- The installer's product name is now "kasane" (the word "Subscription" was removed). The distributed zip is named `kasane.zip`.
- Revised the license agreement to match the four kinds of license keys.
- Pro no longer checks its license again every 24 hours.
- So that keyboards keep their sharing scope when you move from the Free edition to a paid edition, the editor now records the sharing scope when it starts and when you apply.
- Upgrading from Pro 1.02 or earlier requires uninstalling first. Added the steps to chapter 1 of the help.
- In the Free edition, importing a settings file exported with a paid edition now explains that the sharing scope is not imported (it used to show "Access is denied").

#### Priority keyboard

- Added the priority keyboard settings. Input can be stopped from keyboards other than the priority keyboard in use, and from keyboards that are not registered. The built-in keyboard can also be stopped only while an external keyboard is in use. It can be turned on and off with a helper action, and set from KeymapTool (`--priority-status`, `--priority-set`, and others).

#### Shared settings and the main keyboard

- Settings shared with "Share across all keyboards" or "Share across the same model" are now made on one keyboard, the main keyboard (Issue #5). When you select a keyboard other than the main one, the main keyboard's settings are shown read-only. You can move the main keyboard with "Make this the main keyboard".
- Apply and OFF in the editor now reach all connected keyboards in the same scope (before, only apply in the Free edition did). When you change the sharing scope, the main keyboard's settings of the new scope are applied right away.
- The Sharing scope tab of the Settings dialog now has a list of the connected keyboards and their sharing scope.
- The editor now opens with the keyboard you selected last time (before, with the first keyboard in the list).

#### Text input and IME operations

- Text input can now output the date and time (`{date}` `{time}` `{now:format}` `{ampm}`).
- Added the "Typing speed" tab. You can set the interval per character, jitter, the wait before switching the IME, and overrides per layer.
- The default interval per character for text input is now 30 ms. After typing, kasane waits once for "Wait before IME operations" (20 ms by default) before turning the IME back.
- The way keys are sent to the IME can be chosen (Automatic, Through the driver, or SendInput). The IME can also be left off after text input.

#### Key override extensions

- Key overrides now have "Active layers". An override can work only while a layer you chose is on (the editor, `layers=` in KeymapTool, and exchange files) (Issue #4).
- Nodoka import: assignments with a modifier held, inside window and `&Prefix` keymaps, are now converted to key overrides with active layers.
- Emacs-style setup example: added a version for switching Excel sheets (`emacs-excel.kasane.json`).

#### Choosing the first layer on import

- When you import a per-keyboard settings file, you can choose the first layer to import into. Settings can be added while your existing layers are kept.

#### Help

- Added where to ask (the kasane-MCP server, GitHub Issues, and email) and a note about the keyboard layout setting tool "Mana".
- Added "In this chapter" (a list of links to the subheadings) at the top of each chapter. Added a print layout.
- Retook the screenshots for the 1.03 screens.

Bug fixes

- When an exchange file was imported with "Append", the MACRO and HLP numbers in the replacement of a key override were not renumbered.
- In English, the Ro key (`KC_RO`) showed "Ro" instead of "_" (Issue #3).
- Editor: some keys with a key override that has active layers did not get the "R" mark.
- In shared settings, selecting a keyboard other than the main one and applying replaced the shared settings with that keyboard's old contents (Issue #5).
- When applying, old macros and key overrides left in the saved settings were not cleared, so the screen and the actual behavior disagreed.
- "Press to identify" could not recognize a keyboard when you reopened it right after closing it.
- When the tray turned remapping OFF temporarily (for example for a per-app layer rule), other keyboards sharing the settings stayed OFF.
- Fixed a wrong description in `TUTORIAL-CLI.md` of the response of `--list` when the license is not valid (Issue #6).

### 2026-11-17 1.02

New features

- Installer: added a "Browse..." button to the settings folder page (when the box already holds a path, or the KASANE environment variable is already set, the dialog opens with that folder selected)
- Added the English version of the help (it opens when the display language is English)
- Added plain-text versions of the license agreement (License.ja-JP.txt, License.en-US.txt)
- Emacs-style setup example: added C-q (send the next key as it is)
- Bundled the layout of the ThinkPad Japanese keyboard (THINKPAD_JP)

Improvements

- Tray menu: "Settings" is now "Settings/Editor"
- Editor: the buttons at the bottom are now in the order "Assignment list..." then "Settings..."
- The KC_RO key (Ro) is now shown as "_" instead of the kana "ろ" on key caps in the Japanese display
- The installer (Install-kasane.exe) can no longer be started twice at once
- The source license was inconsistent, so the source headers are now unified to Apache-2.0
- License Manager, the license service, the installer, and the other programs now carry version 1.02

Bug fixes

- After a key override with Alt or Win as its condition, a lone Alt press could reach the app and make the menu bar react in Notepad and similar apps (Issue #2). The driver now inserts a Ctrl tap right after it puts the released Alt or Win back

### 2026-11-10 1.01

New features

- Support for Emacs-style operation: importing a settings file for it, mark mode (MARK), and KillLine (C-k)
- The number of key overrides raised from 32 to 128
- Helper actions: a choice of how to turn the IME on and off, and unique names for triggers
- A button that lists the assigned settings, and `--dump-text` added to the CLI

Improvements

- When you assign a key, that key's information is now filled in beforehand
- Delete, duplicate, and reorder added to macros, combos, tap dances, and key overrides
- Wording removed from dialogs, and a help button and status indicators added
- The license management server moved to another server. What is sent, and that it is not stored, are now stated clearly

Bug fixes

- Fixed a bug in macros where a modifier key that was physically held was released after the macro ran

### 2026-11-01 1.00

First release.
