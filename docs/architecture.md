# Proposed architecture

## Product boundary

DualDesk is a remote console for a **separate Windows guest**, not a mirror or
remote-control layer for the host user's desktop. Host capture and host input
injection are prohibited in the initial design.

```text
Android client
  ├─ native video/audio decode and rendering
  ├─ Mouse Mode and Touchscreen Mode input controllers
  └─ local pairing / encrypted session transport
                 │ local network
                 ▼
Windows host controller ── VM lifecycle / configuration
                 │
                 ▼
Windows guest agent (inside the VM's interactive session)
  ├─ guest display capture and video encode
  ├─ guest audio capture
  ├─ mouse/keyboard input
  └─ touch-contact injection into the guest desktop
```

## Initial technology direction

These are architectural proposals, not implemented or device-validated facts.

| Component | Proposal | Reason / gate |
|---|---|---|
| Host controller and desktop UI | C#/.NET, WPF, MVVM | The .NET host-core library now wraps Hyper-V status/start/graceful-stop commands. The Windows UI is still proposed. Core unit tests use a fake runner; actual Hyper-V use requires Windows testing. |
| Guest capture/input agent | C++20 with Win32/WinRT APIs | Direct access to Windows capture, input injection, and audio APIs in the guest session. Requires Windows SDK and session-isolation tests. |
| Android client | Kotlin, Jetpack Compose, Android MediaCodec | Native UI, system peripheral support, and hardware decoder access. Must be profiled on S24 Ultra. |
| Streaming | WebRTC, H.264 first | Low-latency media, congestion control, encrypted transport, and input data channel. Codec and hardware-encoder selection are runtime capabilities. |
| Pairing and control schema | Versioned JSON control messages | Inspectable cross-platform control contract. Pairing must use a short-lived secret and authenticated encrypted session. |
| Virtual workspace | Dedicated Hyper-V Windows VM where supported | Provides a separate OS desktop and input boundary. Windows edition, guest license, and GPU support are deployment gates. |

No kernel display driver is in the first implementation path. The VM's virtual
display is the target output. If testing proves that the VM display adapter
cannot provide required modes, reassess a signed IddCx driver as a separate
project; do not silently substitute host-desktop capture.

## Data flow

1. The host controller starts or stops the configured VM.
2. A guest agent starts in the guest's interactive logon session and reports
   its available display modes, codecs, and audio capabilities.
3. The Android client pairs over the local network and negotiates a protected
   session. Internet exposure is disabled by design.
4. The guest agent captures the guest display and audio, then streams media.
5. The client decodes on Android's supported hardware path when available and
   renders in fullscreen or windowed/DeX use.
6. Input commands are routed only to the guest agent. Mouse Mode and
   Touchscreen Mode use distinct message types and Windows input APIs.

## Input invariants

- Mouse Mode uses cursor-relative motion, button, wheel, and keyboard events.
- Touchscreen Mode carries contact IDs, phases, normalized coordinates, and
  timestamps; the guest agent injects touch contacts. It must not translate
  these contacts into mouse messages.
- Coordinates are mapped from the rendered video viewport to guest pixels,
  including scaling, letterboxing, rotation, and crop.
- Releasing a session cancels all active contacts and pressed keys/buttons.
- Keyboard text entry and physical key events remain separate. The client must
  not claim that Android IME text is a Windows Touch Keyboard.
- Input injection is scoped to the guest interactive desktop; host desktop
  input is never targeted.

## Display and performance invariants

- Expose only modes reported as supported by the active guest display path.
- Track phone panel refresh, guest display refresh, and encoded stream FPS
  independently.
- Query encoder/decoder capabilities at runtime and report software fallback.
- 120 FPS and gaming support remain unavailable/undocumented until sustained
  end-to-end testing confirms them.

## Security boundary

- Initial release is LAN-only. Do not bind a public Internet listener.
- Pairing is explicit and revocable; pairing codes are short-lived and not
  persisted as plaintext secrets.
- Signaling and control traffic must be authenticated and encrypted.
- Media uses WebRTC's protected transport. Credentials and signing material
  are local configuration or CI secrets, never source files.
- The host controller requests only the privileges needed to manage the VM;
  the guest agent handles input in the guest rather than crossing into host
  desktops.

## Implementation gates

1. Inspect host Windows edition, exact hardware SKU, firmware virtualization,
   dGPU routing, and available Hyper-V features.
2. Prove an independently usable, licensed guest VM without GPU claims.
3. Prove guest display capture, H.264 streaming, audio, and reconnection.
4. Prove distinct mouse and multi-contact touch behavior in the guest.
5. Test Windows Touch Keyboard; document and implement the Windows OSK fallback
   if it is not reliable.
6. Evaluate accelerated encoding and 3D only on supported hardware.
7. Run sustained target-hardware tests before enabling high-FPS/game profiles.
