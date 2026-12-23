# 1. Installation

The kasane installer installs the keyboard driver (kbdlayer), the license management service, the editor (kasane), and the tray (the resident app) together. The installation folder is fixed at `C:\Program Files\applet\kasane` and cannot be changed.

There is one installer. You enter any license key, Free, Trial, Subscription, or Pro (one-time purchase), in License Manager after the installation finishes and the PC restarts ([3. License Activation](03-license.html)).

You can get a license key from these pages.

| Edition | Where to get it |
|---|---|
| Free | <https://applet.gumroad.com/l/izijw> |
| Trial | <https://applet.gumroad.com/l/nbmmf> |
| Subscription | <https://applet.gumroad.com/l/crijiq> |
| Pro | <https://applet.gumroad.com/l/icbqj> |

> You cannot install over Pro 1.02 or earlier. The installer stops with a check and fails. Uninstall the current version, and then install this version. The steps are in "[Upgrading from Pro 1.02 or earlier](#upgrade-from-pro)" in this chapter.

## What you need

- Windows 11 25H2 (x64 or ARM64)
- An account with administrator rights
- The downloaded `kasane.zip`. You can download it again at any time from your Gumroad library

When you extract the zip, you get these files.

| File | Contents |
|---|---|
| `Install-kasane.exe` | The installer's start screen. Begin here |
| `KasaneSetup-ja-JP.msi`, `KasaneSetup-en-US.msi` | The installer itself, one per language. `Install-kasane.exe` picks one automatically |
| `License.ja-JP.txt`, `License.en-US.txt` | The license agreement (plain text) |
| `License.ja-JP.rtf`, `License.en-US.rtf` | The license agreement (the same content as shown on the installer screen, in RTF format) |
| `README.ja-JP.txt`, `README.en-US.txt` | The installation guide |
| `THIRD-PARTY-NOTICES.txt`, the `third-party` folder | The list of third-party software, and the full license texts |

Run `Install-kasane.exe` with the `.msi` files left in the same folder.

## Steps

### 1. Run Install-kasane.exe

Run `Install-kasane.exe`. It is shown in Japanese if Windows is set to Japanese, and in English otherwise. You can switch with the link at the top right.

![The installer start screen](../img/ja/install-launcher.png)

As the text says, you enter the license key in License Manager, which appears after installation ([3. License Activation](03-license.html)). Press **Install** to start the installer. If the `.msi` is not in the same folder, a message appears in red and the button cannot be pressed.

If you start `Install-kasane.exe` a second time while it is already open, the window that is already open is brought to the front. Only one installer can run at a time.

### 2. Follow the setup wizard

The wizard goes through these pages in order.

1. Welcome
2. License agreement: read it, and select **I accept the terms in the License Agreement**.
3. Feature selection: all six features (driver, tray, license service, license manager, editor, common files) are required. You cannot change the selection.
4. Settings folder
5. Import settings file
6. Ready to install, and progress
7. Finish

![The first page of the wizard](../img/ja/install-wizard-welcome.png)

![The license agreement](../img/ja/install-wizard-license.png)

![Feature selection](../img/ja/install-wizard-features.png)

#### Settings folder

Specify where settings files (the settings for each keyboard, the tray settings, and the logs) are stored. It is set machine-wide as the environment variable `KASANE`.

![Settings folder](../img/ja/install-wizard-datadir.png)

- If you leave it empty, settings are stored in each user's `%LOCALAPPDATA%\applet\kasane`.
- Press **Browse...** to open a screen for choosing a folder. If the box already contains a path (including when the environment variable `KASANE` is already set), that folder is selected when the screen opens.
- When you type in the box, enter a full path that starts with a drive letter, such as `D:\kasane`. Even if the path has `"` around it, as when you copy a path in Explorer, the installer removes them.
- If the folder you specify does not exist, the installer creates it. It does not change the permissions of a folder that already exists.
- Even if you specify the same settings folder again, the i8042prt settings are not restored. They are stored in the driver and are deleted by uninstalling. If you want to keep them, export your settings, including the recovery settings, before you uninstall ([2. Uninstallation](02-uninstall.html)).
- If you use administrator protection (a Windows 11 feature), specify the folder here. The elevated editor and the normal tray then look at the same folder. If the folder cannot be written to, see [15. Backup and Migration](15-backup-migrate.html) for how to fix it.

To change it later, run the installer again (the "Data folder" tab of the [settings dialog](13-settings.html) shows the current value). After changing it, restart, or sign out and sign in again, as needed.

#### Import settings file

This applies a settings file (`*.kasane.json`) exported from a previous environment to the driver during installation. It is off by default.

![Import settings file](../img/ja/install-wizard-import.png)

1. Select **Import a settings file**.
2. Enter the full path of the settings file. Right-click does not work in this box, so paste with `Ctrl+V` on the keyboard.
3. When you press **Next**, if the file does not exist, a confirmation screen saying "Settings file not found" appears. Fix the path, or clear "Import a settings file".

![Entering the settings file](../img/ja/install-wizard-import-filled.png)

![Settings file not found](../img/ja/install-wizard-import-missing.png)

For a new installation, if the settings folder (the folder you specified on the previous page) contains `kasane-recovery.kasane.json`, that file is selected automatically, and the page appears with **Import a settings file** already selected. Clear the check box if you do not need it. This file is created in the settings folder when you choose **Include recovery settings** in Export ([14. Export and Import](14-import-export.html)). In an installation that shows no screens, the same file is imported if it is found in the settings folder given with `KASANE_DIR`. To stop that, see "Silent installation" and pass `IMPORT_SETTINGS=0`. An overwrite installation on a PC that already has kasane (an update or a repair) does not look for the file, so it is not selected automatically. Your settings are still in place, and this avoids replacing them with an old file. If you want to import, select **Import a settings file** and enter the path of the file.

When you import a file that contains recovery settings, the emergency-release key combination, the i8042prt settings, the priority keyboard settings, and the sharing scope of each keyboard are also restored to the driver. A priority keyboard allowlist is restored turned off ([13. Settings Dialog](13-settings.html#priority-export)). The tray settings (colors, language, how desktop icons are shown, and so on) and layouts you added yourself are restored when the tray first starts, only for the items that do not exist yet.

The imported settings take effect after a restart (or when you reconnect the keyboard). For a model that already has settings, they are replaced, and the previous settings are kept for one generation. You can restore the kept settings from the "Data folder" tab of the settings dialog ([14. Export and Import](14-import-export.html)). The result is recorded in `%ProgramData%\applet\kasane\import.log`.

### 3. Run the installation

Press **Install** to start copying and registering files. If you want to check your choices so far, press **Back** to return to the previous pages.

![Ready to install](../img/ja/install-wizard-ready.png)

![Installing](../img/ja/install-wizard-progress.png)

Installation finishes within a few minutes.

#### When the editor or License Manager is open

If the editor or License Manager is open when you click **Next** on the import settings page, the message "kasane is open" appears. Apply any changes you need, close the window, click **Back**, and then click **Next** again.

You can still install by clicking **Continue anyway**, but the open window will stop working correctly and your changes may be lost.

### 4. Restart

When installation finishes, the final page asks you to restart.

![The final page](../img/ja/install-wizard-finish.png)

After you restart and sign in, License Manager opens automatically, just once. The tray icon also appears in the notification area. Until you restart, the driver is still stopped, so remapping does not work.

### 5. Activate the license and restart again

Enter the license key in License Manager and activate it ([3. License Activation](03-license.html)). Then restart once more, or reconnect the keyboard, and kasane is ready to use.

## What is installed

| Item | Contents |
|---|---|
| Start menu | In the `kasane` folder inside the `applet` folder: "kasane" (the editor), "kasane Tray", and "kasane License Manager" |
| Autostart | The tray starts automatically at sign-in. If you use administrator protection, it is started by a Task Scheduler task so that no UAC prompt appears ([4. Tray](04-tray.html)) |
| Service | The license management service `kasaneLicenseSvc` (starts automatically) |
| Driver | The keyboard class filter driver `kbdlayer` (takes effect after a restart) |

## Overwrite installation

You can install a newer version directly over the old one. You do not need to uninstall. The driver settings and the license carry over. However, you cannot install over Pro 1.02 or earlier (see "[Upgrading from Pro 1.02 or earlier](#upgrade-from-pro)" below).

Before an overwrite, an uninstall, or a repair, the installer stops the tray automatically.

<a id="upgrade-from-pro"></a>
## Upgrading from Pro 1.02 or earlier

You cannot install this version over Pro 1.02 or earlier. The installer stops with a check and fails. Follow the steps below to uninstall the current version and then install this one. Your settings carry over in the file you export.

1. Check where your settings folder is. In the editor, open **Settings...** and note the location of the settings folder on the **Data folder** tab ("Data folder" in [13. Settings Dialog](13-settings.html)). If the environment variable `KASANE` is empty and you use `%LOCALAPPDATA%\applet\kasane`, you do not need to note anything. Uninstalling removes the environment variable `KASANE`, so if you had specified a location, you enter it again in the installer later.
2. Export your settings. On the **Export** tab of **Export / Import...**, choose **Everything** as the scope and **kasane settings file (*.kasane.json)** as the format. Be sure to check **Include recovery settings**. If you use helper settings, also check **Include helper settings**, and if you have calibrated, also check **Include measured scan codes**. When you press **Export...**, the default save location is `kasane-recovery.kasane.json` in the settings folder. Save it without changing the name or the location ([14. Export and Import](14-import-export.html)).
3. Press **OFF** in the editor, uninstall, and restart Windows ([2. Uninstallation](02-uninstall.html)). The settings folder is not deleted by uninstalling.
4. After the restart, install this version (1.03 or later). The "Settings folder" and "Import settings file" screens go as follows, depending on the result of step 1.
   - If you noted a location in step 1: enter that folder on the "Settings folder" screen. The installer finds `kasane-recovery.kasane.json`, and on the "Import settings file" screen **Import a settings file** is already checked. Go on as it is.
   - If you did not need to note anything: leave the "Settings folder" screen empty and go on. In this case, the installer does not look for the file. On the "Import settings file" screen, check **Import a settings file** and enter a full path such as `C:\Users\(user name)\AppData\Local\applet\kasane\kasane-recovery.kasane.json`.
5. After the installation, restart Windows. When you sign in, License Manager opens. Enter your license key and activate it ([3. License Activation](03-license.html)). Each activation adds 1 to the usage count of the key.
6. After the license is activated, reconnect the keyboard or restart Windows, and remapping becomes available.

For the settings that are restored to the driver by the import, see "Import settings file" in this chapter.

## Silent installation

You can install without showing any screens by using `msiexec`. Pass the settings folder and the settings file import with these properties.

| Property | Meaning | Example |
|---|---|---|
| `KASANE_DIR` | The settings folder (environment variable `KASANE`) | `KASANE_DIR=D:\kasane` |
| `IMPORT_SETTINGS` | `1` imports a settings file. `0` also stops the automatic import of the recovery file in the settings folder | `IMPORT_SETTINGS=1` |
| `IMPORT_SETTINGS_FILE` | The full path of the settings file to import | `IMPORT_SETTINGS_FILE=C:\work\settings.kasane.json` |

```
msiexec /i KasaneSetup-en-US.msi /qn KASANE_DIR=D:\kasane IMPORT_SETTINGS=1 IMPORT_SETTINGS_FILE=C:\work\settings.kasane.json
```

When administrator protection is enabled, a silent installation also creates an autostart task for each signed-in user. When nobody is signed in (for example, when a deployment tool runs it before sign-in), the task cannot be created, so autostart stays as a Run key. In that case a UAC prompt appears at every sign-in. Run the installer again (repair) while the user who will use kasane is signed in.

<a id="troubleshooting"></a>
## If something goes wrong

| Symptom | Cause and fix |
|---|---|
| "This is the wrong Windows version. It's for Windows 11." appears and you cannot go on | kasane cannot be installed on anything other than Windows 11 |
| An error (1722) saying to restart and try again, and the installation is rolled back | This happens when you uninstalled just before and have not restarted. See "Causes of error 1722" below |
| You want to see the log of a failed installation | Check `%TEMP%\MSI*.LOG` and `%ProgramData%\kbdlayer-license\debug.log` |

### Causes of error 1722

Error 1722 means that a program the installer called partway through failed. In kasane, it happens when you uninstalled just before and the removal of the driver is waiting for a restart. Installation is cancelled and the PC is not changed. Restart the computer, then install again.
