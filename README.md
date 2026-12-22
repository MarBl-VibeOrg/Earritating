# Earritating

Earritating adjusts local playback in the Windows Teams desktop app based on who is speaking.

## Screenshots

In this fictional meeting, Earritating highlights the current speaker and adjusts Teams playback from Maya’s 90% to Avery’s 35% over 350 ms. Jonah uses the 60% default.

| Teams open in gallery view | Teams minimized in compact view |
| :---: | :---: |
| [![Earritating highlights Maya Chen and sets playback to 90%](docs/screenshots/gallery.png)](docs/screenshots/gallery.png) | [![Earritating highlights Avery Brooks and sets playback to 35%](docs/screenshots/compact.png)](docs/screenshots/compact.png) |

## Install on Windows

1. Download the x64 MSI and find its SHA-256 checksum from the [release page](https://github.com/MarBl-VibeOrg/Earritating/releases). Use Windows 10 or 11 x64 with .NET Framework 4.8 and the English Teams desktop app. The installer is unsigned. Check the file with `Get-FileHash .\Earritating-1.0.5-x64.msi` and compare it with the published checksum.
2. For an MSI upgrade, exit Earritating from the tray and run the new MSI without uninstalling. If switching from a standalone copy, turn off **Start with Windows** in that copy and exit it first. Keep the existing settings folder. The installed copy uses the same preferences.
3. Run the MSI. It installs only for your Windows user under `%LOCALAPPDATA%\Programs\Earritating` and adds a Start menu shortcut. Open **Earritating** from Start. Enable **Start with Windows** in the app if desired.
4. Exit Earritating, then uninstall it from Windows Settings under Apps. The MSI removes its own startup shortcut on uninstall and preserves it on upgrade. A shortcut pointing to a different copy is left alone. Preferences remain in `%LOCALAPPDATA%\Earritating`.

## Use Earritating

1. Join a call. Open People to expose more participant names, then leave the gallery visible or minimize the meeting with the compact view open.
2. Set Default volume to 60% to leave room for quieter people. Participants marked Default follow it. Move an individual slider to save a custom level, for example 90% for a quiet speaker. Manual changes to the active slider apply immediately. Use Transition time to choose Instant through 2 seconds in 50 ms steps. The initial duration is 350 ms. Shorter times switch faster. Use the arrow keys to adjust one step at a time. Changes apply on the next speaker switch. A new speaker during the fade redirects it from the current level. Silence lets the fade finish and holds that level.
3. Switch off Automatic volume to pause and restore the original playback levels. Earritating remembers this choice across restarts, including launches from the tray. Click Use default beside a person to forget their custom level. Closing normally sets Teams playback to 100% in Windows, even if you started lower or paused automatic volume. This leaves the system master volume and mute state unchanged.

## Windows startup and tray

The Earritating shortcut in your user Startup folder launches Earritating.exe with --tray when you sign in. Keep the executable at its current path. Use Start with Windows at the bottom of the mixer to turn this shortcut on or off. Changes take effect at your next Windows sign-in.

Minimize hides the mixer while volume control continues. Click the purple waveform icon in the notification area (possibly under hidden icons) or launch Earritating.exe again to restore it. Right-click the icon to pause automatic volume or exit. The X button quits and sets Teams playback to 100%. Drag an edge to resize the window or double-click its title bar to maximize it. Keep on top saves immediately and applies when the mixer opens, including from the tray. Earritating saves this preference, the normal window size, position and maximized state locally in window.txt beside levels.txt. If the saved position is no longer reachable, the mixer opens on the primary screen. The switches show a colored track with the knob on the right when enabled.

## How it works

English Teams accessibility labels provide names from visible tiles, roster rows and speakers as they appear. A missing microphone control must persist for three consecutive scans before the mixer clears the meeting. A different main meeting window or Teams exit resets it immediately. Temporary accessibility errors get a 15-second grace period. The transition time, default and individual adjustments persist across meetings and restarts in %LOCALAPPDATA%\Earritating\levels.txt. The file stores volume values and hashes of normalized display names. Someone who knows a name could match its hash. A renamed person may need a new adjustment. Participants who leave can remain listed. Identical display names share a slider, including names that differ only in spacing. The mixer uses tile and speaker labels to distinguish roles from parts of a name. If only the roster is visible, an ambiguous suffix such as Guest stays visible until another label clarifies it. Edits to provisional rows apply for this meeting only. When several roles resolve to the same name, the most recent provisional edit applies. The mixer retains each edit in case Teams later distinguishes the people. An edit to a confirmed name takes precedence. Adjust the confirmed name to save its level across meetings.

New settings files include a completion record. Each save also attempts to update a local copy in `levels.txt.lastgood`. On truncation the mixer uses that copy if it is complete and matches the surviving prefix. Otherwise it ignores unfinished lines, including partially written numbers. If a file appears incomplete, Earritating recovers readable values, pauses automatic volume and tries to retain the original as a local .corrupt-* backup. This also applies to older files missing the automatic volume switch.

Earritating keeps up to 32 pending volume restores for five minutes. If Windows recreates a playback session, the mixer can restore its baseline when the endpoint and session identifiers still match uniquely and the volume still matches the last adjustment. Check Windows Volume Mixer if the headset returns later or Windows assigns new identifiers.

Windows Core Audio adjusts all active ms-teams playback sessions, including any other Teams audio they carry. A slider scales each session's existing level. 100% keeps it unchanged and 0% silences the mix while that name is active. The app does not change the system master volume, microphone, mute state or other callers' settings. It does not record audio or store plain-text names.

When multiple calls are detected, Earritating releases the shared playback volume, clears the speaker list and suspends adjustments. It resumes after three consecutive clean scans identify the same combination of main and compact windows for one call. Three empty scans clear the suspension. Only one adjustment can apply at once. Teams can lag or retain a name during silence. Overlapping voices, shared sound and notifications receive the same adjustment. Until the first speaker is recognized the default applies. During silence, overlapping highlights or a missing label, Holding volume keeps the last selected level until a different speaker is detected. A confirmed meeting end restores the original level. A new main meeting window starts with the default until a speaker is identified. A change of compact window also resets the meeting if no stable main window is visible. This can reset the speaker during a call if Teams recreates its compact view. If Teams reuses the same window with no observable break, the mixer may not distinguish the two meetings. The compact view supplies an explicit speaker label. In the restored gallery the mixer samples narrow strips of screen pixels along accessible video tile edges in memory. A tile needs the purple Teams highlight on at least three sides. No images are saved or transmitted. Covered tiles, other layouts, changed theme colors and screen sharing may prevent detection. Look for Gallery border in the status line. Move the mixer off the gallery or use the compact view if detection drops out.

When a headset disconnects, the mixer continues adjusting other available sessions and retries device discovery. If Windows brings back the same playback session, Earritating remembers its original level and respects changes made while it was disconnected. The mixer waits for ambiguous replacement sessions to become distinguishable before adjusting them. If multiple original levels remain possible, check the Windows Volume Mixer. If Windows volume changes externally during an adjustment the mixer can pause. Check Windows Volume Mixer before re-enabling. Force-quitting, device removal or a crash can prevent restoration. In that case reset Teams manually in Windows Volume Mixer.

## Build

With the mixer closed, run .\Build.ps1 from this folder in Windows PowerShell. The build uses Mixer.cs, Gallery.cs, Levels.cs, Audio.cs and the installed .NET Framework compiler. Run .\Earritating.exe --check | Out-String for anonymous participant and playback counts.

Run `.\tests\Run.ps1` to test settings persistence, migration recovery, call transitions, participant names, audio device failures and shortcut cleanup with temporary data. The optional earlier accessibility probe is in `tools\probe`.

Earritating imports missing settings from the legacy TeamsSpeakerMixer folder in Local AppData. An interrupted migration is retried on launch without replacing existing preferences. If the volume file is damaged, Earritating keeps valid entries and saves a backup named `levels.txt.corrupt-...` beside the repaired file. If neither the backup nor complete entries are available, it tries legacy preferences and then defaults.

## Build the MSI

Use a clean checkout on Windows with Windows PowerShell or PowerShell 7. Download the [WiX 3.14.1 package from NuGet](https://www.nuget.org/packages/wix/3.14.1) and extract it outside the checkout. For example, from the repository root in PowerShell 7 run the following commands.

```powershell
$dir = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
New-Item -ItemType Directory -Path $dir | Out-Null
$zip = Join-Path $dir 'wix.zip'
Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/wix/3.14.1/wix.3.14.1.nupkg' -OutFile $zip
if ((Get-FileHash $zip).Hash -ne '15D50463C73DCE31FBEA5440AC33AF47E92D54D4188166D207E9E39577B8FE0F') { throw 'WiX package checksum mismatch' }
Expand-Archive $zip -DestinationPath "$dir\wix"
.\installer\Build.ps1 -WixTools "$dir\wix\tools" -Version 1.0.5
```

The script runs the settings tests, compiles the app and builds the MSI under `bin`. The Windows Installer service must be available for validation. ICE91 warnings for the two per-user files are expected. For a new release, update both version attributes in Mixer.cs and the installer version together. The MSI build checks the binary version and assigns one product code per version.

## License

Earritating is available under the [MIT License](LICENSE).
