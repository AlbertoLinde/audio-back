<p align="center">
  <img src="docs/images/icon-512.png" alt="" width="96">
</p>

<h1 align="center">Audio Back</h1>

<p align="center">Instant replay for audio on Windows 11</p>

<p align="center">
  <a href="https://github.com/AlbertoLinde/audio-back/releases/latest/download/AudioBack-Setup-x64.exe"><img src="https://img.shields.io/badge/Download%20for%20Windows%2011-.exe-2563eb?style=for-the-badge" alt="Download AudioBack-Setup-x64.exe for Windows 11" height="44"></a>
</p>

<p align="center">
  <a href="https://github.com/AlbertoLinde/audio-back/releases/latest/download/AudioBack-Portable-x64.zip">Portable ZIP</a> ·
  <a href="https://github.com/AlbertoLinde/audio-back/releases/latest">Release notes and SHA-256</a>
</p>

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
- Optional global shortcut, chosen on first run, which saves the buffer
- Save as MP3 (128 to 320 kbps), FLAC or WAV: combined, one track, or separate files
- Live waveforms and levels, tray icon, single instance
- Light and dark themes that follow Windows
- Optional start with Windows, listening from the tray
- Optional daily check for new versions, with a download link

## Planned

- Editor with trimming, plus volume and mute for each track
- 24-bit and float WAV, other sample rates
- Library with search, sorting and playback
- Notifications with actions, accessibility pass
- Signed releases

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

## Download

Get `AudioBack-Setup-x64.exe` or the portable ZIP from
[Releases](https://github.com/AlbertoLinde/audio-back/releases). They are **not signed
yet**, so SmartScreen warns on first run.

## Code signing policy

Releases are **not signed yet**: the project is applying to the SignPath Foundation
program. Once accepted: Free code signing provided by
[SignPath.io](https://about.signpath.io), certificate by
[SignPath Foundation](https://signpath.org).

- Committer and reviewer: [@AlbertoLinde](https://github.com/AlbertoLinde)
- Approver: [@AlbertoLinde](https://github.com/AlbertoLinde)
- [Privacy policy](PRIVACY.md): apart from an update check you can turn off, this
  program will not transfer any information to other
  networked systems unless specifically requested by the user or the person installing
  or operating it.

## Build and run

Requires Windows 11 and the .NET 10 SDK (`scripts\setup.ps1` installs it for the
current user).

```powershell
.\scripts\test.ps1      # build and run the tests
.\scripts\publish.ps1   # self-contained artifacts\app and artifacts\cli
.\scripts\package.ps1   # installer and portable ZIP (needs NSIS)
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
