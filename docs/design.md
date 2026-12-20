# Omnex Deck — first working version

User-approved direction: a native Windows EXE plus native Android 7 APK, without root or browser. The latest request includes temperatures in the first version and explicitly asks to start building.

Latest steering: USB only, no Wi-Fi. Bind Windows to 127.0.0.1:47831; use adb reverse for the selected physical device. Android accepts only 127.0.0.1. No LAN listener or firewall exception. Bundle local platform-tools with this personal deliverable. Reconnect button restores tunnel after unplugging. Later references to local network refer to the loopback transport only. Zero CPU temperatures from failed driver reads are unavailable in this ordinary desktop cooling profile; sub-zero cooling is out of scope.

The phone is a landscape control surface for the user's existing Windows computer. The Windows app runs visibly or in the tray. Native Kotlin Views avoid a WebView and heavy UI dependencies. C#/.NET hosts the UI, HTTPS API and LibreHardwareMonitor sensor reader.

Alternatives discussed: browser dashboard (user prefers an app), Docker (poor fit for Windows desktop controls), native EXE + APK (selected). This implementation uses the selected native approach.

First version: CPU/RAM load, CPU/GPU temperatures when available, GPU load, a scrollable list of all available temperatures, four media keys and two locally configured application buttons. Missing or stale readings must never become zero. All sensor labels retain their hardware name. Refresh every two seconds. Temperatures depend on hardware, permissions and supported drivers; do not install a driver or disable OS security automatically.

Pairing: HTTPS with certificate pinning. Phone first fetches only the certificate, user compares its fingerprint with the PC, then submits a six-digit, five-minute pairing code. Five failed attempts close pairing. Token is random, persisted encrypted on Windows and private app storage on Android; resetting pairing revokes it. API accepts private/loopback addresses only. No remote shell, arbitrary paths, startup task or firewall changes automatically. Certificate mismatch requires explicit re-pairing.

UI: dark landscape dashboard with three usage tiles, temperature summary and sensor list; six large control buttons below. Connection errors clear values and disable controls. App backgrounding stops polling. Windows shows IP addresses, fingerprint, pairing controls, sensor status and launch-slot selectors. Closing minimizes to tray; explicit exit shuts down server.

Validation: auth expiration/lockout/revocation, finite/null sensor readings, private address boundaries, command replay protection, actual local TLS API, Windows build/publish, Android assemble/lint, real-device check if connected. Deliver EXE directory (self-contained), APK, source archive and Turkish quick start. No production release/signing claim: APK is a development build.
