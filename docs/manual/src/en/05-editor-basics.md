# 5. Editor Basics

kasane (the editor) is the app where you edit what each key on your keyboard does, and apply it to the keyboard. This chapter explains the parts of the main window, and the basic flow from swapping keys to checking that they work. The key assignment screen, and editing macros and the like, are explained in later chapters. The operations that do not use a mouse are collected in [Using the editor with only the keyboard](#keyboard-operation).

## Starting the editor

Left-click **kasane** in the `applet` folder of the Start menu. If you want to start with administrator rights from the beginning, right-click it and start with **Run as administrator**. You can also open it by left-clicking the tray icon.

If the keyboard you selected last time is connected, the editor opens with that keyboard. If it is not connected, the editor opens with the first keyboard in the list.

Applying to the keyboard, calibration (single keys and all keys), and identifying a keyboard need administrator rights. The driver restricts them so that an app with ordinary user rights cannot spy on your key input or slip key input in without your knowledge.

### Read-only mode

If you start normally, without administrator rights, a yellow bar appears at the top of the window and shows "Read-only mode". In this mode, the buttons for applying to the keyboard, calibration, and identifying a keyboard cannot be used (hold the mouse over the bar to see this explanation). You can still edit, export, and use OFF in read-only mode.

![The read-only mode bar](../img/ja/editor-readonly.png)

Press **Restart as administrator** on the bar to reopen with administrator rights. If a confirmation screen (UAC) appears, allow it. If there are unsaved settings, a confirmation dialog may appear. Go on with **OK** or **Cancel** as needed.

After it reopens, the bar is gone, and **Calibrate...**, **Press to identify...**, and **Apply to keyboard (ON)** can be pressed.

### The shared settings bar

If you select a keyboard other than the main one among keyboards whose sharing scope is "Share across all keyboards" or "Share across the same model", a bar saying "These settings are shared with "(name of the main keyboard)"." appears at the top of the window. The keyboard view shows the main keyboard's settings, and you cannot change the settings on this keyboard. Press **Open "(name of the main keyboard)"** on the bar to switch to the main keyboard, or press **Make this the main keyboard** (see "Shared settings and the main keyboard" in [13. Settings Dialog](13-settings.html#scope-main)).

![The shared settings bar](../img/ja/editor-shared-banner.png)

![The main window opened as administrator](../img/ja/editor-main-admin.png)

<a id="editor-parts"></a>
## The parts of the window

![The main window with numbers 1 to 6 overlaid. From top to bottom: 1 title bar, 2 keyboard row and layout, 3 layer row, 4 keyboard diagram, 5 buttons at the bottom, 6 status bar.](../img/ja/editor-main-labeled.png)

The numbers in the figure match the numbers in the table below.

| No. | Part | Contents |
|---|---|---|
| 1 | Title bar | The product name, the version, the selected keyboard, and the mark for unsaved changes (`*`) |
| 2 | Keyboard row and layout | Choose the keyboard to configure (**Rename...**, **Press to identify...**, **Refresh list**). On the right, choose the keyboard's layout (**Add from KLE...**) |
| 3 | Layer row | The list of layers. **+ Add**, **− Remove last** |
| 4 | Keyboard diagram | Click to change a key's assignment. Right-click for a menu |
| 5 | Buttons at the bottom | **Calibrate...**, **Helper...**, **Macros...**, **Combos...**, **Tap dances...**, **Key overrides...**, **Debounce...**, **Assignment list...**, **Settings...**, **Export / Import...**, **Legend**, **Help**, **Apply to keyboard (ON)**, **OFF** |
| 6 | Status bar | On the left, the status marks (driver state, not applied, read-only, editing); on the right, the result of an operation |

### Title bar

The product name, the version and the name of the selected keyboard are shown (for example, `kasane 1.04 - 55F70000 ThinkPad keyboard`). The keyboard name is the UniqId and the name you gave it (or the Windows display name). A `*` is added when there are unsaved changes. When you are viewing settings shared with another keyboard, that keyboard is also shown, as in `1A2B0000 External (shared with 55F70000 ThinkPad keyboard)`.

The same name is added to the title of the windows that change the keyboard's settings: Settings, Export / Import, key assignment, the macro and other editors, the kana layout, the assignment list, calibration, and so on (for example, `Settings - 55F70000 ThinkPad keyboard`). Even when the main window is hidden behind other windows, you can tell which keyboard you are changing. "This keyboard" in these windows means the keyboard with this name.

<a id="status-indicators"></a>
### The status marks in the status bar

At the left of the status bar at the very bottom of the window, marks made of a colored dot and a short word are lined up. Hold the mouse over one to see a detailed explanation. When "remapping happens even though it is OFF" or "I set it up but it has no effect", look here first.

![The status marks in the status bar](../img/ja/editor-statusbar.png)

| Mark | Color | Meaning |
|---|---|---|
| ON | Green | The settings are in the driver and remapping is working |
| OFF | Gray | The settings are kept, but remapping is stopped |
| No settings | Gray | The driver has no settings |
| Keyboard not connected | Gray | The selected keyboard is not connected right now (you can only edit) |
| Not connected | Red | Cannot connect to the driver (you can only edit and export) |
| Not applied | Orange | The changes on the screen have not been applied to the keyboard yet |
| Read-only | Orange | You are not running as administrator |
| Editing | Blue | A macro or combo editing screen, or the key assignment screen, is open. While it is open, you cannot switch keyboards or layouts, import, or add or remove layers |

To the right of the marks, the result of an operation is shown. The symbol at the start shows the kind. ℹ is information (it fades after a few seconds), ⚠ is a warning, and ✖ is an error. Warnings and errors stay until the next message appears.

When an input has a mistake, ✖ is put at the start of the sentence and the border of the key code box turns red. In editing screens such as macros, ⚠ is put on the row with the numbered mistake.

<a id="keyboard-operation"></a>
## Using the editor with only the keyboard

You can do everything in the editor without a mouse. The keys are the same when you use a screen reader.

### Keys in the main window

| Key | What happens |
|---|---|
| Tab / Shift+Tab | Moves to the next or previous control. The key map is passed with a single Tab |
| F6 / Shift+F6 | Moves between the areas (the keyboard and layout row, the layer list, the key map, and the row of buttons at the bottom), forward or backward |
| Arrow keys | Move between keys inside the key map. Home / End go to the edge of the row, and Ctrl+Home / Ctrl+End to the edge of the whole map. In the layer list, they choose the layer |
| Enter / Space | In the key map, opens the assign dialog for the selected key. On a button, presses it |
| Shift+F10 or the Menu key | Opens the right-click menu for where you are. In the key map it is the menu of that key, in the layer list the menu of the layer, and on an empty part of the window a menu that includes **About...** |
| Ctrl+PageUp / Ctrl+PageDown | Switches to the previous or next layer |
| Ctrl+S | Saves |
| Ctrl+Enter | Applies to the keyboard |
| Ctrl+Plus / Ctrl+Minus / Ctrl+0 | Zooms the key map in, out, or back to its normal size (Ctrl+mouse wheel works too. The size is remembered, and you can also choose it in Settings, General) |
| F1 | Opens the help for the current screen |

An underlined letter in a button (for example Settings(S)...) is an access key: hold Alt and press that letter.

### Keys in the screens you open

The following keys are common to the settings, key assignment, macro editing, and the other screens.

| Key | What happens |
|---|---|
| Tab / Shift+Tab | Moves to the next or previous control |
| Enter | Presses the default button (such as **OK**) |
| Esc | Closes the screen. Changes you have not saved are not applied |
| F1 | Opens the help for that screen (tab). It is the same as the **?** button at the lower left |

In the settings, you can also switch tabs with Ctrl+Tab and Ctrl+Shift+Tab. In a field that reads the next key you press, such as **Press to enter** in key assignment, Esc cancels.

In the confirmation screens for resetting assignments, initializing, deleting a layer, and replacing by an import, the default button is **Go back**. Pressing Enter or Esc goes back without changing anything. To go ahead, Tab to the button that carries it out and press Enter or Space.

### Keys for the tray icon

You can also operate the tray icon with only the keyboard. These are standard Windows operations, not something kasane built itself. The kasane tray is registered as an ordinary notification area icon, so it is reached the same way as the icons of other apps. Win+B does not jump straight to the kasane icon.

| Key | What happens |
|---|---|
| Windows key+B | Moves focus to the notification area. It starts on the first icon. From there, press Right Arrow or Left Arrow to reach the kasane icon. If it is hidden, press Enter on the first item, "Show hidden icons", to open it, and move inside |
| Enter | Does what a left click on the focused icon does. For kasane, the editor opens |
| Shift+F10 or the Menu key | Opens the tray menu. Choose with the arrow keys and press Enter. You can also press the underlined letter of an item (Settings/Editor, Pause, and so on) |
| Esc | Closes the menu or the notification area |

The name of the icon includes the current state, such as `kasane 1.04 - Running (4)` or `kasane 1.04 - Paused`. A screen reader reads it each time focus moves to the icon.

### With a screen reader

Changes of state (applied, saved, invalid input, and so on) are announced to the screen reader. Each key in the key map has its assignment, its marks, and whether it is unapplied, as its name and description.

<a id="select-keyboard"></a>
## Choosing the keyboard to configure

From the **Keyboard** list, choose the keyboard you want to configure. Each row is shown in this order (items that do not exist are left out).

`UniqId` (8 digits), the name you gave it, the name on Windows (the Device Manager name or the product name), the hardware ID

![The keyboard list](../img/ja/editor-keyboard-list.png)

- **Press to identify...**: use this when you cannot tell which keyboard is the one you want, for example when an external keyboard is connected to a laptop. A small window opens, so press any one key on the keyboard you want. The keyboard you pressed is selected. The key you pressed is not sent to Windows. Administrator rights are required.
- **Rename...**: gives the selected keyboard an easy-to-recognize name (for example, "Work"). If you leave it empty, the name is removed. The name is used only in the display and in exported files, and has nothing to do with how keys behave.
- **Refresh list**: gets the keyboard list again.
- One keyboard may appear on two or more rows of the list (rows whose hardware IDs differ only at the end). kasane treats each row as a separate keyboard, so set up your remaps on each row ("Known limitations" in [16. Troubleshooting and Known Limitations](16-reference.html)).
- If the list shows only "(Driver not connected: edit and export only)", the driver is not running or the license is not active. See [16. Troubleshooting and Known Limitations](16-reference.html).

## Checking the layout

Check that **Layout** matches your keyboard.

| Layout | Keyboard |
|---|---|
| `JP109` | Japanese (JIS) |
| `US104` | English (US) |
| `THINKPAD_JP` | The ThinkPad Japanese keyboard (made for the T480s) |
| `10KEY` | A numeric keypad alone (17 keys) |

The first time, `JP109` or `US104` is selected to match the Windows display language. If it is wrong, change it. When you change it, a confirmation says that the assignments will be reset; press **Reset and continue**.

<a id="kle-import"></a>
### Adding a layout from KLE

For a layout that is not among the bundled layouts (ISO, 60%, special layouts, and so on), you can import a layout made with [Keyboard Layout Editor](https://www.keyboard-layout-editor.com/) (KLE) and use it.

1. Make the layout on the KLE site. Save the contents of the **Raw data** tab to a JSON file (**Download JSON** also works). Layouts with rotated keys can be imported too.
2. Press **Add from KLE...**. On the KLE import screen, choose the file with **Choose File...** and press **Import**.
3. The list shows the default key code of each key, estimated from its label and position (the columns are Label, Key code, State, and Note). Green means confirmed, yellow means estimated, and red means unassigned. For keys whose estimate is wrong, and for red keys, rewrite **Key code** in the list, or choose with **Choose from list...**. You can save and use the layout with red keys left as they are, but those keys need calibration.
4. Give it a **Name** (letters, digits, and hyphens) and press **Save and use**. It appears in the **Layout** list.

![KLE import](../img/ja/editor-kle.png)

You cannot use the same name as a bundled layout. If you save again with the same name, it is overwritten.

## Swapping keys

As an example, set up the following swap.

| Keyboard | Keys to swap |
|---|---|
| JIS | The Eisu key (the key marked `Caps Lock 英数`) and left Ctrl |
| US | Caps Lock and left Ctrl |

After checking that **Layer** is `0`, do the following for JIS.

1. Click the **Eisu (Caps Lock)** key in the keyboard diagram.
2. In the list at the left of the screen that opens, choose **Modifiers**, press **LCtrl (KC_LCTRL)**, and press **OK**.
3. Click the **Left Ctrl (LCtrl)** key in the keyboard diagram.
4. In the list at the left, choose **Symbols / Editing**, press **Caps (KC_CAPSLOCK)**, and press **OK**.

For US, use the same steps: set **Caps Lock** to `KC_LCTRL` and **Left Ctrl** to `KC_CAPSLOCK`.

The changed keys turn blue, and the new action (`LCtrl`, `Caps`) is shown in the center. For the details of the key assignment screen, see [8. Assigning Keys](08-key-assign.html).

![The swapped keys](../img/ja/editor-swapped.png)

If you make a mistake, right-click the key and choose **Reset assignment on this layer**.

<a id="keyboard-view"></a>
### Reading the keyboard diagram

The small characters at the upper left of a key are the key's legend, and the large characters in the center are the action currently assigned to the key. A key you have not changed is the same as its legend.

| Color or mark | Meaning |
|---|---|
| Blue | A key whose assignment you changed |
| Green | A key with an action such as a layer or Mod-Tap assigned |
| Orange border | A key whose value measured by calibration differs from the standard |
| Red border | A key that cannot be identified (unknown scan code) |
| ▽ | Transparent (uses the assignment of the layer below) |
| M at the lower right | A macro (the assignment is `MACRO(n)`) |
| D at the lower right | A tap dance (`TAPDANCE(n)`) |
| C at the lower right | A key that is part of a combo (shown on every layer) |
| R at the lower right | A key that is the target of a key override (shown on the layer that produces that key; for an override with active layers, only on those layers) |
| H at the lower right | A helper action (the assignment is `HLP(Id)`). Hold the mouse over it to see the action's name and contents |
| T at the lower right | A helper trigger key. Shown when the key that this key sends has a trigger (the **Helper actions** tab of Settings). Hold the mouse over it to see the trigger's contents |

How the central character is decided, the symbols for keys with modifiers (such as `^C` and `⇧1`), and a list of the display for each key code are in [8. Assigning Keys](08-key-assign.html#keycap-text).

The marks are lined up in the order M, D, C, R, H, T. Press **Legend** at the bottom of the window to see samples of the colors and marks. When you hold the mouse over a key, its contents are shown (for example, "Key override 3: while holding MOD_LSFT → KC_Z").

![The legend popup](../img/ja/editor-legend.png)

**Macros...**, **Combos...**, **Tap dances...**, and **Key overrides...** at the bottom of the window show the number of definitions (for example, `Macros(2)...`). When a feature is turned OFF in the settings dialog, it is shown like `(2・OFF)`. The definitions exist, but they do not work.

<a id="remap-text"></a>
### The assignment list (text)

Press **Assignment list...** at the bottom of the window to see the assignments you changed as text, one per line. Things that are easy to miss in the keyboard diagram, such as keys on upper layers and the contents of combos, key overrides, and macros, can be checked all together.

```
## Layer 0
key Caps -> Alt+半/全 : LALT(KC_ZKHK)

## Key overrides
override 1 "Ctrl-1": Ctrl+1  -> Macro 0           : MOD_LCTL + KC_1 -> MACRO(0)
# override 2: Shift+P         -> Macro 1 "apple"   : MOD_LSFT + KC_P -> MACRO(1)
```

- For layer 0, only keys changed from their legend are shown. For layer 1 and above, only keys that are not ▽ (transparent) are shown.
- A line has the form "key -> action : original key code". Within the same heading, the positions of `->` and `:` are aligned. Japanese characters are aligned as two half-width characters, so when you paste the list into Notepad or the like, view it in a monospaced font such as MS Gothic.
- The original key code is useful when you ask for support. If you paste this list, your settings are communicated as they are.
- A key override with active layers gets its condition layers, as in "(while layer 3 is on)".
- All layers (layer 0, 1, 2…) are shown in order. Combos, tap dances, key overrides, macros, NICOLA, helper actions (including triggers), rules for the foreground app, and IME-linked layers are shown only when they have definitions. For helper actions and triggers, the steps of the operation and the contents of strings are also shown. A setting you disabled has `# ` at the start of its line. A section whose feature is OFF says so in its heading.
- What is shown is what is currently open in the editor. It includes changes you have not saved or applied. If you change assignments while this window is open, press **Refresh**.
- With **Copy** you can send it to the clipboard, and with **Save...** you can write it to a text file (UTF-8). You cannot edit in this window.

You can also write it out from the command line, from saved settings (`kasane.exe --dump-text <UniqId> <output>`; see [16. Troubleshooting and Known Limitations](16-reference.html)).

## Layers

Press **+ Add** to add a layer. If you assign `MO(1)` or the like to some key on layer 0, the assignments of layer 1 are used only while you hold that key. Right-click the layer list to see this menu.

| Item | Contents |
|---|---|
| Export this layer... | Writes one layer to a file |
| Import layer... | Reads a layer from a file |
| Name layer N... | Gives it an easy-to-recognize name (used only in the display and in exported files) |

## Applying

Press **Apply to keyboard (ON)** at the bottom of the window. When the status bar says "Applied (ON). …", you are done. From that moment, the swap is in effect.

The settings are stored in the driver, so basic key remapping, other than what is done by the helper, stays in effect even after you restart the PC. You do not need to keep kasane running.

![Applied](../img/ja/editor-applied.png)

When "Cannot apply" appears, fix the reason shown and press it again. At that point, nothing about the keyboard's settings has changed.

## Checking that it works

Open Notepad and check.

**JIS (swapping Eisu and left Ctrl)**

- Hold the Eisu key and press `A`, and everything is selected. `C` and `V` copy and paste.
- When you press left Ctrl with the Japanese input method (IME) ON, it works as the Eisu key.
- When you press Shift and left Ctrl, CapsLock is toggled.

**US (swapping CapsLock and left Ctrl)**

- Hold CapsLock and press `A`, and everything is selected. `C` and `V` copy and paste.
- When you press left Ctrl, CapsLock is toggled. The lamp turns on and off.

In both cases, right Ctrl and the other keys work as before.

## Undoing

| What you want to do | How |
|---|---|
| Stop the swap for a while (the settings stay) | Press **OFF**. To resume, press **Apply to keyboard (ON)** |
| Change the settings | Click the key and change it, then press **Apply to keyboard (ON)** again |
| Stop swapping | Right-click the swapped key, choose **Reset assignment on this layer**, and press **Apply to keyboard (ON)** |
| Uninstall | See [2. Uninstallation](02-uninstall.html) |

## Opening help

Press **Help** at the bottom of the window, or press F1, and this help opens in your browser. You can also open the same help from **Help** in the tray menu ([4. Tray](04-tray.html)).

Many screens have a **?** button at the lower left (or lower right). When you press it (or press F1), the section of this help that matches that screen (or the current tab or mode, if there is one) opens.

This help is in the `manual` folder of the installation folder. Which browser opens is decided by the Windows setting (default apps). When the display language is English, the English help opens.

## Saving, and the confirmation when you close

The editor has no Save button. The settings you edited are saved automatically when you close kasane, when you switch to another keyboard, and when you press **Apply to keyboard (ON)** (for where they are saved, see [15. Backup and Migration](15-backup-migrate.html)).

When there are settings that are saved but not yet reflected on the keyboard, a confirmation appears when you close.

- In read-only mode: it says "The settings were saved but are not reflected on the keyboard. If needed, start kasane with administrator rights and reflect them with "Apply to keyboard (ON)". Close as it is?" **OK** closes, and **Cancel** takes you back without closing.
- When started as administrator: it says "Settings for 1 keyboard(s) have not been applied. Apply them now?" Choose **Apply and close** or **Close without applying**. Either way, the settings are already saved. **Go back** returns you without closing.

The confirmation in read-only mode:

![The confirmation when closing (read-only)](../img/ja/editor-close-confirm-readonly.png)

The confirmation when started as administrator:

![The confirmation when closing (administrator)](../img/ja/editor-close-confirm-admin.png)

When the saved settings cannot be read, or the layout cannot be found, kasane opens without using the saved settings. In this state it does not save automatically, and when you close or the like, it asks "If you save, the saved settings will be replaced with this content. Save?" This is so that you do not lose your original settings.

## Limits while an editing window is open

The editing windows for macros, combos, tap dances, key overrides, and key assignment are separate windows. You can keep any number of them open at the same time.

While an editing window is open, you cannot do the following, so that the contents of the main window and the project do not get out of step. When you close all the editing windows, you can use them again.

- Switching keyboards and layouts
- **Rename**, **Press to identify**, **Refresh list**, **Add from KLE**
- Export / Import
- Adding and removing layers

If an editing window is open when you try to close kasane, a confirmation appears.
