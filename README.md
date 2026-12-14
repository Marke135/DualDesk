# DualDesk

DualDesk is a research and development project for an independent Windows
workspace hosted in a VM and accessed from a native Android client.

## Status

**WPF Windows Server, a Hyper-V VM lifecycle/provisioning core, an HTTPS LAN
pairing/control API, and a native Android RDP client.** The server presents a
certificate-pinned QR and one-use pairing code; Android stores its paired
token in Android Keystore and can query/start/stop the workspace. The Windows
dashboard lists paired devices and can revoke them; certificate and token
state survives restarts through current-user DPAPI encryption. The Android
client can open an RDP session to a manually entered guest endpoint and save
addresses locally without credentials. CI builds a Windows installer and an
installable Android debug APK. These builds do not prove Hyper-V VM creation
on the target laptop or a complete Windows-guest-to-phone RDP session.
Provisioning is command-tested but not yet verified on a physical Hyper-V
host.
Mouse gestures currently use upstream FreeRDP behavior; a distinct true-touch
mode is not implemented. Do not infer support for GPU acceleration, games,
hardware video decoding, or touch keyboard behavior.

The initial architecture uses a separately licensed Windows guest in a VM and
the Windows Remote Desktop Protocol (RDP) for its interactive session. This
keeps the guest's windows and input separate from the laptop's host desktop.
It does **not** make the ASUS TUF Gaming F15's RTX 3050 Ti Laptop GPU shareable
with that guest.

## Repository map

- `windows-server/` — WPF server application, HTTPS pairing/control listener,
  Hyper-V lifecycle/provisioning core, and installer recipe.
- `android-client/` — native Android app, pinned FreeRDP engine, QR pairing,
  encrypted control credentials, and RDP endpoint launcher.
- `shared/` — versioned protocol definitions and cross-platform contracts.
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

The host control-message schema can be tested with
`cd shared/protocol && npm ci && npm test`. Windows CI also exercises the
HTTPS control listener, pairing, token-authenticated workspace commands, and
revocation using a fake VM command runner. The HTTPS tests run on .NET without
WPF; their state protector is an AES-GCM test double except on Windows, where
the restart test exercises DPAPI.
The RDP data path uses the RDP protocol, not these JSON control messages.
The Hyper-V lifecycle core unit tests can be run with
`dotnet test windows-server/tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj`;
they use a fake PowerShell runner and do not test Hyper-V on Windows.
Android endpoint and QR configuration validation plus debug APK build are
covered by the `Android client` GitHub Actions workflow. The APK and Windows
installer are downloadable from their successful workflow run artifacts; they
are test builds, not production releases. The installer is not code-signed;
the APK is signed with the CI debug key.

## Installation and first connection

1. On a supported Windows edition, enable Hyper-V and firmware virtualization,
   then download and run the `DualDesk-Server-Windows-Installer` artifact from
   a successful Windows workflow. Approve the administrator prompt.
2. Obtain a licensed Windows ISO. In DualDesk Server, select the ISO, select
   an existing Hyper-V virtual switch (an external switch is needed if the
   phone must reach the guest directly), set CPU/memory, and create the VM.
3. Install Windows in the VM using Hyper-V Manager/VMConnect. Inside the guest,
   enable Remote Desktop, use a password-protected account, keep NLA enabled,
   and ensure the guest firewall permits RDP only on the trusted LAN. Guest
   installation, RDP setup, and discovering the guest IP are manual today.
4. On the host, run DualDesk Server. Scan its QR in the Android app and enter
   the one-time pairing code shown separately in the Windows window. This
   pairs the Android device to the host control API; it does not contain RDP
   credentials and does not itself open an RDP session.
5. Use the Android workspace controls to start/check/stop the VM. When
   Hyper-V reports a running guest IPv4 address, the client fills the RDP
   address and standard port 3389 automatically; otherwise enter it manually.
   Enter the Windows guest credentials only in FreeRDP.

The host control listener uses TCP 47821/TLS and the installer adds a local
subnet-only Windows Firewall rule. The guest RDP firewall rule is separate.
The host TLS certificate and paired-device tokens are DPAPI-encrypted in the
current Windows user's local application data and survive app restarts. Keep
running DualDesk Server as the same Windows account. Removing its protected
state file invalidates existing pairings; clients must then scan the new QR
and pair again.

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
