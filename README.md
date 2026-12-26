# CLM Audio Engine

**Free and open-source Windows 11 audio processing — development preview.**

CLM is an independent community project for adjustable playback equalization.
It includes a native C++ Audio Processing Object (APO) prototype, a WinForms
control panel, a 10-band equalizer and parametric filter, linked multichannel
compression, and an output peak limiter. It aims to make subtle sounds easier
to hear while preserving stereo direction information. CLM does not modify
games, read game memory, capture microphone/audio streams, or inject game code.
No virtual audio cable or external Equalizer APO is part of the native design.

## Important: current status

**Version 0.3.5 is development source, not an audio installer.**
The HS80 active render and capture topology was observed. The speaker-targeted
candidate retains the six factory effect properties confirmed from source and
adds a separate CLM endpoint effect. Live graph, existing preferences, official
publisher and signature remain unverified.
No device-specific package has been qualified or signed. The included
`.inf.template` files are intentionally non-installable. Do not register the
DLL or install the prototype, and do not change Secure Boot or other Windows
security settings to use it. A cloud COM/DSP build is not hardware qualification.
CLM is not affiliated with any game publisher or audio hardware maker. No
guarantee of anti-cheat approval, universal compatibility, or enemy localization.

## Features
- Independent, customizable playback EQ using native Windows APIs.
- Ten frequency bands, one parametric filter, selectable profiles.
- Per-endpoint controls and render-only CAPX access guard.
- Direct sound-device design, with manufacturer-agnostic DSP.
- Optional read-only diagnostics, kept locally; no network uploads.

## Build
Windows x64, recent Visual Studio C++ compiler and Windows SDK. Run
`BUILD_CI.cmd` in an x64 developer command prompt to compile and test.
The public workflow compiles and tests without installing an APO. It deliberately
stages unsigned developer artifacts only, not a production release.

The panel-only preview can be built via `ABRIR_VISTA_PREVIA.cmd`; it will not
process system/game audio until a compatible signed APO package is installed.

## Compatibility and release gates
See [compatibility matrix](deployment/compatibility.json) and
[release gate](deployment/RELEASE-GATE.md). One DSP supports multiple brands;
device binding and real playback testing are required for each supported
driver stack. Windows 11 x64 is the current target. USB, analog and wireless
routes are candidates; none are publicly qualified today.

## Installer project

The [CLM Setup source](installer/README.md) prepares a single, self-contained
Windows 11 installer. Public CI compiles a blocked, payload-free configuration
and simulates transactions; no production build or signed driver is distributed.
The actual signed lab build and subsequent release remain separately gated.

## Code signing policy
See [code signing policy](CODE_SIGNING_POLICY.md). Community signing sponsorship
is being investigated. No provider has approved or signed CLM yet.

## Contributing, privacy and security
See [CONTRIBUTING.md](CONTRIBUTING.md), [PRIVACY.md](PRIVACY.md) and
[SECURITY.md](SECURITY.md). Do not post private device identifiers or reports.

## License
GNU General Public License v3.0 only ([GPL-3.0-only](LICENSE)).
CLM is free software; users may modify and redistribute it under that license.

---

## Español

CLM Audio Engine es una aplicación gratuita de audio para Windows 11.
Su motor nativo busca mejorar la claridad de sonidos débiles, con ecualización
ajustable y preservación estéreo. No modifica juegos ni usa un cable virtual.
Esta versión es de desarrollo, no instalable. La integración física de cada
familia de dispositivos y la firma del paquete APO están pendientes.
El código se publica bajo GPL-3.0-only.
