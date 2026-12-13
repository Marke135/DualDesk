# DualDesk technical audit

**Audit scope:** proposed target hardware and current Windows/Android APIs.
This is a design audit, not a result from testing the target laptop or phone.
Exact Windows edition, BIOS configuration, GPU driver, firmware routing, memory,
and thermals have not been inspected on the target machine.

## Capability matrix

| Capability | Feasibility | Constraints |
|---|---|---|
| Two independent workspaces | **Yes, through a separate VM.** A guest OS has its own processes, windows, logon, and input while the host remains in use. | Windows Virtual Desktops are window groups, not isolated sessions. Windows Enterprise multi-session is restricted to Azure Virtual Desktop for production use. Windows Server RDS is a separate licensed deployment. |
| Concurrent applications | **Yes, host and guest can run at once.** | CPU, RAM, storage, power, and cooling are shared. The guest Windows installation needs an appropriate license. |
| Hardware GPU acceleration in guest | **Unverified and not a baseline capability.** | Microsoft's Hyper-V guidance says DDA/GPU-P are unsupported on client OS/desktop-class hardware. GPU-P needs compatible server hardware, a supported GPU and driver stack; do not infer support from the RTX brand or model. |
| DirectX and games | **Not guaranteed on this laptop/VM combination.** | A generic virtual display is not a gaming GPU. DDA assigns an entire device to one VM, rather than sharing it, and laptop display routing/firmware may prevent a usable configuration. No game should be advertised as compatible before testing. |
| Virtual monitor | **Yes, as a guest VM display.** | Modes depend on the VM display adapter and guest driver. A host-side virtual monitor would require an Indirect Display Driver (IddCx) and signed driver deployment; that is not the selected first path. |
| Screen capture | **Yes, from a process running in the guest.** | Windows Graphics Capture and Desktop Duplication expose desktop frames for capture. Capture must target the guest display, not the host desktop. Secure desktop, protected content, and some system UI can be unavailable. |
| Touch input | **Partially, using Windows touch injection in the guest.** `InjectTouchInput` can inject touch contacts; it is not mouse-event emulation. | The input agent must run in the target guest session because injected input is delivered to the desktop of the process's session. This is touch input injection, not a physical HID digitizer; gesture and app compatibility require tests. |
| Windows Touch Keyboard | **Unknown until tested in the guest.** | Windows touch keyboard behavior depends on the guest shell, text control, and touch state. If it does not appear reliably, use Windows OSK inside the guest as an explicitly named fallback. Never present Android IME input as the Windows keyboard. |
| 1080p / 60 FPS | **A test target, not a promise.** | Depends on guest capture, encoder, Wi-Fi, decoder capability, frame pacing, power, and temperature. |
| 1080p / 120 FPS | **Not promised.** | The S24 Ultra panel supports up to 120 Hz, but panel refresh is separate from guest monitor refresh and stream FPS. The complete pipeline must sustain the target before it is selectable or advertised. |

## Target hardware implications

ASUS lists the 2021 TUF Gaming F15 configuration family with an i5-11400H and
RTX 3050 Ti Laptop GPU with 4 GB GDDR6. This is useful for local rendering and
potential hardware video encoding on the host, but does not establish
Hyper-V GPU partitioning or passthrough support. The exact laptop SKU, firmware,
Optimus/MUX routing, driver, and host Windows edition remain unknown.

Samsung lists the Galaxy S24 Ultra display as 3120 × 1440 and up to 120 Hz.
Android `MediaCodec` exposes codec capabilities and performance points at
runtime; DualDesk must query the real device rather than assume H.264, HEVC, or
AV1 support at a requested resolution and frame rate.

## Technology findings

- **Hyper-V VM:** provides a real OS boundary for the second workspace. It is
  the initial candidate where the host Windows edition supports Hyper-V.
  Windows Home does not provide the Hyper-V role; the edition must be checked.
- **Windows multi-session/RDS:** Windows client multi-session is not a
  generally deployable consumer feature. Windows Server RDS supports multiple
  interactive sessions but requires Windows Server deployment and RDS CALs;
  it does not make the laptop GPU automatically shareable.
- **DDA and GPU-P:** DDA passes a whole device to a VM, so it is not GPU sharing.
  Microsoft documents GPU-P for supported server hardware and GPU/driver
  combinations, not as a guaranteed feature for this gaming laptop.
- **Windows Graphics Capture / Desktop Duplication:** appropriate capture APIs
  for frames from the guest display. They do not create an independent Windows
  session by themselves.
- **Pointer Input API:** `InjectTouchInput` delivers touch contacts to the
  process's session desktop. A guest-side input agent is therefore required.
- **Android MediaCodec:** use runtime codec capabilities/performance points;
  software fallback must be visible and must not be reported as hardware
  decoding.
- **WebRTC:** proposed transport for interactive low-latency media and control
  on the local network. Internet traversal is not part of the initial scope.

## Decision and alternatives

The best fit for independent host/guest operation on the current design is a
dedicated Windows VM with a guest-side streaming/input agent. The initial
acceptance target is independent desktop applications with LAN streaming and
mouse/keyboard input. Touch injection and guest Touch Keyboard behavior are
separate validation gates.

The target GPU is **not** accepted as a shared gaming GPU. If hardware-accelerated
3D in the guest is mandatory, the alternatives are a vendor-supported
GPU-partitioning server platform or a dedicated second GPU/physical computer.
Both change the hardware and licensing assumptions. A VM with software/basic
graphics must not be described as a gaming PC.

## Required validation before hardware claims

1. Record Windows edition/build, BIOS virtualization/IOMMU settings, exact
   laptop SKU, GPU driver, and whether the display is wired through the iGPU or
   dGPU.
2. Confirm VM creation, guest licensing, and independent host/guest use.
3. Measure guest capture/encode/decode at each requested resolution and FPS.
4. Verify actual codec acceleration on the Android device using `MediaCodec`.
5. Test mouse injection and multi-contact touch injection in the guest.
6. Verify whether the Windows Touch Keyboard appears and remains inside the
   streamed guest workspace.
7. Measure latency, dropped frames, network recovery, power, and temperatures
   during a sustained session on the target laptop and S24 Ultra.

## Sources

- [Microsoft: Windows Enterprise multi-session FAQ](https://learn.microsoft.com/en-us/azure/virtual-desktop/windows-multisession-faq)
- [Microsoft: Hyper-V GPU assignment/partitioning troubleshooting](https://learn.microsoft.com/en-us/troubleshoot/windows-server/virtualization/troubleshoot-hyper-v-gpu-assignment-partitioning-passthrough-issues)
- [Microsoft: GPU partitioning](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/gpu-partitioning)
- [Microsoft: DDA graphics devices](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/deploy/deploying-graphics-devices-using-dda)
- [Microsoft: RDS CAL licensing](https://learn.microsoft.com/en-us/windows-server/remote/remote-desktop-services/rds-client-access-license)
- [Microsoft: Indirect Display Driver model](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/indirect-display-driver-model-overview)
- [Microsoft: Windows screen capture](https://learn.microsoft.com/en-us/windows/apps/develop/media-authoring-processing/screen-capture)
- [Microsoft: Desktop Duplication API](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/desktop-dup-api)
- [Microsoft: `InjectTouchInput`](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-injecttouchinput)
- [Microsoft: Touch Keyboard behavior](https://learn.microsoft.com/en-us/windows/apps/develop/input/respond-to-the-presence-of-the-touch-keyboard)
- [ASUS: 2021 TUF Gaming F15 specifications](https://www.asus.com/ca-en/laptops/for-gaming/tuf-gaming/2021-asus-tuf-gaming-f15/techspec/)
- [Samsung: Galaxy S24 Ultra specifications](https://www.samsung.com/ae/smartphones/galaxy-s24-ultra/specs/)
- [Android: MediaCodec performance capabilities](https://developer.android.com/media/optimize/performance/codec)
