# Mono Audio

Mono Audio is a tray-first Windows 11 balance controller backed by Equalizer APO.
It does not capture audio, install a virtual cable, change the Windows default output,
or modify endpoint volume controls.

```text
applications -> optional mixer such as SteelSeries Sonar -> Equalizer APO -> final output
```

The tray flyout selects the final render endpoint and attenuates only the opposite channel.
At center both channels are 0 dB. At full right the left channel is -100 dB while the right
channel remains 0 dB; full left is the inverse. Exit always writes a centered profile.

## Requirements

- Windows 10 version 2004 (build 19041) or later, x64
- Equalizer APO installed and enabled for the final output in Device Selector
- .NET 10 and Visual Studio 2022 C++ Build Tools for development

Mono Audio preserves the user's existing `config.txt`. It appends one marked include block
and owns only `config\MonoAudio\balance.txt`.

## Build and test

```bat
scripts\build.cmd
scripts\build-installer.cmd
```

The automated tests do not change Equalizer APO configuration or audio levels.
