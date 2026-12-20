# Omnex Deck Studio — approved product direction

12 November 2026. User approved comprehensive design, features and usability scope, Windows primary editor and small phone edits; specifically rejected EXE hunting in favor of real application selection. This approval authorizes implementation and local delivery. No additional design-selection gate is necessary for this chosen approach.

## Product
Windows Studio presents a visual deck canvas, profiles/pages, installed application search with names/icons and a property inspector. Phone executes the same saved deck and edits labels/icons/colors, assignments and profile/page selection. Use a 6-column by 3-row grid with resizable tiles, telemetry rail and compact page/profile footer. Preserve navy/blue/coral/mint brand but improve spacing, typography and actual state feedback. Default template may be revised to fit grid while retaining shortcut/media roles and CPU/GPU/RAM/broom.

## Authoritative data
Host owns versioned Workspace schema2: revision, profiles, pages and tiles. IDs globally unique. Profile max20/name24, pages max12/profile/name24, grid6x3, max18tiles/page, labels max32. Tile rectangle must be in bounds and non-overlapping. Phone draft save uses expectedRevision; conflict409 shows reload/retry, never silent overwrite. Host atomic disk save, backup prior to migration. Existing phone profiles imported once only while host revision0; convert legacy four slots to per-tile launch definitions through host's existing apps.json, retaining old preferences as fallback. Migration never launches anything.

## Actions
Each tile owns a typed action: application(catalog ID), folder, http(s) website, keyboard shortcut, screenshot, media command, memory cleanup, or sequence of up to12 supported non-sequence steps with bounded delay(total<=30s). No arbitrary scripts or shell strings. Catalog combines Windows AppsFolder and Start Menu entries; stable identities, launchability checks, deduplication, async refresh and real icon extraction. Unknown/disappeared apps show unavailable. File selection only an advanced portable-app fallback; primary flow never asks to find EXE. Application selection never launches it. Imported legacy app paths supported.

## System/media
Read real output volume/mute and microphone state via CoreAudio; slider controls and output device selection with honest unsupported/failure states. Read supported media session title/artist/playback via GSMTC, otherwise empty state. Recent telemetry series is bounded and records real samples only. Sensor helper is a separate elevated read-only process; normal host, editor and app launches remain unelevated. Helper never accepts action execution; random current-user pipe, parent lifetime and disconnect cleanup.

## Quality
Native C#/.NET10 Windows, Kotlin Android7 min24, USB-only127.0.0.1:47831, existingTLS/pinning/auth/replay protection. No browser app or cloud. Backup/restore only deck settings/assets, never pairing secrets. Restore validates before replacement. Desktop primary controls, keyboard focus, app-search empty states; Android real568x320dp and keyboard testing. Preserve existing profiles/secrets until verified migration succeeds. Windows and phone version mismatch explicit.

## Acceptance
Behavior tests for validation, revision conflicts, atomic store, migration, action policy, bounded sequence. Real catalog read-only evidence; preview/drag/rename/save/cancel; device sync and reconnect; CPU/GPU/RAM stale clearing; profile backup/restore; normal host token vs elevated helper; app launch only a harmless QA target during acceptance with clear evidence. Actual audio/endpoint test use current state restore. No production publishing, Git commits or vault activation.
