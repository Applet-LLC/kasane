# 9. Macros, Combos, Tap Dances and Key Overrides

With **Macros...**, **Combos...**, **Tap dances...**, and **Key overrides...** at the bottom of the editor window, you make more complex actions. These four kinds of actions are processed by the driver, so they work even when the tray is not running.

| Feature | Contents |
|---|---|
| Macro | Types a sequence of keys in order. Up to 128 (0 to 127). One macro can have up to 64 steps |
| Combo | Sends another key when two keys are pressed together. Up to 16 |
| Tap dance | Changes the action by the number of taps or a long press. Up to 16 (0 to 15) |
| Key override | Replaces a combination of modifiers and a key with another key or action. Up to 128 (0 to 127) |

**Debounce...** fixes a key that has started to type twice when you press it once ([Debounce](#debounce)).

In the "Features" tab of the settings dialog, you can turn off features you do not use ([13. Settings Dialog](13-settings.html)). Even if you turn one off, the contents of the definitions are not deleted.

You can also start from a key in the keyboard diagram. With **Combo**, **Key override**, and **Macro / Tap dance** in the key assignment window, or with the key's right-click menu, you can open the definitions that involve that key, or make a definition that includes that key ([8. Assigning Keys](08-key-assign.html#combo-keyoverride)).

<a id="editors-common"></a>
## Operations common to the editing windows

All four editing windows can be kept open at the same time. The windows open slightly offset from each other. If you try to open the same window again, the one that is open comes to the front.

The buttons at the bottom of a window are, from the left, as follows.

| Button | Contents |
|---|---|
| **Apply** | Reflects the changes in the project without closing the window |
| **OK** | Reflects the changes and closes |
| **Cancel** | Closes without reflecting. Esc does the same |

If you close without pressing **Apply** or **OK**, the edits in that window are discarded. To send the changes to the keyboard, press **Apply to keyboard (ON)** in the editor afterward.

The list on the left shows the definitions in the form `number: name — contents`. In the **Name (optional)** box at the top of the right side, you can give an easy-to-recognize name. The name is used only in the display and in exported files, and has nothing to do with how it works. You can put just a name on a number whose contents are empty. A number with only a name stays unused, and is not applied to the keyboard until you put contents in it.

Press **×** at the right of a key code box to empty that box.

<a id="list-ops"></a>
### Deleting, duplicating, and reordering

The buttons below the list act on the number shown on the right. None of them go into the project until you press **Apply** or **OK**.

| Button | Contents |
|---|---|
| **Delete** | Removes the contents and the name and makes it unused again. A confirmation appears |
| **Duplicate** | Copies the contents and the name to an unused number. " (copy)" is added to the name |
| **Up**, **Down** | Swaps with the previous or next number. Combos and key overrides only |

- Macros and tap dances are assigned to keys by number as `MACRO(n)` and `TAPDANCE(n)`, so their numbers cannot be moved. Even if you delete one, the later numbers are not closed up. The reorder buttons do not appear either.
- Combos and key overrides are not used by number from anywhere else, so when you delete one, the later numbers move up by one. Key overrides are matched starting from the smallest number, so you can change which takes priority by reordering.
- A duplicated combo uses the same keys as the original, so it is disabled. Change the keys, then clear the **Disable** check.

When you delete a macro or tap dance, if there are places that use that number, a list appears in the confirmation. What is checked is all layers of the keymap, the outputs of combos, each box of tap dances, and the replacements of key overrides. If you leave **Also remove it where it is used** (on by default) as it is, they are removed as follows.

| Where it is used | How it is removed |
|---|---|
| A key assignment | Goes back to ▽ (transparent). On layer 0, the key works as its legend |
| A tap dance box | Becomes empty (no action). A tap dance whose four boxes are all empty becomes unused |
| The output of a combo, the replacement of a key override | That definition is disabled (its contents are kept) |

If you clear the check, the places that use it stay as they are, and pressing that key does nothing. Deleting a helper action uses the same confirmation ([11. Helper Actions and Per-App Layers](11-helper-apprules.html)).

### Disabling a definition

When you want to keep what you wrote but not apply it to the keyboard, check **Disable** on the right. The row in the list shows `[Off]`. If you clear the check, it is applied again.

- When you press **Apply to keyboard (ON)**, disabled definitions are not sent to the keyboard. A definition that is already on the keyboard is removed.
- The contents of a disabled definition are not validated. Even half-written, it does not stop applying. It is validated when you clear the check.
- You cannot check it on a number whose contents are empty.
- If a disabled macro or tap dance is used from a key assignment (`MACRO(n)`, `TAPDANCE(n)`) or from a combo's output, you are told "it is disabled" when you apply. Pressing that key does nothing.
- The keys of a disabled combo can be used in other combos.
- The buttons at the bottom of the editor also show the number of disabled ones (`Macros(2・1 off)...`). Disabled combos and key overrides do not get the **C** and **R** marks in the keyboard diagram.
- The disabled setting stays in the settings file and in exported files. If you read the settings back from the driver, definitions that were disabled do not come back (because they are not in the driver).

<a id="macro"></a>
## Macros

With **Macros...**, you make a sequence of keys to type in order. A macro you made runs when you assign `MACRO(n)` to a key.

![Editing a macro](../img/ja/macro-editor.png)

- In the macro contents box, line up key codes separated by spaces (for example, `KC_H KC_I`). You can also write keys with modifiers, such as `LCTL(KC_C)` (`C(KC_C)` is the same; Ctrl+Shift+T is `LCTL(LSFT(KC_T))`).
- One macro can have up to 64 steps. One key uses 2 steps, and each modifier uses 2 more steps.
- A macro waits 15 milliseconds after each step. A macro of 32 steps (16 lowercase letters) takes about 0.5 seconds. This is because some apps, such as Notepad in Windows 11, drop characters when keys arrive with no gap. If characters are still missing, increase **Macro interval** on the Timing tab of the settings dialog ([13. The Settings Dialog](13-settings.html)).
- Keys you type while a macro is running go in after the macro finishes, in the order you typed them.
- Holding the key repeats the macro, but the next round does not start until the previous one has finished.
- **Press to enter** keeps capturing. Each key you press is added after the previous key, with a space between. Esc, or pressing the button again, ends it.
- **Pick...** adds to the end of the box with **Add**. You can keep choosing with the window open. End with **Close**.

### Text macros

When the characters to type are fixed, such as an email address, set **Mode** to **Text** and write the characters as they are (for example, `user@example.com{KC_ENTER}`). Written as keys, `@` is `KC_LBRACKET` on a JIS layout and `LSFT(KC_2)` on a US layout. As text, you do not have to care about the layout.

- You can mix keys into the text by wrapping them in `{}`, such as `{KC_ENTER}` or `{LCTL(KC_V)}`. **Press to enter** and **Pick...** insert the key with `{}` at the cursor. A line break becomes Enter, and a tab character becomes the Tab key.
- The characters are translated into keys by the **Text layout**, and sent to the keyboard when you apply. The **Text layout** is a setting for the whole keyboard. Choose **Auto** (JIS if the layout name contains `jp`, otherwise US), JIS, US, or a layout you added. How to add a layout is in section 3.10 of [CONFIG-REFERENCE.md](https://github.com/Applet-LLC/kasane/blob/main/docs/CONFIG-REFERENCE.md).
- The window shows the resulting keys and the number of steps used (up to 64). A character that needs Shift uses 4 steps, and one that does not uses 2.
- A character that is not in the layout (kana, kanji, and so on) cannot be typed, and applying fails with an error.
- Switching the **Mode** converts the contents. Keys to text turns keys that produce a character into that character and leaves the rest as `{KC_…}`. Text to keys translates with the text layout.
- There are limits. If you start the macro while holding Shift, Shift also applies to characters that do not need it. With CapsLock on, upper and lower case letters are swapped. With the IME on, the input goes to the IME, so turn Japanese input off. The literal text `{KC_A}` cannot be written.

### Putting in MACRO(n)

You can put in `MACRO(n)` without typing the number.

- Press **Macro...** to the right of an input box that can take `MACRO(n)` (a combo's "Output key", each tap and the hold of a tap dance, the replacement of a key override), and a list of "number: name — contents" appears. When you choose one, `MACRO(n)` goes in.
- Another way: keep the macro window open, click once in the input box you want to fill in another window, and double-click a row of the list in the macro window. The button **Insert MACRO(n) into the field in the other window** does the same. It goes into the input box you clicked last.
- There are two aids so that you do not forget to put it in. When you changed the macro's contents and have not put it in yet (you clicked the target input box, and that box does not contain `MACRO(n)`), the **Insert MACRO(n) into the field in the other window** button stands out in bold and in color. If you press **OK** in that state, you are asked whether to put it in before closing. The buttons are **Insert and close**, **Close without inserting**, and **Don't close**. The same goes for `TAPDANCE(n)` in the tap dance window.

<a id="combo"></a>
## Combos

With **Combos...**, you assign another key to a simultaneous press of two keys.

![Editing a combo](../img/ja/combo-editor.png)

- Choose **Key 1** and **Key 2** from the list. Only two keys can be the target of a simultaneous press.
- One key can be used in only one combo. The keys of a disabled combo can be used in other combos.
- Combos act on physical keys, so they work the same on every layer.
- For **Output key**, besides an ordinary key, you can specify a key with modifiers such as `LCTL(KC_Z)` (while held), or `MACRO(n)` (once when the combo is recognized).
- The keys that are the target of a combo get a C mark in the keyboard diagram.
- The time within which presses count as simultaneous (ComboTerm) can be changed in the "Timing" tab of the settings dialog.

<a id="tapdance"></a>
## Tap dances

With **Tap dances...**, you assign a different action to each of **Single tap**, **Hold**, **Double tap**, and **Triple tap**. Each box has the buttons **Press to enter**, **Pick...**, and **Macro...** at its right. A tap dance you made runs when you assign `TAPDANCE(n)` to a key.

![Editing a tap dance](../img/ja/tapdance-editor.png)

- For the single, double, and triple taps, besides an ordinary key, you can specify a key with modifiers such as `LCTL(KC_C)`, `MACRO(n)`, or a layer switch: `TO(n)`, `TG(n)`, `DF(n)`, or `OSL(n)`.
- For the hold, you can specify a modifier such as `MT(MOD_LCTL,KC_NO)`, a layer such as `LT(1,KC_NO)`, and also a key with modifiers (while held), `LM(1,MOD_LCTL)`, and `MACRO(n)` (once when the hold is recognized). The tap-side key of `MT` and `LT` is not used.
- `TO(n)`, `TG(n)`, `DF(n)`, and `OSL(n)` in the hold run once when the hold is recognized. Releasing the key does not undo them.
- The **Single tap** action is delayed by TapDanceTerm, until it is clear that no second tap is coming. If you press another key during the wait, the tap is settled right away, and the other key is typed on the layer you switched to.
- Switching layers from a tap dance needs driver version 1.04 or later.
- `MO(n)` cannot be used for the hold (applying gives an error). To enable layer n only while the key is held, use `LT(n,KC_NO)`. The layer turns on when the hold is recognized and turns off when you release the key.
- The hold is recognized when you press another key while holding the tap dance key, or when TapDanceTerm has passed. A key you pressed before that does not get the layer.
- A box left empty (or `KC_NO`) means "no action". Nothing happens for that number of taps or that hold. If you empty all four boxes, that number becomes unused.
- The tap interval and the time for detecting a hold (TapDanceTerm) can be changed in the "Timing" tab of the settings dialog.
- In the tap dance window too, double-clicking a row of the list (or the button **Insert TAPDANCE(n) into the key assignment field**) puts `TAPDANCE(n)` into the key code box of the key assignment window. `TAPDANCE(n)` is an action you assign to a key, so the only place to put it is the key code box of the key assignment window.

<a id="key-override"></a>
## Key overrides

With **Key overrides...**, you replace a combination of modifiers and a key with another key. You enter three things: **Modifiers**, **Key**, and **Replace with**. For the modifiers, you can write several, like `MOD_LCTL|MOD_LSFT`. You can also enter them with the **Shift**, **Alt**, **Ctrl**, and **Win** check boxes at the right of the box (the check boxes and the box are linked: checking adds the left-side modifier, and clearing removes both the left and the right). The replacement happens when all of them are held (left and right are not distinguished).

![Editing a key override](../img/ja/keyoverride-editor.png)

| Example | Setting | Result |
|---|---|---|
| Make Shift+BS into Delete | Modifiers `MOD_LSFT`, key `KC_BSPACE`, replace with `KC_DELETE` | Shift+BS becomes Delete |
| Use a keyboard with US legends on Windows set to JIS | Modifiers `MOD_LSFT`, key `KC_2`, replace with `KC_LBRC` | Shift+2 gives @ |

### The order in which a key override applies

A key override applies after key assignment. First, the assignment of the active layer is applied to the key you pressed, and the output key is decided. Next, that output key, together with the modifiers you are holding, is compared with the key override definitions. If one matches, its replacement is sent.

So in the **Key** field of a key override, you write not the physical key, but the key that comes out after assignment. For example, when `LALT(KC_ZKHK)` is assigned to Caps Lock, to override Shift+Caps Lock you write `KC_ZKHK`, not `KC_CAPSLOCK`, in the **Key** field (see Example 6 in [12. Recipes](../ja/12-recipes.html#recipe6)).

Because the comparison happens after assignment, the original physical key is not distinguished. A different physical key that produces the same output key will match the same key override. This is where it differs from a combo, which works on physical keys. To tell the keys apart, use "Matching the physical key you press" below.

- If you empty all three boxes, that number becomes unused.
- While the replacement is in effect, the condition's modifiers are temporarily released. If you write something like `LSFT(KC_X)` as the replacement, that modifier is applied.
- You can also specify `MACRO(n)` as the replacement. It runs the macro once when the key is pressed (only when the macro feature is ON). If you check **Repeat the macro while the key is held**, it repeats with each auto-repeat.
- As the replacement, you can also specify layer actions (`OSL(n)`, `TG(n)`, `TO(n)`, `DF(n)`), helper actions (`HLP(n)`), and mark mode (`MARK(on)`, `MARK(off)`, `MARK(toggle)`). No key is sent, and it is handled the same as when you put the same action in a key assignment. The condition's modifiers are not released. Example: if you make Ctrl+X into `OSL(1)`, only the next one key you press uses the assignment of layer 1.
- `MARK(on)` enters Emacs-style mark mode (`MARK(off)` ends it, and `MARK(toggle)` switches). While it is on, the movement keys (←↑→↓, Home, End, PageUp, PageDown) get Shift, and the selection grows with each movement. If you press a key other than a movement key or a modifier, it ends after sending that key. It also ends when the foreground window changes (while the tray is running). Example: make Ctrl+Space `MARK(on)`.
- If you add a layer number (0 to 15), as in `MARK(toggle,2)`, that layer is also enabled only while the mark is on. For example, if you assign `MARK(off)` to Esc on layer 2, Esc ends the mark only while the mark is on (Esc is not sent then).
- If you put a key with modifiers such as `LCTL(KC_S)` on the layer you switched to with `OSL(n)` or the like, the output key (Ctrl+S in this example) may hit another key override. To avoid that, assign `MACRO(n)` to that key.
- `MO(n)`, `LT(n, kc)`, `KC_NO`, and the like cannot be used as a replacement.
- With an old driver (one that supports only 32 key overrides), the 33rd and later, and replacements that are layer actions or helper actions, are not applied.
- Key overrides work only while the layer map of that keyboard is ON. On a keyboard that has no layer map (one you have not applied with **Apply to keyboard (ON)**) or one you have turned OFF, key overrides do not work even if you set them.
- A key override with **Active layers** needs driver 1.03 or later. With an older driver, applying it gives an error. The condition is never ignored so that the override works on all layers.

### Matching the physical key you press

If you set **Match by** to **The physical key you press**, the override is matched against the key you press itself instead of the key sent after assignment. In the **Key** field, write the original key code of that key (such as `KC_EQUAL` or `SC_000D`).

Use this when two physical keys send the same key and you want to override only one of them. For example, suppose you use a JIS keyboard on Windows with the US input layout. If you assign `LSFT(KC_6)` to the `^` key, that key and the number 6 key both send `KC_6`. To make Shift give `~` on the `^` key and `&` on the 6 key, create these two.

| Modifiers | Key | Match by | Replace with |
|---|---|---|---|
| `MOD_LSFT` | `KC_EQUAL` (the `^` key) | The physical key you press | `LSFT(KC_GRAVE)` |
| `MOD_LSFT` | `KC_6` | The key sent after assignment | `LSFT(KC_7)` |

- When both kinds match, the override matched by the physical key comes first.
- It works when an ordinary key or a key with modifiers is assigned to the key, or when the assignment is unchanged. It does not work on keys assigned `MO(n)`, `LT(n, kc)`, `MACRO(n)`, `KC_NO`, and the like.
- It needs driver version 1.04 or later. With an older driver, applying it gives an error.
- An older kasane that does not support this feature cannot import the exported file.
- If you go back to an older kasane after using this, the override is treated as one matched by the key sent after assignment. Disable such overrides before going back.

### Limiting the layers where an override works

A key override works only while one of the layers you check in **Active layers** is on. If you check no layer, it works on all layers (the same as before). If you check several layers, it works while any one of them is on.

- A layer being "on" is about the layers that currently affect input, not the layer you have selected in the keyboard picture. This covers layer 0, layers turned on with `MO` or `TG`, and layers turned on by an per-app layer rule.
- When several key overrides match the same key and modifiers, only one works. It is chosen as follows.
  1. An override matched by the physical key comes before one matched by the key sent after assignment.
  2. An override with active layers comes before one without.
  3. Among overrides with active layers, the one whose condition is the higher-numbered layer among the layers that are on comes first.
  4. If that still does not decide it, the override with the lower number comes first.
- The R mark at the lower right of a key shows only while you view the condition layer. The assignment list shows "(while layer 3 is on)".

### Example: switch sheets only in Excel, with Ctrl+L and Ctrl+;

This lets you switch Excel sheets (Ctrl+PageUp is the left sheet, Ctrl+PageDown is the right sheet) with Ctrl+L and Ctrl+; as well. Outside Excel, Ctrl+L and Ctrl+; keep their original behavior.

1. Make layer 3 with **+ Add** (all keys can stay ▽).
2. Open **Key overrides...** and make the next two. For both, check only layer 3 in **Active layers**. Press **OK**.

   | Modifiers | Key | Replace with | Active layers |
   |---|---|---|---|
   | `MOD_LCTL` | `KC_L` | `LCTL(KC_PGUP)` | 3 |
   | `MOD_LCTL` | `KC_SCLN` | `LCTL(KC_PGDN)` | 3 |

3. On the **Per-app layers** tab of **Settings...**, add a rule that turns layer 3 on when the exe is `EXCEL.EXE` ([11. Helper actions and per-app layers](11-helper-apprules.html)).
4. Press **Apply to keyboard (ON)**.
5. With Excel in front, press Ctrl+L to move to the left sheet. In Notepad and the like, Ctrl+L keeps its original behavior.

Layer 3 is empty, so other key overrides such as Ctrl+N and Ctrl+P keep working in Excel. This differs from adding Ctrl with a layer key (`LM`), because nothing adds Ctrl here.

It is processed by the driver, so it works even when the tray is not running.

1. With **Macros...**, make a macro with the contents you want (for example, macro 0).
2. In the "Features" tab of **Settings...**, check that macros and key overrides are ON.
3. Open **Key overrides...**, specify `MOD_LCTL` as the modifier, `KC_F1` as the key, and `MACRO(0)` as the replacement, and press **OK**.
4. Press **Apply to keyboard (ON)**.
5. When you press Ctrl+F1, macro 0 runs once. Ctrl+F1 itself does not reach the app.

Only during the run, the Ctrl you are holding is released from the OS, and if you are still holding it when it ends, it is put back. This is so that Ctrl is not applied to the macro's output. If you want to use Ctrl inside the macro, write it in the macro's contents, like `LCTL(KC_C)`.

When Alt or Win is the condition, an input with no assigned key (scan code 0x74) is inserted in between so that the menu or Start does not open.

A modifier key that was released is not pressed again until 600 ms have passed since it was released. This keeps software that starts on a double press of Ctrl (such as Clibor) from seeing a double press. If you press another key in that time, the modifier is pressed again just before that key. You can change this time with **Re-press wait** on the Timing tab of the settings dialog (default 600, 0 for no wait). If you have lengthened Clibor's double-press interval for Ctrl, set it longer than that.

If you keep holding the key, the macro does not repeat by default. If you want it to repeat, check **Repeat the macro while the key is held**, which appears when the replacement is `MACRO(n)`.

When the macro feature is OFF, this replacement does not work, and Ctrl+F1 reaches the app as it is.

> If you want to run a procedure that includes strings, waits (delays), or mouse operations with Ctrl+F1 in the same way, use a helper action trigger ([11. Helper Actions and Per-App Layers](11-helper-apprules.html)). However, the tray must be running.

<a id="debounce"></a>
## Debounce

When a key switch wears out, pressing the key once can type it twice (chattering). If you register that key with **Debounce...**, the driver drops a press that comes too soon after the key was released. This needs driver version 1.04 or later.

![Editing debounce](../img/ja/debounce-editor.png)

1. Open **Debounce...** and select an unused number.
2. In **Key**, choose the key that types twice.
3. In **Time**, enter a value from 5 to 200 in milliseconds. You can leave the default, 30, to begin with.
4. Press **OK**, then **Apply to keyboard (ON)**.

You can register up to 16 keys. The same key cannot be registered in two numbers. Keys you have not registered behave as before.

### Choosing the time

After you apply it and use the keyboard for a while, open this window again. **Dropped** shows something like "12 times (shortest interval 8.5 ms)". Press **Refresh** to read it again.

- If the key still types twice, increase the time by 10.
- If the key types only once when you quickly press it twice, reduce the time.
- If the count does not go up, the double typing may have another cause.

The count returns to 0 when you apply a different key or time, and when the keyboard is reconnected.

### Things to know

- If chattering happens at the moment you press the key, the key is treated as released even while you hold it. It returns to being held when the keyboard's auto-repeat starts (usually 0.25 to 1 second later). If you register Shift or Ctrl, the modifier may not work during that time.
- It keeps working while remapping is stopped with **OFF** and after an emergency release. To stop it, check **Disable** for that number or delete the entry, and apply again.
- It looks at the physical key you press, not the key assigned on a layer.
- It cannot be used for the Pause key.
- It does not repair the switch. If a longer time does not help, consider having the keyboard repaired or replaced.
