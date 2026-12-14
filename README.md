# DualDesk

DualDesk is a research and development project for an independent Windows
workspace hosted in a VM and accessed from a native Android client.

## Status

**Architecture, repository foundation, a validated control schema, an
unverified Hyper-V lifecycle/provisioning core, and an initial Android RDP
client.** The Android client can build a debug APK, open a FreeRDP session to
a manually entered RDP endpoint, and save endpoint addresses locally without
credentials. The host core can generate commands to create a Gen-2 Windows VM
from a user-supplied ISO, but this operation is covered only by fake-runner
tests and has not been verified on Windows. There is no runnable Windows
DualDesk pairing or verified end-to-end DualDesk session. Windows installer
and Android debug APK installers are being generated as GitHub Actions
artifacts; neither is a signed public release.
Mouse gestures currently use upstream FreeRDP behavior; a distinct true-touch
mode is not implemented. Do not infer support for GPU acceleration, games,
hardware video decoding, or touch keyboard behavior.

The initial architecture uses a separately licensed Windows guest in a VM and
the Windows Remote Desktop Protocol (RDP) for its interactive session. This
keeps the guest's windows and input separate from the laptop's host desktop.
It does **not** make the ASUS TUF Gaming F15's RTX 3050 Ti Laptop GPU shareable
with that guest.

## Repository map

- `windows-server/` — WPF server application plus Hyper-V lifecycle and
  initial provisioning core; guest setup and installer remain pending.
- `android-client/` — native Android launcher and pinned FreeRDP engine
  dependency; pairing and DualDesk-specific controls remain unimplemented.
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
3. The Android client opens an RDP session through FreeRDP. The upstream
   gesture-to-mouse behavior is not a separate DualDesk Mouse Mode and does
   not implement RDPEI touchscreen input.
4. The first release is LAN-only. Internet access, GPU sharing, and game
   compatibility are out of scope until they have an independently verified
   design and tests.

See [the audit](docs/technical-audit.md), [architecture](docs/architecture.md),
and [protocol notes](docs/protocol.md) for the reasoning and known limits.

The currently implemented host control-message schema can be tested with
`cd shared/protocol && npm ci && npm test`. This checks message shape only; it
does not establish a working network connection or application integration.
The RDP data path uses the RDP protocol, not these JSON control messages.
The Hyper-V lifecycle core unit tests can be run with
`dotnet test windows-server/tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj`;
they use a fake PowerShell runner and do not test Hyper-V on Windows.
Android endpoint validation and the debug APK build are covered by the
`Android client` GitHub Actions workflow. Its debug APK is an artifact, not a
tested release build.

## Prerequisites and validation

The Android client build requires Android SDK 36, build-tools 36.0.0, NDK
29.0.13113456, CMake 4.1.2, and Java 17. From the repository root, build and
test it with:

```sh
android-client/third_party/FreeRDP/client/Android/Studio/gradlew \
  --project-dir "$PWD/android-client" \
  :app:testDebugUnitTest :app:assembleDebug
```

The APK is written to
`android-client/app/build/outputs/apk/debug/app-debug.apk`. The current app
targets ARM64 for the Galaxy S24 Ultra. A successful build does not validate
connection, touch, decoding, performance, or device behavior.

The remaining system prerequisites are:

- A Windows development/test machine with a supported Windows edition and
  virtualization enabled in firmware.
- A separately licensed Windows guest, if Windows is used inside the VM.
- A Windows Pro/Enterprise/Education guest to host incoming built-in RDP
  connections.
- An RDP-enabled Windows guest and an Android device or emulator for
  end-to-end FreeRDP validation.
- The target ASUS laptop and Galaxy S24 Ultra for hardware, thermal, input,
  codec, latency, and stability tests.

Linux CI can validate protocol shape, Android endpoint parsing, and the Android
debug build, but it cannot establish Windows driver behavior, Hyper-V GPU
support, or results on a physical S24 Ultra.

## Security

Pairing secrets, signing keys, certificates, and machine-local configuration
must never be committed. The initial product scope is a trusted local network;
do not expose a server port to the public internet.

## License

No license has been selected. Until one is added, all rights remain with the
copyright holder; do not assume the source is licensed for redistribution or
reuse.
