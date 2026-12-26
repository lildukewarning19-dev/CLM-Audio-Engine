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
The reviewed source from the reference PC has base driver version 10.0.26100.10248
and the generic USBAudio section. Together with the earlier SetupAPI observations,
it identifies the six factory speaker-root properties: display name, SFX, MFX, UI
CLSID and the two default streaming-mode lists. The source also confirms the
Microsoft WM CAPX context and association for the speaker. The companion APO INF
corroborates the WM effect registrations. No Microsoft source files or private
user-effect values are distributed with CLM.

The candidate now declares those same six properties at their original effect
positions in the higher-priority FX store, retains the WM context, and adds
CLM only as EFX with a separate CAPX context. It provisions the CLM default profile
as disabled and creates user subkeys without writing any user values. It uses the
observed render interface and a specific speaker association, not ANY or capture.
The remaining installation placeholders (publisher, hardware component ID and
date) are deliberately unresolved. This remains a design template, not an INF
to install.

This is a source-level comparison, not proof that Endpoint Builder selects the
expected store on the actual device. Check the effective graph and whether it
uses the render or audio interface, verify all capture paths and OEM effects,
and check that existing user settings survive install/reboot/uninstall. Run WDK
checks on the real approved package, verify official signatures, and perform
physical A/B and rollback trials before releasing. No registry modification or
installation has occurred.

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
