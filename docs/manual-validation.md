# Manual validation

Automated tests use synthetic devices and a virtual clock. These need real hardware
and a person. Run `scripts\publish.ps1`, then `artifacts\app\AudioBack.exe`.

| # | Steps | Expected | Verified |
| --- | --- | --- | --- |
| 1 | Record 60 s with both sources while playing audio twice with a pause between | Clip lasts 60 s, audio is at the right times | Yes (headset, 2026-12-24) |
| 2 | 60 minute capture, clap near the mic while a click plays through speakers at the start and end, compare offsets | Offset changes by less than 20 ms | No |
| 3 | Unplug and replug the microphone while listening | Status shows disconnected, then recovers; system audio continues | No |
| 4 | Change the Windows default output while listening | System audio follows the new device | No |
| 5 | Switch a Bluetooth headset between music and call mode | Both sources recover | No |
| 6 | Sleep and resume | Capture resumes, sleep time is not in the buffer | No |
| 7 | Disable microphone access in Windows privacy settings | A clear message, system audio continues | No |
| 8 | Keep listening for 8 hours | Stable memory and CPU | No |
| 9 | Press the shortcut from a full screen game | A clip is saved and a notification appears | No |
| 10 | Change theme, scale 100 to 200 %, high contrast | Readable and usable | No |

## Measurements so far

Machine: Intel i7-12700K (20 threads), 32 GB RAM, Windows 11 Pro build 26300.
Devices: SteelSeries Arctis Nova 5 microphone and headphones, 48 kHz float stereo.

| Measurement | Method | Result |
| --- | --- | --- |
| Snapshot of a full 60 minute buffer | Integration test, 1.04 GB of synthetic audio | 0.6 ms |
| Relative drift after 60 minutes | Simulation: clocks 250 ppm apart, jittered timestamps | Under 20 ms (not yet measured on hardware) |
| CPU while capturing | Process CPU time over about 50 s, console app | 0.86 s, about 0.1% of the machine |
| Packets lost in 60 s | Console app counters | 0 |
| CPU with the desktop app hidden in the tray | Process CPU time over 20 s | 0.08% of the machine, 188 MB working set |
