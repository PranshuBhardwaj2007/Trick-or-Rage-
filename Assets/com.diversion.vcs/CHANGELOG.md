# Changelog

All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.14] - 2026-10-20

### Fixed
- Sync now pauses for PlayMode tests run in batch mode (`-batchmode -runTests -testPlatform PlayMode`). Before, the run could log "Diversion agent is not running" and keep syncing, even with the agent running
## [0.1.13] - 2026-10-14

### Added
- Sync pauses automatically during player builds (including Addressables content built with the player) and Test Runner runs, in the Editor and in batch mode, and resumes when they end. Turn it off under Project Settings > Version Control > "Auto-Pause Sync During Builds and Tests"

### Changed
- Pressing Play now waits until sync is paused before play mode starts. The Console shows when sync is paused and resumed, and a progress bar appears if this takes more than a moment
## [0.1.12] - 2026-09-10

### Fixed
- Selective commit now respects deselection: files you uncheck in the Diversion window stay out of the commit, even when their folder is checked. A checked folder commits only its own entry, not everything inside it
- Committing with every change selected no longer times out on large workspaces: the request asks the backend to commit the whole draft instead of listing every path
- Partial commits of many files are faster: a folder whose changed files are all checked is sent once instead of file by file. Unchecked files still stay out of the commit
## [0.1.10] - 2026-08-27

### Added
- Editable list of file types that merge cleanly, under Project Settings > Version Control > Diversion. The list is saved per project and syncs to your team, so one person can set it for everyone

### Fixed
- Soft lock warning now opens only for files that cannot be merged. Editing a C# script or another text file no longer interrupts you, while Unity scenes, prefabs, materials and binary assets still warn. The "Soft Locked" markers in the Project window keep showing for every file type
- Sync now reliably resumes when exiting Play mode, including after a domain reload or a transient resume failure, and no longer auto-resumes a sync the user paused manually in the Desktop App
- Compiles on Unity 6000.5 and newer: from Unity 6000.3 the asset-open hook uses EntityId instead of the int instance ID API, which stops compiling in 6000.5 (Unity 6000.0-6000.2 keep the int path)
## [0.1.9] - 2026-07-14

### Fixed
- No more dialogs or URL opens when Unity runs in batch mode (CI builds): soft lock warnings are skipped, and the "should not be called in batch mode" log message is gone
- Batch mode no longer auto-reloads scenes on remote changes; the asset reimport still runs, so the project stays consistent with synced files

## [0.1.8] - 2026-06-09

### Fixed
- Adding missing dependencies

## [0.1.7] - 2026-06-09

### Fixed
- Wrapped the test setup fixture in a namespace to satisfy the Asset Store validator's namespace check (all package types are now under a namespace)
## [0.1.6] - 2026-06-08

### Added
- "Diversion not installed" view with a "Connect to Diversion" call-to-action and quickstart link, shown in the Diversion window and Project Settings instead of erroring when Diversion isn't installed locally
- Diversion window auto-recovers from the not-installed view on focus once Diversion is installed, without a manual refresh or Editor restart

## [0.1.5] - 2026-03-02

### Added
- Soft lock indicators in Diversion Window changelist showing files being edited by other users
- Moved file status detection and display in changelist and Project window
- Circular clash icon in Project window to distinguish from other status icons

### Changed
- Renamed "Potential Conflict" terminology to "Soft Locked" throughout the UI
- Manual refresh now always bypasses cache cooldowns for immediate results

### Fixed
- Fixed meta file GUIDs changing between package builds
- Fixed refresh button not loading soft lock data
- Fixed refresh not working reliably after project startup
- Fixed "OAuth request failed: Cannot resolve destination host" error by fetching tokens from the local agent instead of performing direct OAuth refresh
- Fixed infinite error cascade when token acquisition fails
- Fixed Diversion window not refreshing after agent restart
- Fixed "Failed to get access token from agent" error after agent restart by resolving the agent connection per request instead of caching a stale reference

## [0.1.4] - 2026-02-03

### Added
- DiversionColors.cs for centralized color definitions
- Generated CoreApi model for GC delete stale objects endpoint

### Fixed
- Fixed workspace status requests timing out on large repos with many changed files (increased timeout from 2s to 120s)

### Changed

- Standardized file status colors to match desktop app (Added: blue, Modified: orange, Deleted: red, Clash: purple)
- Project window status icons changed from circles to rounded rectangles
- Status icon symbols now use theme-aware colors (white for light theme, black for dark theme)
- Status icons now scale with Project window zoom level
- File status badges in changelist now use solid backgrounds with white text
- Darkened green status text for better contrast in light theme

## [0.1.3] - 2026-01-28

### Fixed

- Fixed Resuming manually paused workspaces after exiting play mode

## [0.1.2] - 2026-01-27

### Fixed

- Fix initialization error after running `dv clean`

## [0.1.1] - 2026-01-26

### Changed

- Improved workspace path handling and change detection

### Fixed

- Fix support for nested Unity projects within a workspace

## [0.1.0] - 2026-01-21

### Added

- Diversion Window for managing version control status and operations
- File status icons overlay in Project window (modified, added, conflicted)
- Sync status display
- Reset functionality to discard local changes
- Potential conflict detection with warning dialogs
- Auto-reconnect after Unity domain reload
- Deep link integration to open Diversion Desktop app
- Auto-refresh of assets and scenes after sync completes

### Fixed

- Fix status display when Diversion workspace is not selected
- Fix OAuth token refresh errors
