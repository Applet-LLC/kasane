# 3. License Activation

kasane lets you use remapping once you enter a license key. There are four kinds of keys, and you enter any of them in License Manager, in kasane installed by the same installer. The kind of key decides what you can use and how the license is checked.

| | Free | Trial | Subscription | Pro (one-time purchase) |
|---|---|---|---|---|
| Features | All, but all keyboards use the same settings | All | All | All |
| License check | At startup and about every 24 hours | Only at activation | At startup and about every 24 hours | Only at activation |
| Expiry | While the checks keep succeeding | 6 days | While the subscription continues | None |
| Without a network connection | Usable for up to 7 days after the last check | Usable until it expires | Usable for up to 7 days after the last check | Always usable |

## Opening License Manager

- It opens automatically, just once, when you sign in after the restart that follows installation.
- To open it later, choose **kasane License Manager** in the `applet` folder of the Start menu, or right-click the tray icon and choose **License**.

In the list at the top right, you can choose the display language, Japanese or English.

## Entering the license key

You can find the license key in the email from your Gumroad purchase (or download), or in your Gumroad library.

![Entering the license key](../img/ja/license-input.png)

1. Paste or type the key in the **License key** box.
2. Press **Activate**.
3. When it succeeds, the key box changes to a read-only display (the key with its middle hidden) and the status becomes "Active".

![After activation](../img/ja/license-activated.png)

If you have not purchased a license, you can open the purchase page from the **Buy on Gumroad** link on the screen.

After activation, restart once more, or reconnect the keyboard, and remapping becomes available.

### Switching to another key

To move from Free or Trial to Subscription or Pro, press **Use another key**, enter the new key, and press **Activate**. If the new key cannot be confirmed, your current license stays as it is.

## Reading the screen

| Item | Contents |
|---|---|
| Status | "Active (token valid for 6 more day(s))", "Active (Pro, no expiry)", "Active (Free, token valid for 6 more day(s))", "Trial (valid for 5 more day(s))", "Not activated", and so on |
| The line below the status | For Subscription, the date of the next automatic check. For Pro and Free, a note about that edition. For the trial, the date it expires |
| User | The email address registered at purchase |
| **Re-check license** | Asks the license server and gets the status again |
| License key (registered) | The registered key. The middle is hidden and only the last 4 characters are shown |
| **Use another key** | Press it to switch to another key |
| Connection diagnostics | "Service connection: OK", "License server: OK (license valid)", and so on. Shown after activation or a re-check |

![Connection diagnostics](../img/ja/license-diagnostics.png)

For Subscription and Free, the license service connects to the license server (run by Applet LLC) at startup and about every 24 hours, and checks that the key is valid. The license server returns the result it confirmed with Gumroad. Only the license key and a PC identifier are sent, and the license server neither stores nor logs them. It uses the result of the latest check, so you can keep using kasane offline for up to 7 days even if you cannot connect to the network.

## Free edition

With a Free key, all keyboards work with the same settings.

![The Free edition](../img/ja/license-free.png)

| | Details |
|---|---|
| What you can do | The same features as the other editions: key assignments, layers, macros, combos, tap dances, key overrides, IME linking, NICOLA, helper actions, per-app layers, i8042prt, priority keyboard, and so on |
| What you cannot do | Use different settings for each keyboard ("Share across the same model" and "This keyboard only" cannot be chosen under "Sharing scope" in [13. Settings Dialog](13-settings.html)) |

- When you press **Apply to keyboard** in the editor, the same settings go to all connected keyboards. You make the settings on one keyboard (the main keyboard). When you select another keyboard, the main keyboard's settings are shown read-only (see "Shared settings and the main keyboard" in [13. Settings Dialog](13-settings.html#scope-main)).
- A keyboard you plug in later works with the same settings as soon as it is plugged in.
- After switching from another edition (such as Subscription) to a Free key, some connected keyboards may keep their standard Windows behavior until you press **Apply to keyboard** again in the editor.
- To use different settings for each keyboard, enter a Subscription or Pro key with **Use another key**. After you change the key, the keyboards stay in "Share across all keyboards" and keep working with the same settings. To separate them, change the sharing scope for each keyboard.

## Pro

A Pro key is checked with the license server just once, at activation. After that it is not checked, so you can keep using kasane without an internet connection.

The license is tied to the PC. When you reinstall Windows or use another PC, activate the key again. Each activation adds 1 to the usage count of the key, and one key can be activated up to 100 times. If you go over the limit, get a new license key.

## Trial

When you enter a trial key, you can use kasane as a trial for 6 days. The screen shows "Trial (valid for 5 more day(s))" and the trial expiry date, and displays "Your 6-day trial has been activated." When the trial ends, remapping can no longer be used.

![The trial display](../img/ja/license-trial.png)

## When there is no license

Without a license, the key remapping features do not work. The keyboard stays in its standard Windows behavior, and you can still edit, save, and export settings and read the help.

"No license" here includes a subscription that has become invalid, a trial whose period has ended, and a copy that has never been activated. With a Free key, a keyboard that has not been switched to "Share across all keyboards" is in the same state.

**What works normally**

- Basic keyboard input: keys reach Windows as they are
- Editing, saving, and exporting settings in the editor (it shows "The driver does not recognize any keyboards", but you can work with the offline entry)
- Reading the help, and settings such as the display language
- The tray menu (Help, About, Exit, and so on)
- License Manager: entering a license key and re-checking the license
- "Input check" in calibration: it checks with Windows key input (a low-level keyboard hook), so the same limits as when you are not an administrator apply ([6. Calibration](06-calibration.html))
- i8042prt settings: reading and writing do not need a license check. However, the device driver does not work, so they do not operate correctly
- Installation and uninstallation

**What does not work**

- Layer remapping (layers, Mod-Tap, Layer-Tap, macros, combos, tap dances, key overrides, NICOLA, mark mode)
- **Apply to keyboard (ON)** and **OFF**: they fail because the driver does not recognize the keyboard
- Identifying a keyboard
- "Single key" and "All keys" in calibration
- In the tray: the layer menu and display, per-app layers, IME link, and Pause
- Helper actions (including HLP and triggers)

When the license is valid again, your settings are still in the driver, so restart or reconnect the keyboard and remapping works again.

## When an error appears

The red message on the screen tells you the cause.

| Kind of message | Cause and fix |
|---|---|
| "The license key is invalid. Please confirm your purchase on Gumroad." | You mistyped the key, or it is a key for another product. Check the license key in your Gumroad library. The screen also shows the details Gumroad returned (for example, `That license does not exist for the provided product.`). The status box may then keep showing "Activating..." |
| The usage limit has been exceeded | The key has been activated more times than allowed. Get a new license key |
| Network, timeout | You cannot connect to the internet. Check your connection and press **Re-check license** |
| Server error, parse error | There may be a temporary problem on the license server or at Gumroad. Try again after a while |
| Service not running | The license service (`kasaneLicenseSvc`) is not running. Restart, or start it in the Windows Services screen |

![An error message](../img/ja/license-error.png)

## When you cannot connect to the license server

Check that your company network or security software is not blocking communication to `https://kasane-license.applet-llc.workers.dev` (HTTPS, port 443). kasane connects to it at activation, and for Subscription and Free in the check about every 24 hours.

For Subscription and Free, even if communication stops after activation, you can keep using kasane for up to 7 days. Pro does not communicate after activation.

The logs are `debug.log` and `gui-debug.log` in `%ProgramData%\kbdlayer-license`.
