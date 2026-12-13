# DualDesk

DualDesk is a research and development project for an independent Windows
workspace hosted in a VM and accessed from a native Android client.

## Status

**Architecture, repository foundation, an initial validated control schema,
and an unverified Hyper-V lifecycle core.** There is no runnable server
application, Android application, installer, APK, or end-to-end remote session
in this repository yet. Do not use this repository as a working remote-desktop
product or infer support for GPU acceleration, games, or touch keyboard
behavior.

The initial architecture uses a separately licensed Windows guest in a VM and
the Windows Remote Desktop Protocol (RDP) for its interactive session. This
keeps the guest's windows and input separate from the laptop's host desktop.
It does **not** make the ASUS TUF Gaming F15's RTX 3050 Ti Laptop GPU shareable
with that guest.

## Repository map

- `windows-server/` — host VM controller (core lifecycle operations are
  implemented); planned Windows desktop UI and provisioning.
- `android-client/` — planned native Kotlin client using the FreeRDP engine.
- `shared/` — planned protocol definitions and cross-platform contracts.
- `docs/` — technical audit, architecture, protocol, and limitations.
- `scripts/` — reproducible development and test scripts, when implemented.
- `releases/` — local release output; binaries are not committed.
- `.github/` — Copilot instructions and, once buildable projects exist, CI.

## Current architecture direction

1. A Windows host controller manages a dedicated VM; it never captures or
   injects input into the host user's desktop.
2. The Windows guest hosts an RDP session. Windows RDP handles display,
   graphics, audio, and input transport; it does not use a custom guest capture
   agent in the first implementation path.
3. The native Android client uses FreeRDP. Mouse Mode and RDPEI touchscreen
   input are separate client input paths; true touch requires explicit
   multi-contact integration and tests.
4. The first release is LAN-only. Internet access, GPU sharing, and game
   compatibility are out of scope until they have an independently verified
   design and tests.

See [the audit](docs/technical-audit.md), [architecture](docs/architecture.md),
and [protocol notes](docs/protocol.md) for the reasoning and known limits.

The currently implemented host control-message schema can be tested with
`cd shared/protocol && npm ci && npm test`. This checks message shape only; it
does not establish a working network connection or application integration.
The RDP data path uses the RDP protocol, not these JSON control messages.
The planned RDP data path uses the RDP protocol, not these JSON control
messages.
The Hyper-V lifecycle core unit tests can be run with
`dotnet test windows-server/tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj`;
they use a fake PowerShell runner and do not test Hyper-V on Windows.

## Prerequisites and validation

No application build commands are available yet. Before implementation can be
built or tested, the project needs:

- A Windows development/test machine with a supported Windows edition and
  virtualization enabled in firmware.
- A separately licensed Windows guest, if Windows is used inside the VM.
- A Windows Pro/Enterprise/Education guest to host incoming built-in RDP
  connections.
- Android SDK, Gradle, NDK, CMake, and a device or emulator for FreeRDP Android
  validation.
- The target ASUS laptop and Galaxy S24 Ultra for hardware, thermal, input,
  codec, latency, and stability tests.

Linux CI can later validate shared protocol and Android components, but it
cannot establish Windows driver behavior, Hyper-V GPU support, or results on a
physical S24 Ultra.

## Security

Pairing secrets, signing keys, certificates, and machine-local configuration
must never be committed. The initial product scope is a trusted local network;
do not expose a server port to the public internet.

## License

No license has been selected. Until one is added, all rights remain with the
copyright holder; do not assume the source is licensed for redistribution or
reuse.
