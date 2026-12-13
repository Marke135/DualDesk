# Proposed architecture

## Product boundary

DualDesk is a remote console for a **separate Windows guest**, not a mirror or
remote-control layer for the host user's desktop. Host capture and host input
injection are prohibited in the initial design.

```text
Android client
  ├─ native Android connection UI
  ├─ FreeRDP native client over JNI
  ├─ future Mouse Mode and RDPEI Touchscreen Mode
  └─ RDP graphics/audio rendering
       │ LAN control plane                 │ RDP/TLS/NLA data plane
       ▼                                   ▼
Windows host controller ── VM lifecycle ── Windows guest RDP host
       │                                   ├─ guest logon session
       └─ display state / endpoint         ├─ guest graphics and audio
                                           └─ guest mouse, keyboard, touch
```

## Initial technology direction

These are architectural proposals, not implemented or device-validated facts.

| Component | Proposal | Reason / gate |
|---|---|---|
| Host controller and desktop UI | C#/.NET, WPF, MVVM | The .NET host-core library now wraps Hyper-V status/start/graceful-stop commands. The Windows UI is still proposed. Core unit tests use a fake runner; actual Hyper-V use requires Windows testing. |
| Windows guest session | Windows Pro/Enterprise/Education RDP host | Built-in RDP provides the initial remote-session graphics, audio, display, and input path. Guest edition, NLA, TLS certificate validation, and LAN reachability are prerequisites. |
| Android client | Native Android UI + FreeRDP native library | The initial Java launcher opens an RDP endpoint through FreeRDP 3.33.0. AndroidX Core is constrained to 1.18.0 to build with SDK 36; verify this override when updating dependencies. This is not yet a full DualDesk client, and upstream gestures do not implement direct touch. |
| Touchscreen Mode | FreeRDP RDPEI client API | RDP's Input Event Extension carries touch-contact frames to the remote user session. DualDesk must implement and test contact IDs, coordinates, multi-touch, cancellation, and mode switching; mouse-event substitution is forbidden. |
| RDP graphics/audio | Windows RDP stack | Avoids implementing Windows desktop capture and an independent media transport initially. Actual codec negotiation, hardware decoding, refresh rate, and latency are determined by the Windows guest and FreeRDP Android build. |
| Host control protocol | Versioned JSON control messages | Separate from RDP media/input. It is intended for VM lifecycle/status and pairing, not for duplicating RDP input or media. |
| Virtual workspace | Dedicated Hyper-V Windows VM where supported | Provides a separate OS desktop and input boundary. Windows edition, guest license, and GPU support are deployment gates. |

The first implementation path does not install a custom display driver or
capture the host desktop. RDP creates the guest user's remote display and
negotiates display changes through the RDP client/server capabilities. Only
verified modes may be exposed by the UI.

## Data flow

1. The host controller starts or stops the configured VM and reports its
   current state.
2. The guest OS exposes RDP only on the local network, with Network Level
   Authentication enabled. The RDP certificate is validated/pinned by the
   client; Windows account credentials are entered separately from pairing.
3. The initial Android launcher accepts a host name/address and port, then
   opens a FreeRDP session to the guest's RDP endpoint. It does not yet pair
   with the Windows host controller or capture the host user's desktop.
4. RDP negotiates the remote display, transports graphics/audio, and carries
   mouse, keyboard, and (when implemented) RDPEI touch contacts.
5. The Android client renders the session in fullscreen or a resizable DeX
   window and reports the decoder/codec path it actually uses.

## Input invariants

- Mouse Mode uses RDP cursor/button/wheel/keyboard events.
- Touchscreen Mode uses RDP RDPEI contact events, not mouse messages. The
  current upstream FreeRDP Android view's gesture-to-mouse behavior must not be
  mistaken for the required direct-touch implementation.
- Coordinates are mapped from the rendered guest display to the negotiated
  RDP desktop size, including scaling, letterboxing, rotation, and crop.
- Releasing a session cancels all active RDPEI contacts and pressed
  keys/buttons.
- Keyboard text entry and physical key events remain separate. The client must
  not claim that Android IME text is a Windows Touch Keyboard.
- RDP input is scoped to the guest RDP session; host desktop input is never
  targeted.

## Display and performance invariants

- Expose only modes reported as supported by the active guest display path.
- Track phone panel refresh, guest display refresh, and encoded stream FPS
  independently.
- Query RDP codec and Android decoder capabilities at runtime and report
  software fallback. Do not assume FreeRDP uses Android MediaCodec.
- 120 FPS and gaming support remain unavailable/undocumented until sustained
  end-to-end testing confirms them.

## Security boundary

- Initial release is LAN-only. Do not bind a public Internet listener.
- Pairing is explicit and revocable; pairing codes are short-lived and not
  persisted as plaintext secrets.
- The host control channel must be authenticated and encrypted. The RDP data
  path must require NLA and validate TLS identity.
- Never put Windows credentials in QR codes or source. Pairing trust and RDP
  user authentication are distinct.
- Do not expose RDP to the public Internet. The host controller requests only
  privileges needed to manage the VM; all interactive input targets the guest.

## Implementation gates

1. Inspect host Windows edition, exact hardware SKU, firmware virtualization,
   dGPU routing, and available Hyper-V features.
2. Prove an independently usable, licensed guest VM without GPU claims.
3. Prove guest RDP access, TLS/NLA, audio, dynamic display changes, and
   reconnection from FreeRDP on Android.
4. Implement and prove separate mouse and multi-contact RDPEI touch modes.
5. Test Windows Touch Keyboard in the remote session; document and implement
   Windows OSK as an explicitly named fallback if needed.
6. Measure FreeRDP's actual Android decoder; investigate MediaCodec integration
   only if supported and testable.
7. Evaluate accelerated 3D only on supported hardware; run sustained
   target-hardware tests before enabling high-FPS/game profiles.
