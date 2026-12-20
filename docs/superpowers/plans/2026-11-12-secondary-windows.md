# Secondary Windows Implementation Plan

**Goal:** Implement approved tabbed secondary screens while preserving the main CPU/GPU/RAM rail and eight-key layout.
**Architecture:** Native Kotlin full-screen dialog surfaces retain dashboard telemetry lifecycle. WinForms tabbed panel retains the existing server, sensor and USB services.
**Tech Stack:** Kotlin Android 7; C# .NET 10 WinForms.
**Spec:** docs/secondary-windows-design.md, concept-2.png. User approved the recommended direction on 12 November.

## Constraints and review focus
- USB only, TLS pinning, existing API/identity/profile storage unchanged.
- Offline edit vs unavailable action; cancellation must not save.
- IME and navigation bar on a 568×320dp phone; 48dp targets and scroll where needed.
- Stale live telemetry clears while a secondary window is open.
- RAM request lifecycle and cooldown must not be bypassed or given fake progress.
- Existing privileged host behavior unchanged; no EXE auto-launch during QA.

## Work
- [x] Back up Android sources/APK and Windows MainForm.
- [x] Opus medium: Android MainActivity and focused UI helper; full-screen tabbed editor, profiles, connection, setup styling, sensor/bellek surfaces. Root owns integration/build.
- [x] Root: MainForm tabbed connection/sensor/shortcut surfaces, clear state/copy, forget confirmation; no backend change.
- [x] Root: build Android and host, existing behavior tests and HTTPS integration where affected.
- [x] Fable medium: independent review of final code, findings only; root resolves concrete issues.
- [x] Root: verified Venus E3, live CPU/GPU/RAM, editor/cancel/save/reopen, profiles and stale telemetry; temporary profile removed. Windows rendering acceptance remains open after native-control permission timeout.
- [x] Publish local deliverables, update dated evidence and PROJECT-STATUS.

Verification choice: this UI change uses existing behavioral suites plus real-device acceptance; avoid tests mirroring view construction. Any new policy logic requires a focused behavioral check. No Git repository or commit/push.


