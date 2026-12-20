# Omnex Deck Implementation Plan

**Goal:** Deliver a usable Windows host and Android 7 client with temperatures and desktop controls.
**Architecture:** Native WinForms host with authenticated pinned HTTPS; native Kotlin Activity with polling.
**Tech Stack:** .NET 10, LibreHardwareMonitorLib 0.9.6, Kotlin 2.2.10, AGP 8.13.0, Android minSdk 24.
**Spec:** design.md

## Global constraints
- No root, browser UI, Docker, automatic OS security changes or arbitrary remote commands.
- Missing and stale values remain unavailable, never zero placeholders.
- Local-only, explicit certificate confirmation, expiring pairing and allowlisted actions.

## Review focus
- Pairing wrong/expired code, token reset and replayed actions must be rejected (Core.Tests).
- Nonfinite/missing sensors and multiple GPUs must retain source identity (Core.Tests / hardware probe).
- Failed network/TLS authentication must clear the client and disable controls (client review/device QA).
- Android 7 compatibility and activity destruction must not leave polling alive (lint/device QA).
- Application slots cannot turn into remotely supplied shell commands (API integration).

## Tasks
- [x] Core: write and run failing behavior tests for PairingGate, SensorValue, LocalNetwork, ReplayGuard; implement and run suite.
- [x] Windows: build sensor collector, persisted identity, host API, allowlisted actions and tray UI. Probe real sensors and test API authorization/TLS/replay.
- [x] Android: implement pairing with explicit fingerprint confirmation, native dashboard, lifecycle-safe polling and commands. Build APK and run lint; test on Venus E3 Android 7.0.
- [x] Verify: review both clients/protocol, repair important findings, publish self-contained Windows folder and APK; include build instructions and measured limitations in validation.md. CPU temperature/driver and manual shutdown acceptance remain explicitly documented.

## Execution notes
Implementation proceeds in this chat under the user's explicit request to start the already discussed EXE + APK. No further design permission round. Source stays in this workspace; no existing repository or user project is changed.
