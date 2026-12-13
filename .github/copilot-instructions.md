# Copilot instructions for DualDesk

## Project status and architecture

DualDesk is intended to provide a second, independent Windows workspace on an
Android device. The host desktop must remain untouched. The chosen initial
direction is a separately licensed Windows VM plus a guest-side streaming and
input agent; it is not host desktop mirroring and it does not assume GPU
sharing. See `docs/technical-audit.md` and `docs/architecture.md`.

The repository currently contains architecture documentation, initial
control-message schema tests, and an unverified Hyper-V lifecycle core. There
is no end-to-end app. Do not invent completed capabilities, add nonfunctional
UI controls, claim successful hardware tests, or generate release artifacts
without a working build.

## Directory responsibilities

- `windows-server/`: host controller/UI and guest-side Windows agent.
- `android-client/`: native Kotlin Android application.
- `shared/`: versioned protocol schemas and cross-platform contracts.
- `docs/`: audit, architecture, protocol, test evidence, and limitations.
- `scripts/`: reproducible development/test helpers.
- `releases/`: generated local release artifacts; do not commit binaries.
- `.github/`: this guidance and CI workflows for actual projects.

## Technology direction

- Host core: C#/.NET 10; the initial Hyper-V lifecycle manager has unit tests
  with a fake command runner. Host UI: C#/.NET WPF and MVVM, subject to Windows
  build and VM validation.
- Guest capture/input agent: C++20 Win32/WinRT in the guest interactive session.
- Android: Kotlin and Jetpack Compose; use Android `MediaCodec` capabilities at
  runtime and support physical input devices through native Android APIs.
- Streaming: WebRTC proposal; H.264 is the first codec candidate, not an
  unconditional hardware-acceleration claim.
- Shared control messages: versioned JSON envelope documented in
  `docs/protocol.md`.

These choices are proposed, not implemented. Reassess them only with explicit
compatibility/build evidence and update the documentation with the change.

## Non-negotiable isolation and input rules

- Never capture the host user's desktop to represent the second workspace.
- Never inject remote input into the host desktop.
- The guest-side agent captures and injects only within the guest session.
- Mouse Mode is mouse input. Touchscreen Mode is Windows touch-contact
  injection and must never be implemented as disguised mouse clicks.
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

There are no runnable application projects yet. The initial protocol schema
tests run with `cd shared/protocol && npm ci && npm test`; host-core unit tests
run with `dotnet test windows-server/tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj`.
Do not claim a build or test passed until an actual command has run
successfully. Windows-specific
capture, input injection, Hyper-V, and driver work must be built/tested on
Windows. Android decoding, peripherals, DeX, thermal behavior, and device
performance need emulator tests plus clearly labeled physical-device tests.
Never report emulator results as S24 Ultra results.

Before adding CI, ensure its commands correspond to real project files and its
status accurately reflects success/failure. Installer generation and driver
signing must not be represented as available until the required Windows
toolchain, certificates, and tests are configured.

## Completion criteria for new functionality

For each feature, add focused tests or an explicit hardware-validation record,
update the protocol/docs if externally observable behavior changes, and report
unverified limitations. A successful compile alone does not establish
independent sessions, correct touch behavior, GPU acceleration, low latency,
or game compatibility.
