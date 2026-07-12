# Mono Audio

Mono Audio is a tray-first Windows 11 balance and stereo-to-mono controller backed by Equalizer APO.
It does not capture audio, install a virtual cable, change the Windows default output,
or modify endpoint volume controls.

```text
applications -> optional mixer such as SteelSeries Sonar -> Equalizer APO -> final output
```

The tray flyout selects the final render endpoint and attenuates only the opposite channel.
At center both channels are 0 dB. At full right the left channel is -100 dB while the right
channel remains 0 dB; full left is the inverse. Exit always writes a centered profile.
The Mono audio toggle averages the left and right inputs and sends the result to both channels,
so audio present on only one side remains audible from both sides.

## Requirements

- Windows 10 version 2004 (build 19041) or later, x64
- Equalizer APO installed and enabled for the final output in Device Selector
- .NET 10 and Visual Studio 2022 C++ Build Tools for development

Mono Audio preserves the user's existing `config.txt`. It appends one marked include block
and owns only the files under `config\MonoAudio`.

## Import a Squiglink EQ profile

Export the parametric EQ from Squiglink in Equalizer APO format, then open **Settings > EQ profile > Import**
and select the downloaded `.txt` file. Mono Audio treats that file only as import data: it validates and
normalizes the preamp and active parametric filters, then writes compatible Equalizer APO commands directly
into its managed configuration. Profiles are stored per output device and can be enabled, disabled, replaced,
or removed without disabling balance or mono processing.

## Build and test

```bat
scripts\build.cmd
scripts\build-installer.cmd
```

The automated tests do not change Equalizer APO configuration or audio levels.
