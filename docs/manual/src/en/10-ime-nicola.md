# 10. IME Linking and Kana Layouts

In the **IME link** tab of the settings dialog, layers are switched automatically to match the state of the Japanese input method (IME). In the **Kana layout** tab, you set up thumb-shift (NICOLA) or a layout imported from DvorakJ (Shin-Geta, Naginata, Tsuki and so on).

![The IME link tab](../img/ja/ime-tab.png)

Switching to match the IME works only while kasane's tray is running.

<a id="ime-layer"></a>
## Switching layers to match the IME

Layers you choose are enabled automatically to match the IME being ON or OFF. When the IME goes OFF, they are disabled. You can use this even if you do not use NICOLA.

| Item | Contents |
|---|---|
| Target | Choose **This keyboard** or **All keyboards (shared)**. The per-keyboard setting takes priority. If you set "This keyboard" to not link, that keyboard does not link even if there is a shared setting |
| **Enable layers to follow IME on/off** | When checked, linking is on |
| Layers to enable | The layers to enable (check boxes for 0 to 15). At least one |
| Condition for enabling | **While the IME is on** (with Microsoft IME, half-width alphanumeric mode counts as off), or **Only in Japanese input mode** (the IME is on and not in half-width alphanumeric mode; romaji input and kana input are not distinguished) |
| **Clear this scope** | Clears the setting of the selected target. If that keyboard has no setting, it follows the shared setting |

The layers you enable are combined by OR with layers such as `TG` on the keyboard side.

When the IME state of the foreground window cannot be read (for example, a window running as administrator), the previous state is kept.

### How to get the IME state

You choose how the IME state is read with **How to get the IME state**. Besides IME linking, the IME operations of helper actions ([IME on/off](11-helper-apprules.html#helper-ime)) also read the state this way.

| Method | Contents |
|---|---|
| IMM32 only (default) | Reads with the standard Windows method. No extra DLL is loaded |
| IMM32 first, then TSF | Only when IMM32 cannot read it, also reads with the Text Services Framework (TSF). A small DLL (the hook of Tenro sirius) is loaded into all apps |
| TSF first, then IMM32 | Reads with TSF first, and with IMM32 when that fails. The DLL is loaded as above |

With IMM32, the state cannot be read, or does not follow, in the following apps. While such an app is in front, the previous state is kept.

- Some Store apps, such as the Settings app (the value is fixed)
- The new Notepad (ON may not be readable)

The state can also be read in windows running as administrator. This is because the tray that starts automatically at sign-in (`kasane-tray.exe`) runs with UI access rights (we confirmed this with Notepad running as administrator in a Windows 11 VM). With the edition of the tray without UI access (`kasane-tray-nua.exe`), it may not be readable.

> If you choose a method that includes TSF, the DLL is loaded even if you do not use IME linking. Opening Explorer may feel slow. We have not identified the cause. This DLL is not loaded into 32-bit apps and native ARM64 apps. If you do not need it, leave the default "IMM32 only".

### How to switch the IME

You choose how helper actions turn the IME on or off with **How to switch the IME**. It applies to the `ime` step and to "Turn the IME off while typing" in text input. It has nothing to do with IME linking (enabling and disabling layers).

| Choice | Contents |
|---|---|
| Automatic (default) | Normally switches with IMM32. When the tray runs as administrator, it sends Alt+Hankaku/Zenkaku through the driver |
| IME on / IME off keys | Sends separate keys for on and off. Can be used on a Japanese keyboard layout |
| Henkan / Muhenkan | Henkan turns it on, and Muhenkan turns it off. In Microsoft IME's "Customize keys and touch", assign IME-On to Henkan and IME-Off to Muhenkan before choosing this. If you do not assign them, Henkan works as reconversion |
| Toggle with Alt+Hankaku/Zenkaku | Sends a key that toggles each time. It is not sent to apps whose current state cannot be read |
| IMM32 | Sends no keys |

**How to send IME keys** below it chooses whether the keys that switch the IME are sent through the driver or with SendInput (the default is Automatic: through the driver only when the tray runs as administrator).

The detailed behavior is in [Helper Actions and Per-App Layers](11-helper-apprules.html#helper-ime).

<a id="ime-memory"></a>
### The IME when you switch windows

The IME's on/off state and input mode (hiragana, katakana, and so on) can be restored automatically when you switch windows. Choose it with **IME state** at the bottom of the tab.

| Choice | Contents |
|---|---|
| Leave as is (default) | Does nothing |
| Remember per window | When you return to a window, restores the state you last used there. A window opened for the first time is not changed |
| Carry over the last state | Uses the state you last chose in the next window too |

- There is a short delay between the window coming to the front and the state being restored (normally within 0.1 seconds).
- With "Remember per window", if you turn the IME on or off or change its input mode within about 0.2 seconds of switching windows, your change may be undone. If that happens, switch it again.
- The state is not restored in apps whose IME state cannot be read, or in apps that do not accept the change. In that case the app keeps its current state.
- What is remembered is lost when you exit the tray.

<a id="kana-layout"></a>
## The Kana layout tab

A keyboard can hold only one kana layout. NICOLA is treated as one kind of kana layout. A kana layout works on a fixed layer (layer 1 by default), and with the IME link it is used only while the IME is in Japanese input mode.

![The Kana layout tab](../img/ja/kana-tab.png)

| Item | Description |
|---|---|
| Current setting on the keyboard | The kana layout in the keyboard (only while connected to the driver) |
| **Kana layout on this keyboard** | Choose **Don't change (keep the keyboard's current setting)**, **Use this layout** or **Don't use (clear it from the keyboard)**. This decides what happens when you apply |
| Layout summary | The kind (**Thumb shift (NICOLA)** or **DvorakJ style (chords and sequences)**), name, output format, layer, and the numbers of keys and entries |
| **View or edit...** | Opens the "Kana layout" window ([Viewing and editing a kana layout](#kana-layout-window)) |
| **Use NICOLA (standard layout)** | Makes the layout the one in the NICOLA standard |
| **Load nicola.json...**, **Export to nicola.json...** | Loads or saves NICOLA in the same format as the command-line version. Export works only when the kind is NICOLA |
| **IME link** | Uses the kana layout only in Japanese input mode ([IME link](#nicola-ime-link)) |

With **Don't change**, applying leaves the keyboard's kana layout as it is. A setting entered with the command-line version (`--set-nicola`) also stays.

If there is a DvorakJ-style kana layout and you press **Use NICOLA (standard layout)** or **Load nicola.json...**, you are asked whether to replace the current kana layout with NICOLA. Until you apply, **Cancel** in the settings dialog undoes it.

DvorakJ layouts are loaded with Import in the Export / Import window ([chapter 14](14-import-export.html#dvorakj-import)).

### Using NICOLA

1. Press **Use NICOLA (standard layout)**. The layout from the NICOLA standard is entered, and **Use this layout** is selected.
2. If needed, change the layout with **View or edit...**.
3. Check the **IME link** check box, and press **OK**.
4. Press **Apply to keyboard (ON)**.

<a id="kana-layout-window"></a>
## Viewing and editing a kana layout

Press **View or edit...** to open the "Kana layout" window. The summary of the layout is shown at the top.

![The Kana layout window](../img/ja/kana-window.png)

- **General** tab: for a DvorakJ-style kana layout, you can change **Output format** (romaji input or JIS kana input), **Enable detection**, **Layer**, **Detection time (ms)**, **Overlap ratio (%)**, **Until key repeat (ms)**, **Make every key a release key**, **Key when enabled** and **Key when disabled**. Setting a time or the ratio to 0 uses the default (detection time 40 ms, ratio 100%, until key repeat 1000 ms). For NICOLA, **Edit in the NICOLA table...** opens the "NICOLA table" window ([Editing in the NICOLA table](#nicola-table)).
- **List** tab: shows the entries in the columns **Keys before** (prefix keys), **Keys pressed together** and **Output**. Right below the row of a prefix key come the rows of the keys typed after it. NICOLA is listed the same way.
- **Edit in DvorakJ format** tab: shows the layout in the format of a DvorakJ Japanese input layout. Edit the text and press **Convert again** to update the list. **Revert** rebuilds the text from the current layout. If the keyboard is an English one, check **English (US) keyboard**.

<a id="kana-output"></a>
Match **Output format** to the IME's input method (romaji input or kana input). kasane does not detect the IME's input method, so it does not match it for you. If they differ, different characters come out. For example, "か" for romaji input is sent as the K and A keys, so an IME in kana input types "のち". When you change the IME's input method, change this too.

If you press **OK** with edited text, it is converted first. If it cannot be converted, the window stays open and the reason is shown in the box below. Even if it can be converted, the window stays open once in the following cases and lists them below. Check them and press **OK** again to close.

- Some lines were not read (lines outside a block, from a "[" line to a "]" line), or some outputs were not converted
- Edited NICOLA text is no longer in the thumb-shift form (it becomes a DvorakJ-style kana layout)

To keep NICOLA, write only chords with the two thumb keys. If you add a chord with a character key (such as `-25[`) or a prefix block, it becomes a kana layout. Settings that are not in the text, such as the output format, the layer and the timings, stay as set on the **General** tab.

Besides kana and punctuation, an output can contain a key itself, written like `{KC_ENTER}`, or `{LCTL(KC_V)}` with modifiers. DvorakJ's `{Enter}` and symbols are converted to this form when imported.

<a id="nicola-table"></a>
### Editing in the NICOLA table

On the **General** tab of the "Kana layout" window, press **Edit in the NICOLA table...** to open the "NICOLA table" window. In the "overall" part at the top and the list of character keys below, you can change the following.

![The NICOLA table](../img/ja/nicola-editor.png)

- **Output format**: the IME's input method (a romaji-input IME, or JIS kana; [match it to the IME's input method](#kana-output)), and the **Layer**
- **Enable detection**: when OFF, the settings stay on the keyboard but thumb-shift is not performed
- **Left thumb**, **Right thumb**, and the **Solo press** key of each (for example, `KC_MHEN`, `KC_HENK`). If you leave a solo press box empty, pressing the thumb key alone sends nothing.
- **When enabled**, **When disabled**: the key pressed once when detection becomes enabled or disabled (such as IME on and off; empty means none)
- **Detection time (ms)**, **Overlap ratio**, **Min overlap (ms)**
- **Continuous shift**: always shifts the character keys pressed while a thumb key is held
- The list below: the kana that comes out when each character key is pressed alone, with the left thumb, or with the right thumb (one character each; empty sends nothing). Voiced sounds (such as が), small kana (such as ぁ), ー, and 。、・，．゛゜ can also be used. **Left hand** and **Right hand** are which of `"left"` and `"right"` in `nicola.json` the key is written in. With **Add character key** and **Delete selected key**, you can add and remove rows. **Duplicate** adds a row just below the selected one with its kana copied (the same character key cannot be written in two rows, so the character key is left empty). The character key box can also be filled with **Press to enter** and **Pick...**.

Romaji has no spelling that types only "゛" or "゜". The "゛" and "゜" in the standard layout are left empty when sent to the keyboard, and the Kana layout tab shows a note about it.

<a id="nicola-ime-link"></a>
### IME link

When you check **IME link: use the kana layout only in Japanese input mode** in the Kana layout tab, kasane's tray enables the kana layout's layer automatically only while the IME is in Japanese input mode (Hiragana, Katakana). In half-width alphanumeric mode, it does not enable it even if the IME is ON. Romaji input and kana input are not distinguished, so it works with either IME. No key is needed to switch. It is off by default. Importing a DvorakJ layout with the IME link checks it.

- To stop it, clear the check.
- When the target is **This keyboard**, it is a setting for that keyboard only. When a keyboard has no setting of its own, it follows the **All keyboards (shared)** setting. Press **Use shared setting** to clear the per-keyboard setting.
- When you do not use it, put a key that switches to the kana layout's layer (layer 1 by default), such as `TG(1)`, in the keymap.
- Once you have checked it, the choice stays. It does not change even if you reinstall.
- If you turn IME link on and turn the IME ON on a keyboard with NICOLA set up, it switches to NICOLA after about 0.1 seconds, and the tooltip of the tray icon becomes "NICOLA on". When you turn the IME OFF (half-width alphanumeric), it goes back to ordinary keys.

The solo presses of NICOLA's thumb keys (`thumbLeftTap`, `thumbRightTap`; Enter, Space, and so on) are added automatically as key assignments of the kana layout's layer when you apply. While you hold Ctrl or Shift, NICOLA detection is not performed and these assignments are used. NICOLA works even when there are no key assignments at all.

<a id="kana-english"></a>
#### Typing English letters with a kana layout

Even while the IME stays in Japanese input mode, typing a character key while holding Shift gives an English letter. While Ctrl, Alt, Win or Shift is held, the kana layout does no detection and sends the keys as they are.

With Microsoft IME, typing a letter while holding Shift switches the IME to half-width alphanumeric mode. If the IME link is on, the kana layout also stops there, so the keys you type after releasing Shift come out in lowercase. When you commit the text, the IME returns to Japanese input mode and the kana layout works again. For example, with Shin-Geta, hold Shift and type S, release Shift, type H, I, F and T, and commit: you get "Shift".

### Example: making Muhenkan and Henkan into Enter and Space

This is an example that uses Muhenkan and Henkan as the thumb keys of thumb-shift, and switches to match the IME.

| Operation | Action |
|---|---|
| Muhenkan is the left thumb, and Henkan is the right thumb | Pressed together with a character key, the character from the standard |
| When the IME is OFF, press Muhenkan alone | The IME turns ON (the Windows setting in step 2) |
| When the IME is ON, press Muhenkan alone | Enter |
| When the IME is ON, press Henkan alone | Space |
| Muhenkan or Henkan while holding Ctrl or Shift | Ctrl+Enter, Shift+Space, and so on |

1. In the Kana layout tab, with **Load nicola.json...**, choose `samples\nicola-enter-space.json` in the installation folder. The solo presses of the thumb keys become Enter and Space. For JIS kana input, open **View or edit...** and then **Edit in the NICOLA table...**, and match the IME's input method. Check that **IME link** is checked, and press **OK**.
2. In the Windows settings, set the Muhenkan key to "IME-On" (in Microsoft IME's "Customize keys and touch"; the name on the screen differs slightly by Windows version). When the IME is OFF, NICOLA does not work, so Muhenkan reaches the IME and the IME turns ON. If the Henkan key is also set to "IME-On", put it back to "Convert" so that Henkan keeps working as Henkan.
3. Press **Apply to keyboard (ON)**.
4. Check that kasane's tray is running.

The solo press of a thumb key is confirmed when the detection time for simultaneous presses (100 ms by default) passes, or when you release the key.

## DvorakJ-style kana layouts

Japanese input layouts imported from DvorakJ (Tsuki, Shin-Geta, Naginata, AZIK and so on) are sent to the keyboard as a DvorakJ-style kana layout.

A kana layout is a table of keystrokes and outputs. For each combination of the keys typed after prefix keys and the keys pressed together (up to three), it decides which kana to type. Whether keys were pressed together is decided the same way as in DvorakJ: when a key is released, from how long the keys were held at the same time. A key marked with `+` in DvorakJ (a release key) keeps making simultaneous presses with the following keys while it is held (continuous shift).

While Shift is held, the kana layout does not work, so Shift+arrow keys and so on work as usual. DvorakJ's `-shift[` plane is imported as Shift key overrides.

A table can hold up to 128 keys, 254 states after prefix keys, and 8192 entries. One output can use up to 64 steps of key presses and releases.
