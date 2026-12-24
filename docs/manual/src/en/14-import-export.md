# 14. Export and Import

With **Export / Import...** at the bottom of the editor window, you can write settings out to a file (`*.kasane.json`) and read them back in. Use it for backups, for moving to another keyboard or another PC, and for resetting settings.

![Export / Import](../img/ja/impexp-export.png)

The window has three tabs: **Export**, **Import**, and **Reset**.

<a id="export"></a>
## Export

This writes settings to a file. You choose the scope.

| Scope | Contents |
|---|---|
| Everything | The settings of all keyboards and of the tray |
| This keyboard | The settings of the one keyboard you selected |
| One layer | One layer. The macros, tap dances, and helper actions that the layer uses go in with it |

You can also open it by right-clicking the layer list and choosing **Export this layer...**.

The license key is not included in the file you export.

Keys are written as scan codes, so the file can be imported into a keyboard with a different layout. Measured values are included only for backups (when restoring to the same device).

Save the file with **Export...**. With the check boxes **Include helper settings** (actions, triggers, and per-app layers) and **Measured scan codes** (for backing up to the same keyboard), you choose what to include.

When the scope is **Everything**, you can also choose **Include recovery settings**. This adds the following settings, which are not in an ordinary file. They are for restoring to the same PC.

- Tray settings: the display (how the layer number is overlaid on the icon), colors, language, how the IME state is read, the setting to remap only while the tray is running, and how desktop icons are shown
- The emergency-release key combination
- The i8042prt settings
- The priority keyboard settings (for how an allowlist is imported, see [13. Settings Dialog](13-settings.html#priority-export))
- The sharing scope of each keyboard
- Layouts you added yourself (those in the `Layouts` folder)

When you include recovery settings, the default in the save window is `kasane-recovery.kasane.json` in the settings folder. If you leave it in the settings folder with that name, the installer finds it and imports it when you reinstall ([1. Installation](01-install.html)).

Exports of **One layer** and **This keyboard** do not include recovery settings. This is so that settings from your own PC do not get mixed into a file you give to someone else.

**Open output folder** can always be used. The current output location is shown to the right of the button. After you have exported, it opens with that file selected (the folder, for JSON for KeymapTool). Before you export, it opens the settings folder.

### JSON for KeymapTool

When you choose **This keyboard** as the scope, you can choose **JSON for KeymapTool** as the format. It writes `keymap.json` and `profile.json` to the folder you choose. These are input files for the command-line `KeymapTool --apply-simple`. Use this format only when you want to manage settings from the command line.

Macros, combos, tap dances, and key overrides are not included (set them separately with `--set-macro` and the like of `KeymapTool`). For backups and for handing settings to another PC, use the default `*.kasane.json`.

### Nodoka format

When you choose **Nodoka settings (*.nodoka)** as the format, a Nodoka (nodoka4) settings file is created. In the conversion window, check the items that could not be exported or were approximated, then press **Save...**. The file is saved as UTF-8 with a BOM.

- The `def key` and `def mod` lines for the keys it uses are written too, so the file can be read on its own.
- Layers are written differently depending on how they are called. A layer called by MO or LT becomes `M0` to `M9` (`mod M0 = !key`), a layer called by TG becomes `L0` to `LF` (`&Toggle`), a layer called by OSL becomes a `keymap` (`&Prefix`), and a layer used by a per-app layer rule becomes a `window`.
- MT and tap dances become `taphold` and `tapdance`, combos become `combo`, and key overrides take the form `key C-X = Home`.
- Of the helper actions, launching a program, typing text, waiting, keys, and mouse operations become `&ShellExecute`, `&SendText`, `&Wait`, `&VK`, `&MouseMove` and so on. A trigger with modifier keys takes the form `key W-N = …`.
- Layers that no MO, LT, TG, or OSL calls, TO, DF, marks, NICOLA and kana layouts, the IME link, and matching by program name cannot be exported. Items that could not be exported are left as comments at the top of the file.
- If you import the exported file back into kasane, the layer numbers may change. The contents are the same.

### Kanata and Karabiner-Elements formats (experimental implementation)

These formats are experimental implementations. They have not been tested enough and may have bugs. Check what was exported or imported before you use it.

When the scope is **This keyboard**, you can also choose **Kanata settings (*.kbd) (Experimental implementation)** and **Karabiner-Elements rules (*.json) (Experimental implementation)** as the format. **Export...** opens a conversion window. Check the list of items that could not be exported or were approximated, and the content to be written, then press **Save...**. For how things are converted, see [Importing Kanata and Karabiner-Elements settings](#kanata-karabiner).

- Kanata: only keys assigned on some layer are listed in `defsrc`, and `process-unmapped-keys yes` is added. Complex actions are collected in `defalias`.
- Karabiner-Elements: a complex_modifications rule file is created. Put it in `~/.config/karabiner/assets/complex_modifications/` on the Mac, and enable it from **Complex Modifications** → **Add predefined rule** in Karabiner-Elements. The Mac's current settings (`karabiner.json`) are not changed. Choose how to map the modifier keys (Win → command, or Ctrl → command) in the conversion window.
- In the Kanata and Karabiner-Elements formats, helper actions (`HLP`), marks, per-app layer rules, the IME link, NICOLA, and kana layouts cannot be exported. In the Kanata format, the items that could not be exported are left as comments at the top of the file.

### DvorakJ format

Choose **DvorakJ layout files** as the format to create DvorakJ layout files and the values to write to `user\setting.ini`. Check what cannot be exported and what is approximated on the conversion screen, then press **Save to folder...**. For an English (US) keyboard, check **Write for a US (English) keyboard** (it is already checked when the kasane layout is a US one).

If you save to the DvorakJ folder (the one with `DvorakJ.ahk` or `DvorakJ.exe` and `user\setting.ini`), the layout files go to folders named `kasane` under `data`, and only the related values in `setting.ini` are changed. Before changing it, a backup (`setting.ini.<date and time>.bak`) is made in the same folder. Quit DvorakJ first, because it writes `setting.ini` back when it exits. If you choose another folder, the layout files are saved with the same folder structure, and the values for `setting.ini` go to `kasane-setting.ini`.

| kasane | DvorakJ |
|---|---|
| Layer 0 | Direct input layout, including the outputs with Shift (Shift key overrides go here) |
| The layer linked to the IME | Japanese input layout (keys typed in order). Layers called by OSL become prefix key blocks. Macros are written as the characters of the keys they type (such as romaji) |
| NICOLA | Japanese input layout (keys typed together), with the thumb keys' own outputs and the simultaneous press time |
| Kana layout ([chapter 10](10-ime-nicola.html#kana-layout)) | Japanese input layout: keys typed in order if it has prefix keys, otherwise keys typed together. Release keys get `+` in the prefix, and the judgment time and proportion go to `setting.ini` |
| LT or MO on Muhenkan / Henkan | Muhenkan/Henkan settings |
| Assignments of F1 to F12 | Function key settings |
| Assignments of the 26 keys such as Esc, Caps Lock and the arrows | Key replacements in `setting.ini`. Helper actions that turn the IME on or off become "Japanese input" and "direct input" |
| `MT(MOD_LSFT,KC_SPACE)` on Space | SandS |
| Key overrides with modifiers | Shortcut keys. Those on a per-app layer matched by a single window class go to the block for that class |

- Tap-hold on character keys, other layers, combos, tap dances, helper triggers and assignments to modifier keys (such as Caps Lock → Ctrl) cannot be exported, because a DvorakJ output is a single press and release.
- The NICOLA overlap ratio and continuous shift are not exported. Set them in DvorakJ's settings.
- Kana layout entries that make a group of keys pressed together into a prefix (such as "press K and J together, then A") cannot be exported. In a DvorakJ prefix, keys pressed together can be written only for the last keystroke.

<a id="import"></a>
## Import

This reads in a file you exported.

![Import](../img/ja/impexp-import.png)

1. In the **Import** tab, choose **kasane settings file...** under **Format**, press **Open**, and choose the file.
2. Choose the **Items to import** (layers, macros, combos, and so on). The items and the import mode cannot be chosen until the file has been loaded, because the items you can choose depend on the contents of the file. Measured scan codes can be imported only when the layout is the same. When the file contains recovery settings, you can also choose **Recovery settings**. The emergency release, i8042prt, the priority keyboard, and the sharing scope are imported only when it is opened as administrator. The sharing scope is imported only for connected keyboards with the same UniqId. Layouts are not overwritten if a file with the same name exists.
3. Match the keyboards in the file to the connected keyboards. They are matched automatically. If they do not match, choose on the screen ([15. Backup and Migration](15-backup-migrate.html)).
4. Choose the import mode, **Replace** or **Add**.
   - Replace: replaces the chosen items with the contents of the file.
   - Add: keeps the current settings and adds the contents of the file. Macros and the like with overlapping numbers are renumbered.
   - Timing and feature ON/OFF are imported only with Replace. NICOLA and kana layouts are imported with Add too, if the current settings have neither.
5. Press **Preview** to check the result of importing without changing anything. If there is no problem, press **Import**.

What you import only goes into the state being edited. Press **Apply to keyboard (ON)** afterward. Saving is automatic (only helper settings are saved immediately).

Keys that are not in the current layout are not imported and are shown on the screen.

Layers are imported as follows.

- The layers in the file are imported by number (from layer 0 in order). Layer 0 of the file goes into the current layer 0, and layer 1 into the current layer 1. If you choose a **First layer to import into**, they go in order from that number ([Choosing the first layer to import into](#import-offset)).
- Replace: rebuilds the current layer from the contents of the layer in the file. Add: adds the keys of the file on top of the current layer. Missing layers are added.
- If you clear the **Layers** check, no layer of the file is imported. You cannot choose the layers in the file and import them one by one.
- For a file in which only one layer was exported, you can choose which layer to import into ([Importing a one-layer file](#import-layer)).

> Before importing, export your current settings and keep them. Except for importing everything, no automatic backup is made.

Before importing everything, the current settings are backed up automatically to `backup` in the settings folder.

<a id="import-layer"></a>
### Importing a one-layer file

For a file exported with the scope **One layer**, you choose in **Destination** which layer it goes into.

![A one-layer file selected](../img/ja/impexp-import-layer.png)

| Destination | How it is imported |
|---|---|
| Add as a new layer (default) | It is added after your current layers as a new layer. If you already have 16 layers, it cannot be added, so choose a layer to overwrite |
| Overwrite (layer name) | The chosen layer is cleared, and then the keys in the file are put into it. If the file has a layer name, the name is replaced too |

- You cannot choose the import mode (replace or append) or the items to import. What is imported is the keys of that layer, and the macros, tap dances, and helper actions the layer uses. If the numbers of macros and so on overlap with your current settings, they are renumbered.
- **First layer to import into** is not shown. Use Destination instead.
- Layer-switching keys (such as `MO(1)`) keep their original numbers. If a key in the file is `MO(3)`, it stays `MO(3)` whichever layer you import into. After importing, check that the numbers fit your current settings. The result screen also shows a note about this.

<a id="import-offset"></a>
### Choosing the first layer to import into

For a per-keyboard file, you can choose the **First layer to import into**. The default is 0, and the layers are imported with the layer numbers in the file. If you choose 3, for example, layers 0, 1, and 2 of the file go into layers 3, 4, and 5. Use this when you want to lay an Emacs-style setup or the like over your current settings, without touching your current layers 0 to 2.

![The Emacs example selected (first layer to import into)](../img/ja/impexp-import-offset.png)

- With Replace, only the range the file's layers go into (layers 3 to 5 in this example) is replaced. The layers below and above it stay as they are. If you do not have enough layers, empty layers are added in between. With Add, the keys of the file are added to the layers with the shifted numbers.
- The layer numbers inside the imported content shift by the same amount. This covers keys such as `MO(1)`, `OSL(1)`, `LT(1, …)`, and `LM(1, …)`, the outputs of combos and tap dances, the replacement and active layers of key overrides, and, in the helper settings, the per-app layer rules, AppLayer actions, and IME link layers. The NICOLA and kana layout layer also shifts by the same amount when it is imported. Anything that would go over 15 after shifting is not imported and is shown in the result.
- **Make the pass-through keys of file layer 0 transparent** (checked by default): layer 0 of the file also lists the keys left as they are on the keycap. If they were placed as they are, they would hide the assignments of the layers below, so keys left as they are on the keycap are not placed and stay transparent (▽).
- **Limit key overrides without a condition to the imported layers** (checked by default): key overrides with no active layers get the imported layers (layers 3, 4, and 5 in this example). If you uncheck it, they work on all layers.
- Only layer 0 is always on. To use the layer that file layer 0 went into, you need a way to turn that layer on (a per-app layer rule, `TG`, an IME link, or the like). The result also shows this note.
- Combos have no layer condition. The imported combos work on all layers.
- For a one-layer file and an everything-at-once file, you cannot choose the first layer.

### Importing the Emacs example

In the **Import** tab, choose **Emacs example** under **Format** and press **Open**, and the Emacs-style key operation example bundled with the installation (`samples\emacs\emacs.kasane.json`) is loaded (the same folder also has <a href="../../samples/emacs/EMACS-KEYBINDINGS.en-US.html" target="_blank" rel="noopener">EMACS-KEYBINDINGS.en-US.html</a>, which explains how to use it; click it to open it in a new window). Choose the three items "Layers", "Macros", and "Key overrides", set the mode to **Replace**, check the contents, and press **Import**. Then press **Apply to keyboard (ON)**.

<a id="locale-samples"></a>
### Importing the examples that match the keycaps

Two examples are included for typing what is printed on the keys when the Windows input language does not match the keyboard. They are in `samples\locale` in the installation folder.

| File | Keyboard | When it works |
|---|---|---|
| `jp109-on-us-layout.kasane.json` | Japanese keyboard (109 keys) | The input language is English (United States) |
| `us104-on-jp-layout.kasane.json` | English keyboard (104 keys) | The input language is Japanese |

1. In the editor, choose the keyboard to set up.
2. In the **Import** tab, choose **kasane settings file...** under **Format**, press **Open**, and choose the file.
3. Choose the items "Layers", "Key overrides", and "Helper settings", set the mode to **Add**, and press **Import**.
4. Press **Apply to keyboard (ON)**.

The assignments go into layer 1, and an [input language rule](11-helper-apprules.html#input-language) turns layer 1 on and off. If you already use layer 1, move them to a free layer with **First layer to import into**. The layer number in the rule moves with them. The tray must be running for the switching to work.

If the input language is Japanese but the keyboard type in Windows is set to the English keyboard (101/102 keys), you do not need `us104-on-jp-layout.kasane.json`.

<a id="nodoka"></a>
## Importing nodoka settings

You can convert a nodoka (nodoka4) settings file (`.nodoka`) into kasane settings and import it. nodoka and kasane differ in how key remapping works and is expressed, and kasane lacks some features. The file is converted and imported, but some things cannot be read correctly and some cannot be imported, so please use it with care.

![Importing nodoka settings](../img/ja/nodoka-import.png)

1. In the **Import** tab, choose **Nodoka settings...** under **Format** and press **Open**.
2. Choose from the list of nodoka settings (★ marks the one in use now), or specify a `.nodoka` file with **Choose File...**. The symbol that corresponds to nodoka's `-D` (such as `USE109`) is entered when you choose from the list. You may also edit it.
3. Press **Convert**. The result is divided into "converted", "approximated", and "cannot convert", each shown with `file name:line`. You can switch with **Show**.
4. When you press **Import this**, you return to the import window. As with other imports, you choose the items and the destination and import. For nodoka settings, **Add** is the default. If you choose Replace, items that nodoka does not have are also removed.

![The conversion result](../img/ja/nodoka-result.png)

Files that are `include`d are also read. The character encoding is determined in this order: BOM (UTF-16, UTF-8), UTF-8, CP932.

### How it is converted

A nodoka setting is a table of "key × modifier state × keymap", while kasane has a table of "key → action, for each layer". So it is flattened as follows.

| nodoka | kasane |
|---|---|
| `key *X = *Y` (Global) | Layer 0: X → Y |
| `key C-X = Home` | A key override (Ctrl, X → Home) |
| `key C-X = Home` inside a window or `&Prefix` keymap | The same key override, with the layer of that keymap set as its **Active layers**. It works only while that layer is on ([9. Macros, Combos, Tap Dances and Key Overrides](09-advanced.html)) |
| The right side has several keys | A macro (types them in order when pressed; up to 64 steps). Long ones, and ones with waits or strings, become helper sequences |
| `mod M0 = !Up` and `key M0-Left = …` | `MO(layer)` on Up, and an assignment for Left on that layer |
| `mod M0 = !!Space` | `LT(layer, Space)` |
| `mod shift += !!Space` (SandS) | `MT(MOD_LSFT, KC_SPC)` |
| `&Toggle(Lock0)` | `TG(layer)` |
| `&Prefix(km)` | `OSL(layer)` |
| `&EditNextModifier(M-)` | `OSM(MOD_LALT)` |
| `&ShellExecute`, `&SendText`, `&Wait`, `&MouseMove`, `&MouseWheel` | A helper action as `HLP(n)` |
| `combo A B = X` (2 keys) | A combo |
| `taphold X tap=A hold=LShift` | `MT(MOD_LSFT, A)` |
| `tapdance X tap1= tap2= tap3=` | A tap dance |
| `window W /class/` | A layer for W, and a per-app layer rule |
| `def option UnitID = …` | Made separately as a setting for that keyboard |

Layers: Global is layer 0, and the others are numbered 1, 2, … in the order they appear in the assignments. Anything beyond 16 layers is not converted and appears in the report. When you import with Add, they overlap the current layers with the same numbers. If you are using layer 1 or above now, move them away first, or check the destination.

### What cannot be converted

The following are not converted and are reported with `file name:line`. Only that line is treated as if it did not exist, and the other lines are converted.

- Conditions: `IL-` (IME on), `IC-` (converting), `NL-`, `CL-`, `SL-`, `KL-`, `MAX-`, `MIN-`, `DP-` (double press), `U-`, `D-`, `R-`, `T-` (touchpad), `K0-`
- Functions: `&Window*`, `&Clipboard*`, `&Emacs*`, `&PostMessage`, `&SendPostMessage`, `&SetForegroundWindow`, `&LoadSetting`, `&HelpMessage`, `&Repeat`, `&MouseHook`, `&SetIme*`, and so on
- Anything that uses a mouse or gamepad pseudo key (`LButton`, `GP_*`, and so on) on the left or right side
- Combos of 3 or more keys, combos other than Global, taphold, tapdance, `event`
- "A sequence of several keys" and "layer operations" while holding modifiers
- Helper actions called while holding modifiers inside a window or `&Prefix` keymap (key hook triggers cannot be switched per layer)

### What behaves a little differently from nodoka

- The condition "only when no modifier is held" is not distinguished in kasane.
- A sequence of several keys does not behave as holding the last key down only while you hold the key.
- `mod M0 = X` without a "!" keeps the key's own action in nodoka, but in kasane it works as a layer key.
- `&Prefix` is `OSL` (just the next one key).
- A helper action while holding modifiers is a keyboard hook trigger. It does not reach the app, and the tray must be running.

<a id="dvorakj-import"></a>
## Importing DvorakJ settings

You can convert DvorakJ layouts and settings into kasane settings. If you choose the DvorakJ folder, the direct input layout, Japanese input layout, Muhenkan/Henkan, function keys and shortcut keys selected in `user\setting.ini`, the key replacements and SandS are read together. You can also choose a single layout file (`.txt`).

1. On the **Import** tab, choose **DvorakJ settings...** as the **Format** and press **Open**.
2. Choose **Link to the IME** and the **Layer for the Japanese input layout** (layer 1 by default). With the IME link, the Japanese input layout works only during Japanese input.
3. Choose the DvorakJ folder with **Folder...**, or a layout file with **File...**. It is converted as soon as you choose it. The results are split into converted, approximated and not converted. Items from layout files show `file name:line`. Changing the choices in step 2 converts it again. If you type the path yourself, press Enter or **Convert**.
4. Press **Import this** to return to the import screen, then choose the items and where to import them.

<a id="dvorakj-kana"></a>
### Importing a single Japanese input layout file

When you choose a single Japanese input layout file, such as Shin-Geta or Naginata, the button becomes **Import as kana layout**. Pressing it puts only the following into the current keyboard, without choosing items or how to import.

- The kana layout (NICOLA, for a thumb-shift layout). It replaces the current kana layout; if there is one, you are asked first.
- The Shift key overrides from the Shift plane (`-shift[`). They are added to the current key overrides. A Shift key override on the same key is replaced with the imported one. If the layer they apply to does not exist, an empty layer is added.
- With the IME link, the **IME link** check in the Kana layout tab (this keyboard's setting). The other helper settings are not changed.

Layer assignments, macros, combos, timing and so on are not touched. When the import screen shows "Imported the kana layout "name"", press **Close** to return to the editor and press **Apply to keyboard (ON)**. You can check the imported layout in the Kana layout tab of the settings dialog ([chapter 10](10-ime-nicola.html#kana-layout)).

### How DvorakJ settings are converted

| DvorakJ | kasane |
|---|---|
| Direct input layout | Layer 0. Keys with a different output with Shift get Shift key overrides |
| Japanese input layout | A kana layout ([chapter 10](10-ime-nicola.html#kana-layout)). It can hold prefix keys (`-25[`, `-25-15[`, `[d],[k][` and so on), simultaneous presses of character keys, simultaneous presses of up to three keys, and release keys (`+`). Kana are sent as romaji keys (or JIS kana, if kana typing is set) |
| Thumb-shift layouts (only simultaneous presses with two non-character keys) | NICOLA |
| Simultaneous presses with Shift in the Japanese input layout (`-shift[`) | Shift key overrides |
| Prefix keys in the direct input layout and other files | `OSL` and the layer read after the prefix key |
| Simultaneous presses with a non-character key in the Muhenkan/Henkan settings and so on (`-muhenkan[` and so on) | `LT` on that key and a layer while it is held |
| Muhenkan/Henkan, function keys | Layer 0 and layers |
| Key replacements (the 26 keys from Esc to Pause) | Keys on layer 0 and on the Japanese input layer. "Direct input" and "Japanese input" become helper actions that turn the IME off and on |
| SandS | `MT(MOD_LSFT,KC_SPACE)` on Space |
| Shortcut keys | Key overrides. Window class blocks become per-app layer rules and key overrides on that layer |
| Simultaneous press time (`MaximalGT_JPN`) | The NICOLA simultaneous press time, and the kana layout's time window |
| Simultaneous press proportion and key repeat (`proportion_of_simultaneous_keydown_events_JPN`, `proportion_mode_JPN`, `key_repeat_delay_JPN`) | The kana layout's judgment settings |

### What cannot be converted

- Simultaneous presses of four or more keys, and, in the Japanese input layout, simultaneous presses of Shift with two or more other keys.
- What exceeds the limits of a kana layout ([chapter 10](10-ime-nicola.html#kana-layout)). In files other than the Japanese input layout, what exceeds the limits on macros (128, with up to 64 steps each) and layers (16).
- Characters no key can type (such as ß or Cyrillic in layouts that send characters directly as Unicode), mouse wheel settings, numeric keypad settings, DvorakJ's own commands (such as `{reload}`) and shortcut keys of two or more strokes.
- In a Japanese input layout, an output of 「゛」 or 「゜」 on its own, when the IME uses romaji input. Romaji has no spelling for a voicing mark by itself. Layouts such as Geta that have entries for が, ぱ and so on work fine without these. To convert them, turn on kana input in DvorakJ's settings (`Is_kana_typing_mode=1` in the `[key]` section of `setting.ini`), import again, and set the IME to kana input as well. JIS kana input has keys for 「゛」 and 「゜」, so they can be converted.

### What behaves a little differently from DvorakJ

- Simultaneous presses with a non-character key in the Muhenkan/Henkan settings and so on become typing while holding that key (`LT`). Pressing the character key first does not count as simultaneous. In the Japanese input layout they become simultaneous presses of the kana layout, so the order does not matter.
- Empty cells in a layout of keys typed together (such as NICOLA) output nothing in DvorakJ, but give the key's normal output in kasane. For example, if the number row is empty in a NICOLA layout, you can still type numbers in Japanese input.
- The Shift plane of the Japanese input layout becomes Shift key overrides. It gives its output only when Shift is pressed before the character key.
- In a kana layout that uses Space, SandS does not work during Japanese input.
- In English layouts, a key whose output without Shift is a shifted character (such as `'` on JIS) cannot have a separate output with Shift.

<a id="kanata-karabiner"></a>
## Importing Kanata and Karabiner-Elements settings (experimental implementation)

These formats are experimental implementations. They have not been tested enough and may have bugs. Check what was exported or imported before you use it.

You can convert the settings of other key remappers into kasane settings and import them.

- Kanata: a settings file (`.kbd`)
- Karabiner-Elements (Mac): `karabiner.json`, or a complex_modifications rule file (JSON with `title` and `rules`)

Because they work differently, features that kasane does not have cannot be imported. As with nodoka, check the conversion results before importing.

1. In the **Import** tab, choose **Kanata settings (Experimental implementation)...** or **Karabiner-Elements settings (Experimental implementation)...** under **Format** and press **Open**.
2. Choose the settings file with **Browse...**. For Karabiner-Elements, choose the **Profile** (for `karabiner.json`; the default is the selected one) and **How to map the Mac modifier keys**.
   - command → Win, control → Ctrl: as the keys are named (the default).
   - command → Ctrl, control → Win: swapped. Choose this to use the Mac's Cmd+C as Ctrl+C on Windows.
3. Press **Convert**. The results are split into "converted", "approximated", and "not converted". Kanata results show `file:line`, and Karabiner-Elements results show the place in the JSON (such as `rules[0].manipulators[1]`).
4. **Import this** returns you to the import window. Choose the items and destination, and import. The default is **Add**.

### How Kanata settings are converted

| Kanata | kasane |
|---|---|
| `defsrc` and `deflayer` | The first `deflayer` is layer 0; the rest become layers 1, 2, … in the order written |
| `_` / `XX` | Transparent / `KC_NO` |
| `C-a`, `S-1`, etc. | `LCTL(KC_A)`, `LSFT(KC_1)`, etc. |
| `(tap-hold … a lctl)` | `MT(MOD_LCTL, KC_A)` |
| `(tap-hold … spc (layer-while-held nav))` | `LT(layer, KC_SPC)` |
| `(layer-while-held x)` / `(layer-toggle x)` | `MO(layer)` |
| `(layer-switch x)` | `DF(layer)` |
| `(one-shot … lsft)` | `OSM(MOD_LSFT)` (the timeout is not used) |
| `(multi lctl c)` | `LCTL(KC_C)` |
| `(macro …)` | A macro (delays are not used) |
| `(tap-dance …)` | A tap dance (up to 3 taps) |
| Two-key entries in `defchordsv2` | Combos |
| `defoverrides` | Key overrides |
| `(cmd …)` / `(unicode …)` | Helper actions (launch / type text) |
| `defalias` / `defvar` / `include` | Expanded and read. For `platform`, only the Windows entries are read |

`fork`, `switch`, `sequence`, mouse actions, `defchords` (the older form), chords of three or more keys, and so on are not converted and are reported. Differences between tap-hold variants (such as `tap-hold-press`) are not reproduced; the decision follows the method under **Timing** in the settings dialog.

### How Karabiner-Elements settings are converted

| Karabiner-Elements | kasane |
|---|---|
| `simple_modifications` | Assignments on layer 0 (if complex_modifications has the same key, that one takes priority) |
| `from.key_code` → `to` | An assignment on layer 0. If `to` has several keys, a macro |
| `to` is a modifier and `to_if_alone` is a key | `MT` |
| `to_if_alone` and `to_if_held_down` | `MT`, or a tap dance (single tap and single hold) |
| Setting a variable to 1 only while held (`set_variable` and `to_after_key_up`) | `MO(layer)`. With `to_if_alone`, `LT` |
| A `variable_if` condition | An assignment on that variable's layer (variables get layers 1, 2, … in the order they appear) |
| `from.modifiers.mandatory` | Key overrides |
| `from.simultaneous` (two keys) | Combos |
| `sticky_modifier` | `OSM` |
| `shell_command` | A helper action (it is a macOS command, so it will not work as is; fix it) |
| Eisu / Kana (`japanese_eisuu` / `japanese_kana`) | IME off / IME on (`KC_LANG2` / `KC_LANG1`) |

App conditions (`frontmost_application_if`) are not converted, because Mac apps cannot be mapped to Windows apps. Use the bundle identifiers shown in the report to recreate them with [per-app layers](11-helper-apprules.html#app-rules). `device_if`, `input_source_if`, mouse buttons, `to_delayed_action`, and `fn_function_keys` are not converted either. In Karabiner-Elements the manipulator higher up wins, so when the same key on the same layer has two, the earlier one is used.

<a id="qmk"></a>
## QMK keymap.json and keymap.c (experimental implementation)

These formats are experimental implementations. They have not been tested enough and may have bugs. Check what was exported or imported before you use it.

You can import a QMK keyboard's settings into kasane, and export kasane's settings for QMK. The export formats are **QMK keymap.json (Experimental implementation)** and **QMK keymap.c files (keymap.c, config.h, rules.mk) (Experimental implementation)**; the import format is **QMK keymap.json (Experimental implementation)...**.

### Key positions (the template)

A QMK keymap lists keys by their position in `LAYOUT`. kasane keeps keys by scan code, so positions have to be mapped to physical keys. Under **Key positions** in the screen, choose one of these:

- **Layer 0 of this file** (import only): the layer 0 layout of the file you import is taken as the physical keys. You need nothing else, but if layer 0 has been rearranged, positions and physical keys will not match.
- **A template keymap.json**: the keyboard's default keymap.json. You can export it from QMK Configurator after choosing the keyboard. If you put it in `_imports\qmk\templates\`, the file picker opens there. Export needs a template that has `keyboard` and `layout`.

Keys that are not physical keys, such as `MO(1)` and `QK_BOOT` (firmware-only keys), are not imported and are listed in the report. On export, the template's values are kept (turn off **Keep the template's firmware-only keys** to drop them; without `QK_BOOT`, the next flash needs boot magic or the reset button).

### Import

- Keycodes are read in both today's QMK names and the names from before the QMK 0.19 (November 2022) renames. An old name is noted in the report.
- Mod-Tap such as `LT`, `MT` and `LCTL_T`; `MO`, `TG`, `TO`, `TT`, `DF`, `OSL`, `OSM`, `LM`; keys with modifiers such as `LCTL(kc)`; and shifted symbols such as `KC_EXLM` are read.
- Macros (`macros`, up to 32) become kasane macros under the same number as `QK_MACRO_n`. Text becomes a series of US-layout keys, and `tap` becomes a key (with modifiers). `down`, `up`, `delay` and `beep` do not exist in kasane macros, so they are left out and reported.
- What cannot be converted (`QK_BOOT`, mouse keys, lighting, `UC()` and so on) and what is approximated (such as `KC_NUHS`) is reported with the reason. The list and the reasons are in the developer document `docs/QMK-KEYCODES.md`.
- `config` and language-specific keycodes (such as `JP_xxx` for `host_language`) are not read.

### Exporting keymap.json

For each position, kasane's assignment is written as a QMK name. Macros become `QK_MACRO_n` and `macros`. These cannot be written in keymap.json and are reported: tap dances, combos, key overrides, timing, helper actions, NICOLA and kana layouts.

### Exporting keymap.c files

This creates `keymap.c`, `config.h` and `rules.mk`. Put the chosen folder in `keyboards/<keyboard>/keymaps/<name>/` of QMK and build with `qmk compile -kb <keyboard> -km <name>`.

- Tap dances, combos, key overrides and macros become definitions in keymap.c.
- Tap-hold times, the decision mode, the combo time and so on go to `config.h`. The features they need (such as `COMBO_ENABLE`) are turned on in `rules.mk`.
- `SPDX-License-Identifier: GPL-2.0-or-later` is added at the top of the files (firmware built with QMK is GPL; you can turn it off).
- The code follows the way QMK 0.19 and later is written (matched to QMK's public documentation). `qmk compile` has been confirmed to succeed for `planck/rev6` and `crkbd/rev1` (QMK as of 2026-12-19). How the firmware behaves after it is written to a keyboard has not been checked yet.

<a id="reset"></a>
## Reset

This returns only the items you choose to their initial state. Items you did not choose remain.

![Reset](../img/ja/impexp-clear.png)

| What you choose | Contents |
|---|---|
| Items | Layers, macros, combos, tap dances, key overrides, debounce, timing, feature ON and OFF, NICOLA and kana layouts, helper settings, and measured scan codes. There are also **Select All** and **Deselect All** buttons |
| Target | **This keyboard**, **All connected keyboards**, **All keyboards** (including ones not connected), or **Selected keyboards** (check them in the list) |

- After choosing the items, press **Reset...**.
- When running as administrator, the settings stored in the driver are also removed at the same time. In read-only mode, only the settings on the screen are reset.
- For keyboards that are "Shared by keyboards of the same model", removing the driver's settings affects every keyboard of the same model. This is shown in the confirmation.
- Before it runs, the current settings are backed up automatically to `backup` in the settings folder (`before-clear-….kasane.json`). You can restore them with Import. Settings that are only in the driver and not shown on the screen are not included in the backup.
- When you reset **Helper settings**, each keyboard's `helper.json` is removed. When the target is **All connected keyboards** or **All keyboards**, the tray's shared helper settings are removed too.

### Resetting all keyboards

The settings of keyboards you connected before stay in the driver and in the settings folder after you remove them. With **All keyboards**, you can also remove the settings of keyboards that are not connected.

- To remove the settings stored in the driver, run the editor as administrator. In read-only mode, only the settings on the screen are reset.
- If you select every item, the settings files (`project.json` and `helper.json`) of keyboards that are not connected are deleted, and the sharing scope settings go back to their initial state.
- Before removing them, the settings stored in the driver are written to `.reg` files in `backup` in the settings folder. To restore them, double-click the file to import it, then restart the PC.
- The license, emergency release, i8042prt, and priority keyboard settings are not removed.

## Restoring from the backup made before an import

Backups made before an import or a reset are in `backup` in the settings folder. They are in the same format as exported files, so you can restore them by importing with **Import**.
