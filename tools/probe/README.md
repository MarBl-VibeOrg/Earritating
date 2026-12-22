# Teams speaker probe for Windows

Run SpeakerProbe.exe in the same Windows session as Teams. Join a meeting and minimize the meeting window with its title-bar minimize button. Leave the small Teams call window open. You can close the People panel. The probe can stay on top. Close it to stop monitoring.

## What it measures

Windows UI Automation supplies the English accessibility label "[name] is speaking" from a Group inside a Teams window with a microphone button. The probe checks all top-level ms-teams windows. It marks a meeting minimized when at least one detected meeting window is iconic. The compact view is identified by the Show more people button. The normal gallery and People panel did not supply the same speaker label in the initial test on Teams 26334.1703.5459.7547.

The probe waits 300 ms after each scan. The first few scans may be empty while Teams initializes accessibility. It keeps up to 80 recent changes in memory, with local detection times. No audio capture, network requests, volume changes or log files. Names appear on screen, including if you share the desktop.

## Test reliability

1. Minimize the meeting, wait until the compact view appears, then click Reset sample.
2. Compare the display with at least 10 clear changes between remote speakers. Count missed turns, wrong names and noticeably late switches. Check whether the label clears during a pause. Try a short interruption and overlapping speech separately.
3. Restore the meeting and repeat. Try minimizing again. Check that the probe reconnects to the newly created compact window.
4. Label presence measures availability only. Switches count changes between nonempty names, including across brief gaps. The unchanged timer does not measure speaking time. A persistent name can be stale. Identical display names cannot be distinguished. Conflicting names are suppressed. A missing label does not prove silence.

The probe relies on the current English Teams interface. Other languages, layouts, multiple calls and changes to Teams can affect detection. A label alone cannot separate overlapping voices.

## Rebuild

Run .\Build.ps1 in PowerShell from this folder after closing the app. It uses the Windows .NET Framework 4.x C# compiler and UI Automation assemblies. No package downloads are required. To run a short diagnostic with anonymous label numbers, use .\SpeakerProbe.exe --check | Out-String in PowerShell.
