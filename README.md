<p align="center">
  <img src="docs/images/icon-512.png" alt="" width="96">
</p>

<h1 align="center">Audio Back</h1>

<p align="center">Instant replay for audio on Windows 11</p>

<p align="center">
  <img src="docs/images/earlier-demo.gif" alt="Interface preview" width="900">
</p>

> **Interface preview.** The app is in development. The images on this page show the design with sample data, under its earlier working name "Earlier".

Audio Back keeps the last minutes of your microphone and system audio in memory. When
something is worth keeping, press a shortcut and save it. Free, open source (MIT) and
fully local.

## What works today

- Microphone and system audio on separate, synchronized tracks
- Rolling buffer from 15 seconds to 120 minutes, in memory only
- Global shortcut, `Ctrl` + `Shift` + `F9` by default, which saves the buffer
- Save as 16-bit 48 kHz WAV: combined, one track, or separate files
- Live waveforms and levels, tray icon, single instance
- Light and dark themes that follow Windows

## Planned

- Editor with trimming, plus volume and mute for each track
- Export to FLAC and MP3
- Library with search, sorting and playback
- Notifications with actions, start with Windows, accessibility pass
- Installer and portable releases

## Privacy

Audio stays in memory until you save it, and saved clips stay on your PC. No accounts,
ads, telemetry or cloud services. Recording other people may require their consent
where you live.

## Screens

### Recover audio (planned)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/editor-dark.png">
  <img src="docs/images/editor-light.png" alt="Design of the recover audio screen with microphone and system audio waveforms" width="900">
</picture>

### Library (planned)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/library-dark.png">
  <img src="docs/images/library-light.png" alt="Design of the library screen with a list of saved clips" width="900">
</picture>

### Settings

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/settings-dark.png">
  <img src="docs/images/settings-light.png" alt="Design of the settings screen with buffer length and shortcut options" width="900">
</picture>

## Build and run

Requires Windows 11 and the .NET 10 SDK (`scripts\setup.ps1` installs it for the
current user).

```powershell
.\scripts\test.ps1      # build and run the tests
.\scripts\publish.ps1   # self-contained artifacts\app and artifacts\cli
.\artifacts\app\AudioBack.exe
```

Listening starts when the app opens. Closing the window stops it; minimizing keeps it
in the tray. Clips are saved in `Music\Audio Back` and settings in
`%LOCALAPPDATA%\Audio Back\settings.json`.

`artifacts\cli\AudioBack.exe` is a console version of the same engine for diagnostics.

## Documentation

- [Architecture](docs/architecture.md)
- [Manual validation on real hardware](docs/manual-validation.md)
- [Third-party notices](THIRD-PARTY-NOTICES.md)
