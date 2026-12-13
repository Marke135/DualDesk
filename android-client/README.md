# Android Client

The first native Android app accepts an IPv4 address or host name and RDP port,
then launches the pinned FreeRDP Android session. Windows credentials are
entered by the RDP session and are not placed in the connection URI or this
launcher. The current build is ARM64, targeting Android 10+.

This is a connection client, not yet a complete DualDesk client: QR pairing,
server discovery, saved devices, control-plane integration, a DualDesk session
toolbar, and reconnect handling are not implemented. The session view and its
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

FreeRDP is included as a submodule pinned to upstream release `3.33.1`; its
MPL-2.0 license is at
`third_party/FreeRDP/LICENSE`. Its Android build also compiles native media
dependencies; review their upstream license notices before distributing
artifacts.

Release `3.34.x` references Android API 37-only symbols, while the available
build toolchain currently exposes SDK 36. The Android client therefore pins
the latest tested API-36-compatible upstream release instead of claiming a
build against an unavailable SDK.
