# HS80: target-specific deployment design, not an installer

The observed active driver is Microsoft's USB audio class driver (wdma_usb.inf / USBAudio / usbaudio).
The registered stream and mode CLSIDs match Microsoft's documented WM SFX and MFX. Both must be
preserved, as must any auxiliary OEM or accessibility effects not enumerated by the read-only check.

Candidate strategy: separate, device-specific extension for USB\VID_1B1C&PID_0A88&MI_00, a PnP
CLM APO component, and CLM as an independent endpoint effect on render only. Never replace
wdma_usb.inf or write directly to MMDevices FxProperties. Do not use a generic USB\Class_01
match. The product remains multi-brand; every additional driver stack must be qualified.

Reference topology evidence now identifies the HS80 render KS interface
`{65E8773E-8F56-11D0-A3B9-00A0C9223196}` / `global` and connected
speaker category `{DFF21CE1-F70F-11D0-B917-00A0C9223196}`. The active
capture connector is `{DFF21BE1-F70F-11D0-B917-00A0C9223196}`,
with the capture interface category and the same reference `global`.
The DeviceTopology probe matched the HS80 model and denied capture at the
runtime direction gate. These are observed connector categories, not a direct
Kernel Streaming pin-factory category or all-inactive-path qualification.
The earlier SetupAPI report also shows the speaker association in the inbox
WM context. The candidate template therefore narrows the design to render +
speaker; the full AddReg remains intentionally absent. The reported MSFX
inventory omitted other properties and user values, and the publisher identity
is still pending. Neither a passing probe nor this template activates audio. Verify existing CAPX context and whether a composite EFX chain is
required; preserve the existing effect list, including Microsoft SFX and MFX. Device association
must not accidentally apply to the microphone endpoint. These are prerequisites to generating
the extension INF, the software-component INF, and signed catalogs. This repository intentionally
contains no installable INF; do not install the development DLL.

## Evidence / references
- Microsoft CAPX documentation (inbox WM effect CLSIDs):
  https://learn.microsoft.com/windows-hardware/drivers/audio/windows-11-apis-for-audio-processing-objects
- Device-specific componentized APO architecture:
  https://learn.microsoft.com/windows-hardware/drivers/audio/implementing-audio-processing-objects
- Windows hardware developer registration:
  https://learn.microsoft.com/windows-hardware/drivers/dashboard/hardware-program-register
- Certification, test signing and official deployment:
  https://learn.microsoft.com/windows-hardware/drivers/dashboard/code-signing-attestation

## Build and test
The GitHub Actions workflow uses a hosted Windows x64 runner. It runs portable DSP tests,
a process-local COM smoke test (no device installation), and compiles the panel. The output is
an unsigned development artifact. A successful CI run is not a Windows device-compatibility test.
The user needs no development software on their gaming PC to run the cloud build.

## Signing gate
No signing credentials are included or requested in this repository. The release workflow must
require a validated package, a qualified test device, a valid publisher signing setup, official
driver-signing/certification submission as applicable, and a successful signature verification.
No production release by self-signed/test-mode certificates; no Secure Boot or integrity changes.
