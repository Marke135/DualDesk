# Android Client

The first native Android app accepts an IPv4 address or host name and RDP port,
then launches the pinned FreeRDP Android session. Windows credentials are
entered by the RDP session and are not placed in the connection URI or this
launcher. The current build is ARM64, targeting Android 10+.

The client can scan the server's pairing QR, ask for the separately displayed
one-time code, pin the server's HTTPS certificate, and store the returned
device token encrypted with an Android Keystore AES key. It can check, start,
stop, and revoke its paired workspace through the JSON control protocol.
RDP addresses can be saved locally; only the host and port are stored, never
credentials. Before connecting, the client can request automatic, 1280×720,
1600×900, 1920×1080, 2560×1440, 3120×1440, or a validated custom desktop size
through FreeRDP's `/size` setting. This is an RDP client request, not proof that
the guest accepted the size; automatic remains the default. The session view
and its touch-to-mouse gestures come from upstream FreeRDP. There is no separate
DualDesk Mouse Mode, RDPEI multi-touch implementation, or Windows Touch Keyboard
validation; do not describe the existing gestures as true Windows touch input.
An optional Game connection profile requests the `lan` network preset and RDP
graphics channel while disabling wallpaper, themes, font smoothing, window
dragging, and menu animations. These are best-effort client requests, not a
hardware-decoding, codec, frame-rate, or latency guarantee.
Guest audio redirection is requested by default and can be disabled in the
connection form; playback still depends on guest policy and RDP negotiation.
The client also requests FreeRDP automatic reconnect by default; this depends
on the server's reconnect support and cannot recover every network failure.

The server stores its TLS private key and paired tokens in a DPAPI-protected
file for the current Windows user, so restarting the app does not require
pairing again. The scanned QR is not a credential; never add a pairing token
or Windows password to it. The RDP guest address is still entered separately
because automatic guest provisioning and RDP configuration have not been
implemented.
When Hyper-V reports a running guest IPv4 address, the Android workspace
status action fills that address and port 3389 into the RDP form. It does not
start the RDP session or provide credentials. Guest IP reporting depends on
Hyper-V integration data, and a Default Switch/NAT address may not be
reachable from the phone; use an external switch for direct LAN connectivity.

Android SDK 36, build-tools 36.0.0, NDK, and CMake versions are pinned in
`build.gradle` and `.github/workflows/android-client.yml`. Build and run the
focused client unit tests from the repository root:

```sh
android-client/third_party/FreeRDP/client/Android/Studio/gradlew \
  --project-dir "$PWD/android-client" \
  :app:testDebugUnitTest :app:assembleDebug
```

This produces `app/build/outputs/apk/debug/app-debug.apk`. GitHub Actions
uploads it as a debug artifact; it is not a signed release APK. The application
has not been validated on an emulator or a physical Galaxy S24 Ultra. Hardware
decoding, codec negotiation, RDP latency, audio, thermal behavior, peripherals,
and 120 FPS remain unverified. Resolution selection does not configure a target
frame rate, bitrate, or host-side virtual monitor.

Download the installable debug APK from the `DualDesk-Android-debug` artifact
attached to a successful `Android client` workflow run. It is signed with the
CI debug key and is intended for testing; it is not a distributable production
release or a supported update channel.

FreeRDP is included as a submodule pinned to upstream release `3.33.0`; its
MPL-2.0 license is at
`third_party/FreeRDP/LICENSE`. Its Android build also compiles native media
dependencies; review their upstream license notices before distributing
artifacts.

The client uses SDK 36. FreeRDP 3.33.0's AndroidX Core 1.19 dependency requires
SDK 37, so the project constrains Core and Core KTX to 1.18.0 for the available
toolchain. This compatibility override is build-tested in CI and must be
revisited when the project adopts SDK 37.
