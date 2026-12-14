# Android Client

The first native Android app accepts an IPv4 address or host name and RDP port,
then launches the pinned FreeRDP Android session. Windows credentials are
entered by the RDP session and are not placed in the connection URI or this
launcher. The current build is ARM64, targeting Android 10+.

This is a connection client, not yet a complete DualDesk client: QR pairing,
server discovery, control-plane integration, a DualDesk session toolbar, and
reconnect handling are not implemented. RDP addresses can be saved locally;
only the host and port are stored, never credentials. The session view and its
touch-to-mouse gestures come from upstream FreeRDP. There is no separate
DualDesk Mouse Mode, RDPEI multi-touch implementation, or Windows Touch
Keyboard validation; do not describe the existing gestures as true Windows
touch input.

Android SDK 36, build-tools 36.0.0, NDK, and CMake versions are pinned in
`build.gradle` and `.github/workflows/android-client.yml`. Build and run the
focused endpoint tests from the repository root:

```sh
android-client/third_party/FreeRDP/client/Android/Studio/gradlew \
  --project-dir "$PWD/android-client" \
  :app:testDebugUnitTest :app:assembleDebug
```

This produces `app/build/outputs/apk/debug/app-debug.apk`. GitHub Actions
uploads it as a debug artifact; it is not a signed release APK. The application
has not been validated on an emulator or a physical Galaxy S24 Ultra. Hardware
decoding, codec negotiation, RDP latency, audio, thermal behavior, peripherals,
and 120 FPS remain unverified.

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
