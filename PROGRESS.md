# Phase 4 | 1.0.0 release candidate

The Windows x64 installer and self-contained portable ZIP are built. Phase 3.2 remains available. The release includes a custom application icon, version and project metadata, an About dialog, a dashboard shortcut filter, setup and removal scripts, local history preservation, user guide, optional signing workflow and portfolio draft. See SECURITY.md for review findings.

## Test record

- Linux cross-build with .NET SDK 10.0.405. Release build succeeded with zero warnings and errors. NuGet reported no known vulnerable direct or transitive packages in the configured source at review time.
- 56 portable checks passed. Linux ICMP loopback was blocked and excluded from the count. No repair commands, printer changes, real temp file cleanup or application closure were performed.
- NSIS 3.11 compiled a 64-bit installer. All 418 application payload files extracted from setup matched the portable ZIP byte for byte. The removal manifest covers the packaged application files. This does not test Windows installation or uninstall behavior.
- Unsigned. No trusted certificate was available. The optional Windows signing path has not been exercised. Windows SmartScreen can warn about this release.

## Before public release

Run the Windows checklist in RELEASE.md including actual installation, upgrades from a prior portable copy, launch, data retention and removal. Test high DPI and Windows hardware separately. Record results before public distribution. No public release or repository upload has occurred.

## Previous checkpoints

# Phase 3.2 checkpoint

Added RAM Manager, Temp Cleaner and read-only Large Files. Phase 3.1 remains available. Release build succeeded on Linux targeting Windows x64. 53 portable checks passed. New checks cover temporary file eligibility and input restrictions, confirmation refusal, managed collection in the test runner, and file search ordering, size filtering and cancellation in a temporary fixture. ICMP remains blocked here.

Pending on Windows: verify scrolling and selection, inspect RAM readings, try a normal close with a disposable app after saving work, test cleanup preview and cancellation, and verify the large-file search. Windows handle-based deletion and application closing were not executed in automated tests. No repairs ran. Stop before Phase 4.

## Phase 3.1 checkpoint

The user confirmed Phase 3 report exports on Windows. The original packages remain available. This update keeps the same database schema and replaces the history dropdown with a table, count, selection after save, empty-state instructions and error recovery. Storage reliability counters supplement SMART. Battery diagnostics can fall back to local powercfg XML.

Release cross-build succeeded with zero errors and warnings. 44 portable checks passed including same-timestamp report selection, count changes, database error recovery, missing battery records, multiple battery records and XML safety. Battery XML tests used fixtures. ICMP remained blocked on Linux. No repair commands ran.

Pending Windows verification for this version: confirm the table displays saved records after reopening, compare reported hardware metrics against Windows, and verify unsupported devices show useful messages. Phase 4 has not started.

## Prior Phase 3 checkpoint

The user confirmed Phases 1 and 2 on Windows. Their ZIPs remain available. Phase 3 adds Hardware Health, Windows Repair, Reports, local SQLite history and theme persistence. Stop before Phase 4 pending Windows feedback.

## Verification

- .NET SDK 10.0.405 on Linux, Release win-x64 build and self-contained publish. No compilation warnings or errors.
- 35 portable checks passed. Coverage includes SQLite persistence and deletion, full and private report behavior, PDF/CSV/TXT generation, spreadsheet formula handling, all nine declined Windows actions and service name restrictions.
- Extracted text from a private test PDF and a three-page full test PDF. Verified omission of test identifiers and presence of the last full inventory line. Test data is excluded from the release.
- Linux ICMP remained blocked. No Windows repairs, service changes or live Windows hardware tests were run here.

## Windows acceptance checks

1. Extract to a fresh local folder. Launch Toolbox.exe as a standard user. Change the theme, restart and verify persistence.
2. Compare hardware readings with Windows tools. Check that unsupported battery or SMART data is clearly marked.
3. Generate and inspect a private report. Save it, open it after restarting, export all formats and confirm identifiers are absent. Check detailed mode only with appropriate permission. Delete a test entry and verify theme persistence.
4. Review Windows Repair previews and cancel at confirmation. Verify service listing and read-only Windows Update and network diagnostics. Check output, errors and scaling. Any elevated maintenance validation belongs on a backed-up test system under manual supervision only.
5. With a .NET 10 SDK, tests/WindowsSmoke.ps1 runs the console checks, publishes and checks WPF startup. It never approves repairs.
6. Record outcomes before Phase 4 security review, packaging, installer and release documentation.

## 1.1.0 Help Desk release candidate
- Separate help-desk-v1.1 branch. Includes spooler status logging, private ticket summaries, optional output, notes, local history, comparison, TXT/PDF, recent events and pending reboot checks.
- Linux cross-build and 64 console checks passed. NuGet reported no known vulnerable packages. No repair commands were run.
- Windows acceptance pending. Test portable launch, ticket clipboard, exports, persistence, comparison, confirmation cancellation, installer and uninstall. Validate actual service transitions and SFC/DISM output only in an authorized manual test. The unsigned build may trigger SmartScreen.
