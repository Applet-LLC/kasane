# 11. Helper Actions and Per-App Layers

kasane's tray runs actions outside the keyboard, triggered by keys.

- Helper actions: launching programs, opening URLs and files, typing strings (Japanese too), sequences of key input, mouse operations, layer operations, and toggling pause
- Per-app layers: enabling a layer to match the foreground app, or turning remapping OFF for that keyboard (for games and the like)

Both need the tray to be running. Saving the settings does not need administrator rights. When you save with **OK** in the settings dialog, the tray reads them again within a few seconds.

## Two ways to use helper actions

| Method | Contents | Applying to the keyboard |
|---|---|---|
| Assign an action to a key with `HLP(Id)` | When you press the key, the key itself sends nothing, and the tray runs the action | Needed |
| Make a trigger | The tray watches keys such as F13 to F24 (and combinations with modifiers) and runs the action | Not needed |

When the tray is stopped, a `HLP(Id)` key sends nothing. A trigger key passes through as an ordinary key.

## Example: launching Notepad with a key

1. In the editor, click the key you want to launch Notepad with.
2. In the list on the left of the window that opens, choose **Helper actions** and press **New action...**.
3. Set the type to **Launch a program (Launch)**, enter `notepad.exe` as the path, give it a name, and press **OK**. A code such as `HLP(1)` goes into the key.
4. Close the key assignment window with **OK** too, and press **Apply to keyboard (ON)**.
5. When you press that key, nothing is typed and Notepad launches.

![Assigning a helper action](../img/ja/helper-assign.png)

When you press **Helper...** at the bottom of the editor window, the settings dialog opens with the "Helper actions" tab shown.

<a id="helper-tab"></a>
## The "Helper actions" tab

You manage actions and triggers in lists. Choose the target from **This keyboard** and **All keyboards (shared)**.

![The Helper actions tab](../img/ja/helper-tab.png)

| Scope | Where it is saved | When to use it |
|---|---|---|
| This keyboard | `<UniqId>\helper.json` in the settings folder | To run it only on that keyboard |
| All keyboards (shared) | `tray.json` in the settings folder | To run it on every keyboard |

When looking for an action, the per-keyboard settings come first and the shared settings after. The Id of an action is 0 to 65535, and should be a number that does not overlap between this keyboard's and the shared ones.

With **Up** and **Down** below the list of actions, you can change the order of the list. The Id does not change, so `HLP(Id)` assignments stay as they are.

When you **Delete** an action, the key assignments and key overrides that use that `HLP(Id)` are listed in the confirmation. If you leave **Also remove it where it is used** (on by default) as it is, then when you press **OK** in the settings dialog, the key assignments go back to ▽ (transparent), and key overrides whose replacement is that action are disabled (the same as "Deleting, duplicating, and reordering" in [9. Macros, Combos, Tap Dances and Key Overrides](09-advanced.html)).

- Only the keyboard that is open now is checked. When you delete an action that belongs to **All keyboards (shared)**, the assignments on other keyboards cannot be checked.
- When an action with the same Id exists in the other scope, `HLP(Id)` keys keep running that one, so the assignments are not removed.

<a id="helper-kinds"></a>
### Kinds of actions

| Kind | Contents |
|---|---|
| Launch a program (Launch) | Launches a program. For something on PATH such as `notepad.exe`, the name alone is fine. Environment variables such as `%USERPROFILE%` can be used. It does not elevate to administrator |
| Open a URL, file, or folder (Open) | Opens a URL, file, or folder with the associated app |
| Key, text, and mouse actions (Sequence) | Runs steps for keys, strings, waits, the mouse, the wheel, and IME on/off, in order |
| Type text (Text) | Types the string you set as it is. It is appended at the current position of wherever you can type now. A line break is sent as Enter and a tab as Tab. Japanese and symbols are sent as they are. Backslashes and the like have no special meaning. `{date}` and similar become the date or time when you press the key ([Typing the date or time](#helper-datetime)). Up to 900 characters. It types one character at a time with a gap, so long strings take time ([How fast text is typed](#helper-text-speed)). You can also turn the IME off only while typing |
| Control app-managed layers (AppLayer) | The target is the keyboard on which the key was pressed. It works by OR together with IME linking and the foreground-app rules. It enables, disables, toggles, or enables app-managed layers only while the key is held |
| Pause / resume (PauseToggle) | Toggles pause and resume of the tray |
| Priority keyboard on/off (PriorityKeyboard) | Turns the priority keyboard ([13. Settings Dialog](13-settings.html#priority)) on, off, or switches it each time you press. The method and the registered keyboards stay as set in the **Priority keyboard** tab of the settings. The result is shown as a tray notification. It works without being an administrator, but an allowlist can't be switched. Keys on a stopped keyboard do not work, so assign it to a key on a keyboard that can type |
| Cut to end of line (KillLine) | Emacs C-k. Cuts to the end of the line, and chains what you press in succession onto the clipboard |

![Type text](../img/ja/helper-text.png)

<a id="helper-datetime"></a>
### Typing the date or time

In the string of Type text, you can write the placeholders below. They become the date or time at the moment you press the key. You can also write them in a `text` step of the sequence action.

| Placeholder | What is typed |
|---|---|
| `{date}` `{date:short}` | The short date, the same as the Short format in the Windows Region settings |
| `{date:long}` | The long date |
| `{time}` `{time:short}` | The short time |
| `{time:long}` | The long time |
| `{now:format}` | A format you choose. A .NET format string (`yyyy` year, `MM` month, `dd` day, `ddd` weekday, `H` and `h` hour on a 24-hour and 12-hour clock, `mm` minute, `ss` second) |
| `{ampm}` `{AMPM}` | `am` `pm`, or `AM` `PM`. Always typed in English letters, whatever the language setting |

The four standard forms follow the Windows Region settings, including formats you have changed there.

For example, `{now:yyyy-MM-dd (ddd) h:mm}{ampm}` types something like `2026-11-18 (Wed) 9:00am`. The weekday follows the language of the Windows Region format, not the display language of kasane.

If a format is a single character, add `%`, as in `{now:%h}`. Any `{` or `}` that does not match one of the forms above is typed as it is. To type the text `{date}` itself, write `{{date}`. A placeholder with an invalid format is not replaced and is typed as written.

The **Insert date/time** button in the edit window also inserts a placeholder from a list.

<a id="helper-text-speed"></a>
### How fast text is typed

The Type text action and the `Text` step of a sequence type one character at a time, with a gap between characters. Without the gap, some apps, such as the new Notepad, dropped characters or turned them into other characters. The `key` and `vk` steps of a sequence do not get this gap.

You can change the gap and related values on the **Typing speed** tab of the settings dialog.

![Typing speed](../img/ja/settings-typing.png)

| Item | Default | Description |
|---|---|---|
| Jitter | Add | **Add** adds a random 0 to **Jitter range** ms to each gap. **None** keeps the gap constant. The gap never becomes shorter than the value you set |
| Jitter range | 10 ms | The most the jitter adds (1 to 10 ms) |
| Interval between characters | 30 ms | 0 to 300 ms. Shorter is faster, but some apps drop characters |
| Wait before IME operations | 20 ms | 0 to 3000 ms. After typing, waits once before an IME operation (switching or restoring the IME) |

With the default gap, typing takes time. In Notepad, 22 characters took about 1 second, 68 characters about 3 seconds, and 137 characters about 6 seconds (measured without jitter). Jitter makes each gap longer by half the range on average. Even with the gap, Notepad occasionally drops a character (about 1 in 10 runs with 22 characters). Edge and Word process input quickly, so a shorter gap often works there.

#### Wait before IME operations

**Wait before IME operations** is the time to wait until the app has finished processing the typed characters. If the IME is operated right after the characters are sent, the IME takes characters still queued in the app, and problems such as `-` turning into `ー` occur.

When kasane waits, and for how long:

| Situation | Whether it waits, and for how long |
|---|---|
| With "Turn the IME off while typing", when typing ends and the IME is restored | Waits once for the wait time before restoring |
| When "Leave the IME off after typing" is chosen | Does not wait, because the IME is not restored |
| In a sequence, when an `ime` step comes after characters were sent | Waits once for the wait time before that `ime` step. If there is a `delay` in between, that time is subtracted (if the `delay` is longer, it does not wait) |
| In a sequence, when no characters were sent | Does not wait |

The wait **right after** switching the IME cannot be set. After switching, kasane confirms that the IME state has changed (up to 200 ms) and then starts typing. The first character is sent right after that confirmation. The **Interval between characters** starts from the second character.

If characters get garbled, try one of these:

- Make the wait longer.
- Choose **Leave the IME off after typing** for Type text. The IME is not restored, so the wait is no longer needed.

#### The value used for a blank box

**Target** at the top of the tab chooses between settings for this keyboard only and settings shared by all keyboards. A number box left blank uses the value of another setting. Which value is used depends on where the box is. Look at the table from left to right, and the first one with a value written is used.

| Where the box is | Value used when blank (left to right) |
|---|---|
| **Defaults for this scope** at the top (**Target** is **This keyboard**) | The top value in the settings shared by all keyboards → the kasane default |
| **Defaults for this scope** at the top (**Target** is **All keyboards (shared)**) | The kasane default |
| **Per-layer overrides** (**Target** is **This keyboard**) | The override for the same layer number in the shared settings → the top value for this keyboard → the top value in the shared settings → the kasane default |
| **Per-layer overrides** (**Target** is **All keyboards (shared)**) | The top value in the shared settings → the kasane default |

The value used for a blank box is shown faintly inside it. To its right, the range and the kasane default appear (for example, `ms (0–300: default 30)`).

#### The Jitter choice (Add and None)

| State | Choice shown |
|---|---|
| Not touched | The choice used when blank (decided in the same order as the table above) |
| Touched | The one you chose |

Even after you touch it, choosing the same option as the one used when blank puts it back to untouched.

#### Changing it per app

**Per-layer overrides** at the bottom of the tab changes the values for a layer number. They are used while that layer is on. Choose a layer in **Layer** and press **Add** to put it in the list. Select a layer in the list to write its values in the boxes below. You can add as many as you like without pressing **OK** and reopening the dialog. Select a layer in the list and press **Clear this layer's override** to remove it. A layer with no values written is not saved with **OK**. To change them per app, assign a layer to the app with [per-app layers](#app-rules), and write the override for that layer. For example, if you assign layer 8 to Notepad, set layer 8's gap to 30 ms, and set the overall default to 5 ms, only Notepad types slowly. It works the same for layers turned on by the IME link or by hand.

- If several layers are on, the higher layer's values are used. An item not written for that layer comes from the next lower layer (the same as transparency in the keymap).
- Layer numbers are per keyboard. An override written in the shared settings applies to the same layer number on every keyboard.
- The active layers are read from the driver when the key is pressed. If kasane can't connect to the driver, it types without per-layer overrides (one line is written to the log).

<a id="helper-sequence"></a>
### How to write a sequence

Write one step per line. Lines that start with `#` are ignored. In `text`, `\\` is a backslash (in Japanese fonts it is shown as ¥ and can be typed with the ¥ key). `ime` looks at the current state and changes it only when it differs.

```
key LCTL(KC_C)       Press and release a key
down KC_A            Press a key
up KC_A              Release a key
vk IME_ON            Press and release a virtual key (IME_ON, IME_OFF, 0x16, LSHIFT+F1, and so on)
text Hello\n          Type a string (\n is Enter, \t is Tab)
delay 50             Wait (milliseconds, 0 to 10000)
mouse left           Click a button (left, right, middle, x1, x2)
move 10 -5           Move the mouse from its current position
moveto 100 200       Move the mouse to screen coordinates
wheel -120           Vertical wheel (120 is one notch)
hwheel 120           Horizontal wheel
ime off              Turn the IME off (on, off, toggle)
ime off abort        If it fails, stop the rest of this action
```

![Editing the steps of an operation](../img/ja/helper-sequence.png)

With the buttons above the box, you can insert lines (they go in after the line with the cursor).

| Button | Contents |
|---|---|
| **Press a key to insert** | Choose a command (`key`, `down`, `up`), press this button, and then press the key you want to put in. Esc cancels. The Win key and Alt+Tab cannot be captured |
| **Pick and insert...** | Choose a key from the keyboard diagram or a list |
| **Insert mouse action ▾** | Choose a ready-made line for a button click, press, release, move, or wheel. Rewrite the numbers after inserting |
| **Insert IME action ▾** | Choose a line that turns the IME on, off, or toggles it. You can also choose lines with the method fixed |
| **Insert virtual key ▾** | Choose a line for a virtual key meant for the Japanese IME, such as IME ON, IME OFF, Hankaku/Zenkaku, Henkan, and Muhenkan |

A sequence can have up to 2000 steps. Waits are up to 10 seconds each, and up to 60 seconds in total for one action. To hold the mouse button only while a key is pressed (dragging), write `mouse left down` in the sequence, and `mouse left up` in the sequence for the release.

<a id="helper-ime"></a>
### IME on/off

When a Japanese IME is ON, the keys you send with `key` become targets of kana input and conversion. Put `ime off` before a sequence where you want the intended characters to come out. It reads the current state of the IME, and does nothing if it is already OFF. It turns it OFF only when it is ON.

You choose how it is switched with **How to switch the IME** in the **IME link** tab of the settings dialog.

| Choice | How it switches |
|---|---|
| Automatic (default) | The normal tray changes it with IMM32. If that cannot change it, it sends the IME on / IME off keys. When the tray runs as administrator, it sends Alt+Hankaku/Zenkaku first |
| IME on / IME off keys | Sends the IME on key to turn it ON, and the IME off key to turn it OFF. Can be used on a Japanese keyboard layout. No OS setting is needed |
| Henkan / Muhenkan | Sends Henkan to turn it ON, and Muhenkan to turn it OFF. In the Windows settings, in Microsoft IME's "Customize keys and touch", assign IME-On to Henkan and IME-Off to Muhenkan beforehand |
| Toggle with Alt+Hankaku/Zenkaku | Sends Alt+Hankaku/Zenkaku. It is a key that toggles ON and OFF each time, so it is not sent to apps whose current state cannot be read |
| IMM32 | Changes it with IMM32 without sending keys |

The IME on / IME off keys and Henkan / Muhenkan are keys that specify ON or OFF directly. They can also be sent to apps whose current state cannot be read. If the IME does not change after sending the key, it is changed with IMM32.

> If you choose Henkan / Muhenkan without assigning them in Microsoft IME, Henkan works as reconversion. Text you already typed becomes a target of conversion, and the text may change to the converting state. If the IME does not go OFF with Muhenkan, kasane assumes there is no assignment and stops sending Henkan / Muhenkan (one line is left in the log). After you assign them, change **How to switch the IME** to something else and press OK, then set it to **Henkan / Muhenkan** again and press OK, or restart the tray. However, the first time `ime on` runs, it still cannot tell.

**How to send IME keys** on the same tab chooses the path for the keys that switch the IME (Alt+Hankaku/Zenkaku, IME on / IME off, Henkan / Muhenkan).

| Choice | How keys are sent |
|---|---|
| Automatic (default) | When the tray runs as administrator, through the driver. They also reach windows running as administrator. The normal tray sends them with Windows SendInput |
| Through the driver | Always through the driver. If they can't be sent (for example, the tray is not running as administrator), no key is sent. If **How to switch the IME** is Automatic, IMM32 changes it instead |
| SendInput | Always with SendInput. The driver is not used |

Strings (Text) are always sent with SendInput. IME keys sent through the driver and characters sent with SendInput reach the app by different paths, so their order is not guaranteed. In tests with the tray running as administrator (Notepad, Edge, and Word, 10 runs each), no problems from changed order were found even with the wait set to 0 ms. If characters get garbled, try putting IME keys on the same path as characters: set **How to switch the IME** to **IME on / IME off keys** (or **Henkan / Muhenkan**) and **How to send IME keys** to **SendInput**. IMM32 changes the IME at once without sending a key, so this combination uses it only when the key did not change the IME. With `kasane-tray.exe` (default), which has UI access, SendInput keys reach windows running as administrator, whether they are sent from the normal tray or from a tray running as administrator (a test on 2026-11-21). With `kasane-tray-nua.exe`, which does not have UI access, SendInput keys do not reach windows running as administrator. If you switch the IME in administrator windows with that edition, keep **How to switch the IME** on Automatic (IMM32 switches it).

How the current state is read follows **How to get the IME state** in the same tab ([IME Linking and Kana Layouts](10-ime-nicola.html)).

When switching fails, the reason is left in the log (`tray.log`) and the sequence continues. If you add `abort`, as in `ime off abort`, the rest of that action is stopped. When it switches too, one line is left in the log saying which method was used.

With Type text, you can do the same by checking **Turn the IME off while typing** (it is restored when finished). If you choose **Leave the IME off after typing**, it is not restored. Because the IME is not switched again right away, typed characters are not taken by the IME. You can also choose whether to skip typing if that fails. Text sends characters as Unicode, so it is not usually affected by the IME state. Use it when an app garbles the text.

#### When the IME does not switch

In some apps, `ime` cannot switch the IME. In that case, change **How to switch the IME** to something else, or try `vk IME_ON` / `vk IME_OFF` instead of `ime`. You can insert them from **Insert virtual key ▾** (the next section).

Lines written in earlier versions with the method specified (`ime off imm`, `ime on key`, `ime off altkanji`, `ime on tsf`) keep working as they are. They use only the method written, and do not switch to another method even if it fails. When you write new ones, write just `ime off` without the method.

#### Sending with a virtual key (vk)

The IME ON and IME OFF keys (Microsoft's `VK_IME_ON` and `VK_IME_OFF` for Japanese keyboards) cannot be sent with `key`, because they are keys without a scan code. Send them with `vk`.

```
vk IME_ON            The key that turns the IME ON
vk IME_OFF           The key that turns the IME OFF
vk KANJI             Hankaku/Zenkaku (the toggle key)
vk LSHIFT+F1         Join modifiers with +
```

Unlike `ime`, `vk` does not read the current state of the IME. It just sends the key. The name works with or without `VK_`. You can also write letter keys (`A` to `Z`), numpad keys (`NUMPAD4`, `ADD`, and so on), `F1` to `F24`, arrow and editing keys (`LEFT`, `HOME`, `DELETE`, and so on), and volume and media keys (`VOLUME_UP`, and so on) by name. Digit keys (`0` to `9`) are written with `VK_`, like `vk VK_4` (`4` without `VK_` is read as a number). Other keys can be written as numbers too (`vk 0x70`). To separate press and release, use `vkdown` and `vkup`.

#### Limitations

IME on/off may not work. It depends on the combination of the IME and the app.

- **Some apps cannot have their IME switched.** IMM32 operations do not reach apps that have no IME window, or apps that do not respond. When switching fails, the reason is left in the log (`tray.log`). When IMM32 does not work, it tries again with the IME keys, but if it still does not change, try `vk` above.
- **Whether input reaches windows running as administrator depends on the kind of tray.**
  - `kasane-tray.exe` (default), which has UI access: strings, `key`, and IME keys all arrive. It is the same for the normal tray and for a tray running as administrator (a test on 2026-11-21).
  - `kasane-tray-nua.exe`, which does not have UI access: strings, `key`, and IME keys do not arrive. Only the IME on/off itself can be switched, with IMM32.
  - In an earlier test (2026-11-02), even the tray with UI access sometimes failed to deliver some of `key`, `vk`, and strings (for example, with `key A` followed by `key F24`, only F24 arrived). In the 2026-11-21 test, the same sequence delivered `a` 10 out of 10 times, and the reason for the difference has not been investigated. If input does not arrive, keep **How to switch the IME** on Automatic and switch with IMM32.
- **The "restore" of Text cannot be confirmed in some apps.** In apps where the IME state cannot be read, it cannot be confirmed whether the IME was put back to its original state after typing.
- We have confirmed it with Microsoft IME. We have not confirmed other IMEs such as Google Japanese Input.

In every case, even if switching the IME fails, the sequence or the string itself continues to run (when you add `abort`, the rest of that action is stopped).

## Example: sending a string from Ctrl+F1 with a trigger

With "modifier + key", you run a sequence you decided. Applying is not needed.

1. Open **Settings...** at the bottom of the editor window, and press **Add...** under **Triggers** in the **Helper actions** tab.
2. If needed, give it a **Name** (it appears in the list and in the assignment list). Specify `KC_F1` as the key and **Ctrl** as the modifier.
3. Set the type to **Key, text, and mouse actions (Sequence)**, and write what you want to send in the steps (for example, `text Hello`). Press **OK**.
4. When you press Ctrl+F1, the sequence runs. Ctrl+F1 itself does not reach the app.

![Editing a trigger](../img/ja/helper-trigger.png)

While it runs, the Ctrl you are holding is hidden from the OS. Ctrl is not applied to the output, so it does not turn into another shortcut such as Ctrl+A. When it finishes, if you are still holding Ctrl, it is put back to the held state.

When you want to use Ctrl inside the sequence, write it in the steps, like `key LCTL(KC_C)`. When you want to send the held modifiers without hiding them, check **Send held modifier keys while running** in the trigger's editing window.

<a id="trigger-notes"></a>
### Triggers and key assignments

A trigger is not a key assignment. It is a key that the tray watches with a keyboard hook. If you tie `KC_F13` to a trigger, prepare a key on the keyboard that sends F13. If there is no physical F13 key, assign `KC_F13` to another key (you can choose it in **Basic** and other categories of the key assignment window).

In the editor's keyboard diagram, you can tell them apart by these marks.

- **H**: a key whose assignment is `HLP(Id)`. The name and contents of the action appear when you hold the mouse over it.
- **T**: a key whose sent key has a trigger. The name and contents of the trigger appear.

### Notes on triggers

- When there is even one trigger, the tray uses a keyboard hook. A key that matches no longer reaches the app. Keys you do not normally use, such as F13 to F24, are suitable.
- Modifiers match only when they exactly agree with what is held, with nothing extra or missing. Left and right are not distinguished.
- With Alt or Win, the menu or Start may open when you release the key alone. When a sequence hides and restores modifiers, an input with no assigned key (scan code 0x74) is put in between to prevent this. For other actions, the combination of Shift and Ctrl is recommended.
- If you choose F16 in a trigger that includes Win, a slide-to-shut-down screen may appear in some environments. When you use Win, choose another key, such as F13 to F15 or F17 to F24.
- For a sequence whose trigger modifiers include Alt or Win, input that presses and releases scan code 0x74 once is sent to the app before and after the run. This key has no virtual key and types nothing, so it does not match any shortcut. Triggers with only Ctrl and Shift do not send it. If you do not want it sent, check **Send held modifier keys while running**.
- A modifier key that a sequence hid is not pressed again until 600 ms have passed since it was released. This keeps software that starts on a double press of Ctrl (such as Clibor) from seeing a double press. During that time, if you press another key right after the trigger while still holding Ctrl, Ctrl is not applied to that key (Ctrl+C types `c`). If this is a problem, check **Send held modifier keys while running**. You can change this time with **Re-press wait** on the Timing tab of the settings dialog (default 600, 0 for no wait). The helper cannot tell which keyboard pressed the trigger, so it uses the longest value among the connected keyboards. If you set Clibor's double-press interval for Ctrl longer than 500 ms, set this wait longer than that.

## Pausing and resuming with a key

You can do the same as **Pause** in the tray menu with one key.

1. In the **Helper actions** tab of **Settings...**, make an action with the type "Pause / resume".
2. Tie a key such as F13 to it with a trigger.

A trigger works even while paused, so you can resume with the same key. If you assigned it to a key with `HLP(Id)`, keyboard remapping stops while paused, so you cannot resume with the same key.

While paused, only toggling pause works.

## Cut to end of line (Emacs C-k)

If you set the type to "Cut to end of line", you can make a key that behaves like Emacs C-k. There are no items to set.

1. In the **Helper actions** tab of **Settings...**, make an action with the type "Cut to end of line".
2. In the replacement of a **Key override**, write that action's `HLP(Id)`. For example, make the replacement of Ctrl+K `HLP(Id)`.
3. Press **Apply to keyboard (ON)**.

It behaves as follows.

- It sends Shift+End and Ctrl+X to cut to the end of the line. The cut string goes to the clipboard.
- If you press Ctrl+K in succession, the cut strings are joined into one. Ctrl+Y (paste) puts them all back together.
- When you press it at the end of a line, it joins the line break and sends Delete. The next line comes up.
- In apps where the cut also takes the line break (such as browser text fields), it does not add the line break to the chain, and sends Enter and ← to restore it.
- Chaining ends when you press a key other than Ctrl+K, when the foreground window changes, when other content goes onto the clipboard, and after 60 seconds.
- The Ctrl you are holding is hidden from the app only during the action. If it were not hidden, Shift+End would become Ctrl+Shift+End and select to the end of the document.

Notes on using it.

- The tray must be running. When it is stopped, that key sends nothing.
- From the first time you use it, the tray watches real key input. This is to know whether a key other than Ctrl+K was pressed, and the contents of keys are not recorded.
- We have confirmed it in common apps such as Notepad. In apps such as VS Code, which cut the whole line when nothing is selected, the behavior does not match. Support for changing the behavior per app is still to come.

How to put this action into the Emacs-style setup examples is in "Making Ctrl+K behave like Emacs" in `samples\emacs\EMACS-KEYBINDINGS.en-US.md` (in the installation folder).

<a id="app-rules"></a>
## Per-app layers

Depending on the foreground app, this enables app-managed layers automatically, or turns remapping OFF for that keyboard (for games and the like). You set it in the **Per-app layers** tab of the settings dialog.

![The Per-app layers tab](../img/ja/apprules-tab.png)

### Example: changing layers only in a specific app

1. Open the **Per-app layers** tab of **Settings...**.
2. Choose the target (this keyboard, or all keyboards shared) and press **Add...**.
3. With **Choose from running apps...**, choose the window of the target app. The exe name goes in.
4. Check the layers to enable (0 to 15). If you want to stop remapping for a game or the like, check **Turn remapping OFF**. Press **OK**.
5. Close the settings dialog with **OK** too, and it is saved. The layer is turned on only while that app is in front.

![Foreground app rule](../img/ja/apprules-editor.png)

![Choose from running apps](../img/ja/apprules-picker.png)

Rules are checked from the top, and the first one that matches is used. The rules of **This keyboard** are checked before the rules of **All keyboards (shared)**. You can change the order with **Up** and **Down**. If none matches, the "default" rule is used.

| Condition | Contents |
|---|---|
| exe | The exe file name (`code.exe`). When it contains `\`, it is compared with the full path |
| Path, Title | A regular expression for the exe's full path and for the window title (a partial match, not case-sensitive) |
| Class | The window's class name (exact match) |
| FocusClass | The class name of the window that is receiving keys (exact match) |
| Text selection | Choose **Any**, **Selected**, or **Not selected** (see "Switching on text selection" below) |
| Input language | The Windows input language. Check the installed languages you want (see "Switching on the input language" below) |
| Same matching as nodoka | A regular expression against the same string as nodoka's `window` (exe full path:class:…:focus class, or exe full path:title:…). If you check **Nodoka conditions: either one is enough**, it matches when either the class or the title matches (otherwise, both) |

A rule with **Default rule** checked is used when no rule matches. The conditions you specify match when all of them match. Empty items are not looked at. A rule with no conditions specified is not used. The layers you enable overlap with other layers, such as IME linking, separately.

Even if the tray crashes, a keyboard whose remapping was turned OFF goes back ON at the next start. While paused, this OFF switching is not done.

<a id="input-language"></a>
### Switching on the input language

With **Input language**, you can switch layers to follow the Windows input language (the one Win+Space changes). Use it, for example, to type what is printed on a Japanese keyboard even while the input language is English. If you leave the app conditions empty, the rule works in every app.

The languages installed on this PC are listed under the box. Checking one puts it in the box. If you choose two or more, any one of them is enough to match. For a language that is not on this PC, type it in the box.

| Form | Example | What it matches |
|---|---|---|
| 4 digits (language ID) | `0411` | Every layout of that language |
| 8 digits (input locale identifier, HKL) | `04110411` | Only that layout of that language |

- It takes about 0.1 seconds for a language change to reach the layers.
- Only the input language is looked at. To switch on whether the IME is on or off, use the settings in [10. IME Linking and Kana Layouts](10-ime-nicola.html).
- Examples for using Japanese and English keyboards as printed are included ([14. Export and Import](14-import-export.html#locale-samples)).

### Switching on text selection

With **Text selection**, you can switch layers depending on whether text is selected. For example, you can use different assignments only while something is selected. The tray only checks whether there is a selection; it does not read the selected text. If no rule uses this condition, nothing is checked.

- Detection has been confirmed in Notepad (Windows 11), Windows Forms text boxes, multi-line input fields in Edge and Chrome, and Word. The VS Code editor cannot be detected. Apps that cannot be checked count as "Not selected".
- A window running as administrator can be checked only with `kasane-tray.exe` (with UI access).
- It takes about 0.1 seconds for a change in selection to reach the layers. A key pressed in that time is handled with the layer from before the change.
- The check is made again after you use the keyboard or mouse. If an app changes the selection by itself, the change is not reflected until your next action.

## When it works, and its limits

- When a window running as administrator is in front: `kasane-tray.exe`, which starts automatically at sign-in, runs with UI access rights, so both key input and sent input arrive. They do not arrive in these cases.
  - When you use the edition without UI access (`kasane-tray-nua.exe`), or a development build
  - When the secure desktop is in front, such as a UAC confirmation screen
  - When you started the tray from a program other than Explorer (autostart at sign-in, the Start menu, double-click), such as Command Prompt. No error appears, but it runs without UI access. Start it from Explorer, or sign in again. When you use administrator protection, UI access is also attached when it is started by the task the installer makes.
- A tray whose signature is not trusted, or that is placed outside `Program Files`, fails and shows nothing when started from Explorer. This does not happen when installed with the signed installer. In that case, start `kasane-tray-nua.exe` in the same folder.
- Actions are not run while the lock screen is shown, while switching users, or while another session is active.
- Relative mouse movement (`move`) is affected by Windows pointer acceleration. Use `moveto` when you want to decide the position.
- A `HLP(Id)` press older than 5 seconds is discarded. This is so that keys from while the tray was stopped do not fire all together later.

## When it does not work

1. Check that the tray is running, by the icon in the notification area.
2. Check that there is an action for the `Id` of `HLP(Id)`. The key assignment window shows a warning.
3. For a `HLP(Id)` key, check that you pressed **Apply to keyboard (ON)**.
4. Check whether `tray.log` in the settings folder shows a load failure.
