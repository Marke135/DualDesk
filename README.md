# DualDesk

DualDesk is a research and development project for an independent Windows
workspace streamed from a Windows laptop to a native Android client.

## Status

**Architecture, repository foundation, an initial validated control schema,
and an unverified Hyper-V lifecycle core.** There is no runnable server
application, Android application, installer, APK, virtual-display driver, or
streaming implementation in this repository yet. Do not use this repository as
a working remote-desktop product or infer support for GPU acceleration, games,
or touch keyboard behavior.

The initial architecture uses a separately licensed Windows guest in a VM.
This keeps the guest's windows and input separate from the laptop's host
desktop. It does **not** make the ASUS TUF Gaming F15's RTX 3050 Ti Laptop GPU
shareable with that guest.

## Repository map

- `windows-server/` — planned Windows host controller and guest-side agent.
- `android-client/` — planned native Android client.
- `shared/` — planned protocol definitions and cross-platform contracts.
- `docs/` — technical audit, architecture, protocol, and limitations.
- `scripts/` — reproducible development and test scripts, when implemented.
- `releases/` — local release output; binaries are not committed.
- `.github/` — Copilot instructions and, once buildable projects exist, CI.

## Current architecture direction

1. A Windows host controller manages a dedicated VM; it never captures or
   injects input into the host user's desktop.
2. A guest agent runs inside the VM's interactive Windows session. It is
   responsible for guest-display capture, audio capture, streaming, and input.
3. The Android app decodes the stream natively and sends input to the guest
   agent. Mouse mode and touch-injection mode are separate input paths.
4. The first release is LAN-only. Internet access, GPU sharing, and game
   compatibility are out of scope until they have an independently verified
   design and tests.

See [the audit](docs/technical-audit.md), [architecture](docs/architecture.md),
and [protocol notes](docs/protocol.md) for the reasoning and known limits.

The currently implemented shared control-message schema can be tested with
`cd shared/protocol && npm ci && npm test`. This checks message shape only; it
does not establish a working network connection or application integration.
The Hyper-V lifecycle core unit tests can be run with
`dotnet test windows-server/tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj`;
they use a fake PowerShell runner and do not test Hyper-V on Windows.

## Prerequisites and validation

No application build commands are available yet. Before implementation can be
built or tested, the project needs:

- A Windows development/test machine with a supported Windows edition and
  virtualization enabled in firmware.
- A separately licensed Windows guest, if Windows is used inside the VM.
- Android SDK/Gradle and a device or emulator for Android validation.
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
