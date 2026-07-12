# Auralis

![Auralis](Assets/Auralis-card.png)

Auralis is a lightweight Windows audio controller built around Equalizer APO

It gives you fast control over stereo balance, Mono audio and parametric EQ profiles directly from the system tray

## Why Auralis

Windows balance controls can reduce the wrong side or affect endpoint volume in ways that are not ideal for every setup

Auralis applies its processing through Equalizer APO while keeping the selected output and Windows volume controls unchanged

This is useful when one channel is louder, one side should be muted, stereo content needs to become Mono or a headphone EQ profile should be applied

## How it works

```text
Applications → Optional mixer → Equalizer APO → Final output
```

Auralis selects the final output device and writes a small managed configuration for it

Your existing Equalizer APO `config.txt` is preserved and Auralis only manages files under `config\Auralis`

## Features

- Left and right balance from `-100` to `100`
- Quick Left, Center and Right presets
- Mono audio that keeps sound from both channels audible
- Per device settings and EQ profiles
- Interactive logarithmic frequency response graph
- Equalizer APO profile import and validation
- Launch at startup option
- Tray controls for fast access

## Common uses

- Correct an imbalance between the left and right channels
- Send audio from both stereo channels to both ears
- Mute one side without increasing the other side
- Apply a headphone EQ profile exported from Squiglink
- Keep different settings for different output devices
- Use Auralis after SteelSeries Sonar or another software mixer

## Requirements

- Windows 10 version 2004 build 19041 or newer
- Windows 11 recommended
- x64 system
- Equalizer APO installed
- The final output device enabled in Equalizer APO Device Selector

## Usage

1. Install Equalizer APO
2. Enable your final output in Device Selector
3. Launch Auralis
4. Select the output device from the tray panel
5. Adjust balance or enable Mono audio
6. Open Settings then Equalizer to import and manage an EQ profile

## EQ profile import

Export a parametric EQ profile from Squiglink in Equalizer APO format

Open `Settings → Equalizer → Open equalizer` then choose `Import profile`

Auralis validates the preamp and active filters before applying them

Profiles are stored per output device and can be enabled, disabled, replaced or removed without disabling balance or Mono audio

## What Auralis does not do

- It does not capture or record audio
- It does not install a virtual audio cable
- It does not change the Windows default output
- It does not modify endpoint volume controls
- It does not replace Equalizer APO

## Development environment

- .NET 10 SDK
- Visual Studio 2022
- Desktop development with C++ workload
- Windows App SDK 1.8
- WinUI 3
- Win2D
- Inno Setup for building the installer
- Python with Pillow only when regenerating icon assets

## Project structure

```text
src/App       WinUI application and tray interface
src/Core      Audio state and Equalizer APO configuration
src/Native    Windows audio endpoint and tray integration
tests         Core and Native verification
Assets        Brand assets and identity card
```

## Build and test

```bat
scripts\build.cmd
```

## Build the installer

```bat
scripts\build-installer.cmd
```

Automated tests do not change Equalizer APO configuration or audio levels
