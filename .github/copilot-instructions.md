# Copilot instructions for DualDesk

## Project status and architecture

DualDesk is intended to provide a second, independent Windows workspace on an
Android device. The host desktop must remain untouched. The chosen initial direction is a
separately licensed Windows VM with its own RDP host and a native Android
FreeRDP client; RDP carries graphics/audio/input, rather than a custom capture
agent. It is not host desktop mirroring and does not assume GPU sharing. See
`docs/technical-audit.md` and `docs/architecture.md`.

The repository currently contains a WPF Windows Server, a Hyper-V
lifecycle/provisioning core, a pinned-HTTPS LAN control API, and a native
Android RDP client with QR pairing. Control API tests use real HTTPS and a
fake Hyper-V command runner; its control library is separate from the WPF
shell and tests can run without a Windows desktop runtime. The VM has not been
exercised on physical Hyper-V. No end-to-end guest RDP session has been
validated. Do not invent
completed capabilities, add nonfunctional UI controls, claim successful
hardware tests, or generate release artifacts without a working build.

## Directory responsibilities

- `windows-server/`: host VM controller/UI and Windows guest provisioning.
- `android-client/`: native Android application and pinned FreeRDP submodule.
- `shared/`: versioned protocol schemas and cross-platform contracts.
- `docs/`: audit, architecture, protocol, test evidence, and limitations.
- `scripts/`: reproducible development/test helpers.
- `releases/`: generated local release artifacts; do not commit binaries.
- `.github/`: this guidance and CI workflows for actual projects.

## Technology direction

- Host core: C#/.NET 10; Hyper-V lifecycle/provisioning unit tests use a fake
  command runner. Host UI: C#/.NET WPF with a local HTTPS pairing/control
  listener.
- Guest session: Windows RDP host with TLS/NLA, in a separately licensed VM.
- Android: native Android UI over FreeRDP's native/JNI client. The initial
  connection launcher is Java; hardware decoding is unverified and must be
  measured at runtime.
- Touchscreen Mode: FreeRDP RDPEI touch-contact API. The upstream Android
  gesture view may map taps to mouse input; do not assume it meets our
  touchscreen requirement.
- Shared control messages: versioned JSON envelope documented in
  `docs/protocol.md`; HTTPS uses TCP 47821 and pairing is QR fingerprint
  pinning plus a separately displayed one-time code.

GPU sharing and the interactive RDP guest remain unverified. Reassess
architecture only with explicit compatibility/build evidence and update the
documentation with the change.

## Non-negotiable isolation and input rules

- Never capture the host user's desktop to represent the second workspace.
- Never inject remote input into the host desktop.
- RDP input must target only the guest remote session.
- Mouse Mode uses RDP mouse input. Touchscreen Mode uses RDPEI touch-contact
  frames and must never be implemented as disguised mouse clicks.
- Android IME text is not the Windows Touch Keyboard. Test the Windows guest
  Touch Keyboard; if unavailable, expose Windows OSK as a named fallback.
- Cancel pressed keys, buttons, and active touch contacts on disconnect, mode
  change, or session stop.
- GPU-P/DDA, games, 120 FPS, arbitrary display modes, and S24 Ultra performance
  are unsupported until verified on target hardware.

## Security

- Initial scope is local-network only; do not add public Internet listeners.
- Require authenticated encryption and explicit, revocable device pairing.
- Never check secrets, certificates, signing keys, machine-local config, or
  generated binaries into git.
- Validate all network messages, impose bounds/rate limits, and fail closed on
  invalid protocol versions or input lifecycles.

## Build and test guidance

The Android endpoint tests and debug APK build use
`android-client/third_party/FreeRDP/client/Android/Studio/gradlew` with
`--project-dir android-client`; the required SDK/NDK/CMake versions are pinned
in the Android workflow. Protocol schema tests run with
`cd shared/protocol && npm ci && npm test`; host-core unit tests run with
`dotnet test windows-server/tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj`;
control listener integration tests run with
`dotnet test windows-server/tests/DualDesk.Server.Tests/DualDesk.Server.Tests.csproj`.
Do not claim a build or test passed until an actual command has run
successfully. Hyper-V and RDP guest integration must be tested on Windows.
FreeRDP native builds, Android decoding, peripherals, DeX, thermal behavior,
and device performance need emulator tests plus clearly labeled
physical-device tests.
Never report emulator results as S24 Ultra results.

CI creates an installer and a debug APK as workflow artifacts. The installer
is not code-signed and the APK uses a CI debug key; do not describe either as
a production release.

## Completion criteria for new functionality

For each feature, add focused tests or an explicit hardware-validation record,
update the protocol/docs if externally observable behavior changes, and report
unverified limitations. A successful compile alone does not establish
independent sessions, correct touch behavior, GPU acceleration, low latency,
or game compatibility.
