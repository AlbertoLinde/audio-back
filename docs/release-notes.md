Early preview of Audio Back: instant replay for audio on Windows 11.

**Download `AudioBack-Setup-x64.exe`** (installs for your user, no administrator rights),
or `AudioBack-Portable-x64.zip` to run it without installing.

**These files are not digitally signed yet**, so Windows SmartScreen shows "Windows
protected your PC". Choose *More info > Run anyway* only if you downloaded the file from
this page. You can check it against `SHA256SUMS.txt` with `Get-FileHash <file>`.

Works: microphone and system audio capture, rolling buffer, global shortcut, MP3, FLAC
and WAV, start with Windows. Not yet: editor, library.

New in 0.1.1: smoother waveforms and level meters, and an update check at startup and
once a day that you can turn off. Coming from 0.1.0, install this one by hand: that
version cannot check for updates.

## Code signing policy

See the [code signing policy](https://github.com/AlbertoLinde/audio-back#code-signing-policy)
and [privacy policy](https://github.com/AlbertoLinde/audio-back/blob/main/PRIVACY.md).
The project is applying for free code signing by SignPath.io with a certificate by
SignPath Foundation.
