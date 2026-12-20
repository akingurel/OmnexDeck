# Phone redesign Implementation Plan

> **For agentic workers:** Use superpowers:subagent-driven-development for scoped Android implementation and review. Root owns integration and host changes.

**Goal:** Ship the approved C-layout/A-palette native phone deck with editable shortcuts and working profile selection.
**Architecture:** Android stores presentation profiles locally; each position references an allowlisted action ID returned by Windows. Windows configures four EXE slots locally. Existing pinned TLS/USB protocol stays intact.
**Tech Stack:** Kotlin native Android 24+, C# .NET 10 Windows.
**Spec:** docs/phone-design-proposal.md

## Global Constraints
- Android 7 native, landscape, USB-only 127.0.0.1:47831; TLS pinning unchanged.
- Missing/stale readings display —; disconnected controls cannot execute.
- No arbitrary executable paths from phone. No default Calculator/Notepad assignments in new settings; preserve existing user-configured slots.
- All agent work uses medium effort as requested. Existing checkout is not a Git repository; no Git commits/worktrees.

## Review Focus
- Old host with only app1/app2: other slots disabled, no crash.
- Long labels / small 640x360dp landscape: all primary controls at least 48dp and text bounded.
- Editing during poll / disconnect: no stale enabled command or wrong action mapping.
- Existing apps.json remains readable and user assignments preserved.
- Profile switching/restart retains layout, custom label/icon/color and correct action IDs.

### Task 1: Android screen and local profiles
Files: android/app/src/main/java/tr/omnex/deck/MainActivity.kt plus focused DeckUi/DeckPreferences files and tests if needed.
Interface: GET /v1/actions retains id,label,enabled; additional app3/app4 become available. All action execution uses current command(id) POST. No new remote configuration endpoint.
- [x] Implement top CPU/GPU/RAM/USB rail; navy/blue/coral/mint custom vector-drawn icons and responsive C layout, sensor details dialog, distinct command feedback.
- [x] Add persisted local profiles (create/rename/delete/select) and eight positions; each position can pick any known action, custom short label, icon and palette color. Visible Düzenle opens position editor; no unsupported app promises.
- [x] RAM tap opens live memory details; the top-bar broom invokes the explicitly requested manual cleanup and measured result.
- [x] Verify pure profile persistence/validation behavior where practical; assembleDebug/lintDebug and real/emulator visual acceptance by root.

### Task 2: Four locally configured Windows app slots
Files: src/Omnex.Host/Actions.cs, MainForm.cs; tests/Omnex.Actions.Tests; tests/Omnex.Integration/Program.cs.
Interface: Actions.List returns eight actions; app1..app4 are disabled until valid local EXE configured. Set validates IDs and existing .exe, Clear removes only selected assignment. Existing apps.json schema preserved.
- [x] Write behavior checks for default absence, four slots, persisted reload, invalid IDs/paths and clearing; run red then green. Initial count assertion failed on six; final actions suite 12/12.
- [x] Implement slots and local four-slot dialog with current path/name, select and clear; keep remote command allowlist.
- [x] Update HTTPS integration checks for eight actions and disabled slot rejection; run Core 10/10, Actions 12/12, host build 0 warnings/errors and integration 14/14 (debug and self-contained release).

### Task 3: Integration, review and delivery
- [x] Review Android and host changes independently; resolve important findings.
- [x] Inspect current device list; only use verified Venus E3 if present. Build APK and Windows package; preserve old delivered files as backup.
- [x] If device available install only matching Venus E3, inspect screenshots/layout and safe editor/profile flows. Avoid triggering user apps/media without need.
- [x] Update PROJECT-STATUS.md and docs/validation.md with exact completed checks and limits.

## Decisions / progress
- Final user correction: RAM cleaning must be implemented, with the reference broom in the top bar. Added memoryClean as ninth allowlisted action, same-SID/session EmptyWorkingSet, 8s between-process budget, 30s cooldown, measured result. Actual phone result verified; see PROJECT-STATUS.md.
- All three tasks delivered. Android 3/3, Actions 30/30, Core 10/10, final HTTPS 16/16; Android build/lint 0 errors and 33 warnings. Real profile persistence, long label, stale details and reconnect tested. The notes below record earlier decisions superseded by the explicit RAM correction.
- User's 'yap' authorizes implementation after design approval; continue without another plan approval loop.
- RAM-wide cleanup has no defined approved method. Do not silently kill processes or install drivers; investigate before implementing. A truthful memory details surface is permitted.
- Main agent owns host; Android agent owns android only. Contract is fixed before edits.
- Host static review (host_review / GPT-6.1 sol medium): approved, no actionable regression.
- Actual Venus E3 <telefon-seri-no>: 720x1280, density override 360; landscape about 568x320dp. Android acceptance targets this size.
- RAM investigation: Microsoft EmptyWorkingSet/Working Set documentation describes trimming pageable memory, not freeing allocations, and possible subsequent page faults. No blanket working-set trim shipped. RAM opens current memory information instead; cleanup remains explicitly unimplemented.

