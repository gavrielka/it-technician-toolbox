# IT Technician Toolbox 1.1.0 | User guide

## Getting started

Use a supported x64 Windows PC. Close older copies. The setup program installs for the current account in %LOCALAPPDATA%\Programs\IT Technician Toolbox. The Start menu shortcut is included. Select Desktop shortcut if desired. For portable use, extract the entire portable ZIP into a new folder, keep its files together and open Toolbox.exe. No separate .NET installation is needed.

This release candidate is unsigned. SmartScreen may warn about an unrecognized app. Keep Windows protections enabled. Check the download against the published SHA-256 checksum and scan with Microsoft Defender. A matching checksum establishes integrity only. Follow your organization's policy if an app is blocked.

Start with Dashboard. Use Find a tool to filter quick access by name, or scroll the sidebar. For a first test, open Reports, generate a private summary and inspect the preview. Use About for the version and data location.

## Removal

Close Toolbox. Use Settings > Apps > Installed apps > IT Technician Toolbox > Uninstall. For portable copies remove the extracted program folder after saving any personal files elsewhere. Settings and reports remain at %LOCALAPPDATA%\IT Technician Toolbox. To erase saved reports, use Reports > Clear all before uninstalling. Exported files remain wherever you saved them.

## Maintenance

Extract into a new folder. The sidebar scrolls to show RAM Manager, Temp Cleaner and Large Files. These tools do not require elevation. File paths and process names are excluded from saved reports.

**RAM Manager** shows live system RAM usage and a refreshable snapshot of visible applications in the current session, excluding Toolbox and Explorer. A process working set may include shared pages. Save your work before requesting a normal window close. This can close an app without a save prompt or leave it in the tray. No process is forcibly terminated. Clean Toolbox RAM triggers garbage collection and compaction only within Toolbox and shows managed heap sizes before and after. It can briefly pause the app. Windows controls physical RAM and caching, so a speed improvement or lower system usage is not guaranteed.

**Temp Cleaner** checks only files ending in .tmp directly under %LOCALAPPDATA%\Temp. Choose 7, 14 (default), 30, 60 or 90 days. Both creation and last modification must predate the cutoff. Choose Preview files, review names and sizes, then select with Ctrl or Shift or use Select all. Delete selected permanently removes eligible files after confirmation, bypassing the Recycle Bin. Keep anything you may need for recovery. Changed, linked, busy and protected files are skipped. The result reports logical file bytes accepted for deletion, which may differ from disk space gained. No browser profile or system directory cleaning.

**Large Files** lists up to 50 files at least 10 MiB in size, largest first. Choose a folder on a local fixed drive and start the search. It reads metadata through 48 levels, skips links and offline or inaccessible entries, and never deletes results. Treat file paths as sensitive when copying.

## Storage and battery readings

Earlier previews and this release share the local history and theme database. Deleting a history entry affects both versions. Previously exported files are separate.

Hardware Health also queries Windows storage reliability counters for temperature, reported wear and power-on hours. It omits zero and unavailable counters because driver support varies. SMART prediction and drive health are separate indicators. If battery capacity records are incomplete and Windows has not ruled out a battery, the app tries a local powercfg XML battery report. It uses a temporary folder restricted to your account and attempts cleanup after reading or cancellation. Windows drivers and permissions may still prevent readings.

## Reports and Windows Repair

**Hardware Health** reads local volumes, physical disk status, SMART failure prediction and battery design and full-charge capacities. Estimated wear uses the difference between design and current maximum capacity as a percentage of design capacity, floored at zero. Battery firmware, USB enclosures, RAID and some NVMe controllers may omit data. An unavailable measurement provides no health assurance. Use System Information for component inventory and Dashboard for live charts.

**Reports** captures the system snapshot, inventory and hardware readings when you choose Generate report. The private summary uses only the timestamp, OS, utilization, capacity, link status and uptime. The checkbox adds raw inventory and sensitive fields, including the machine name, local IP and available serial numbers. Review the preview before saving, copying or exporting. The export dialog offers PDF, CSV and TXT. PDF uses Windows Arial and may lack some non-Latin glyphs. Use UTF-8 TXT for such text.

**Local history** saves only the report scope you choose with Save to history. Select a row in the history table and choose Open. Save to history adds and selects a new row. Export alone leaves the count unchanged. Refresh reloads the list. Full reports reopen in private mode. You can re-enable details for a full report, but private reports never store the omitted fields. Delete removes one entry and Clear all removes all saved reports after confirmation. These actions keep theme settings and separately exported files. The database is unencrypted at `%LOCALAPPDATA%\IT Technician Toolbox\toolbox.db`. Rely on Windows account and disk protection. History deletion cannot remove copies in backups.

**Windows Repair** defaults to listing services. Review the command, select Review and run and read the confirmation. You can decline. Read-only checks run under the current account where possible. Windows Update diagnostics reads local services, recent hotfixes and operational events. Network diagnostics reads adapters, IP configuration and default routes. Only Print Spooler, Windows Search and Windows Audio can be started or restarted in this panel. Restarts may disrupt active work.

SFC /scannow can replace protected files. DISM CheckHealth reads the recorded component-store status. ScanHealth performs a deeper scan. RestoreHealth attempts repairs using local sources with /LimitAccess and may require matching Windows media if files are missing. Service changes, SFC and DISM request elevation. Leave the app open until the command finishes. Windows Repair locks navigation and closing during execution. Output arrives as Windows produces lines and may pause. Review the exit code and messages before taking further action. No automatic reboot, service disabling or repair on launch.

Advanced.cs contains allowlisted Windows actions and hardware queries. Operations.cs manages report and command state. History.cs and Report.cs handle local storage and export. Packages.props pins dependencies shared by the app and test runner.

## Technician guide

- **Dashboard** refreshes roughly every 2–3 seconds. CPU is sampled over 350 ms. Memory shows physical RAM in use. Disk covers the Windows volume. Uptime is days and hours, minutes and seconds. Connected means a non-loopback, non-tunnel interface is up. Virtual adapters may qualify. The chosen IP favors an adapter with a gateway.
- **System Information** reads local Windows, CPU, memory modules, graphics, motherboard, BIOS, serial number and physical storage through Windows PowerShell and CIM. Refresh to repeat. Missing providers or enterprise policies may limit results. Check the WMI service and PowerShell availability if inventory fails. The time limit is 30 seconds.
- **Ping** sends four requests, preferring IPv4. Allow two seconds per reply. A firewall may block ICMP even if a service works.
- **DNS Lookup** uses the Windows resolver for addresses or a reverse lookup. Results can include cached and hosts-file entries. Use plain ASCII names or IPs, without URLs or ports. DNS and Ping each have a 16-second overall limit.
- **IP Configuration** lists adapter state, addresses, prefix lengths, gateways and DNS servers. Selecting another page cancels a diagnostic request. Navigation is locked while applying a system change. Copy results places the entire output on the system clipboard.
- Switch the theme at the bottom of the sidebar. SQLite stores the theme for your Windows account.

Use only authorized targets. The app uses no telemetry, saved credentials or cloud accounts. History is opt-in. User-initiated name resolution and ping can generate network traffic. Output may contain serial numbers and internal addresses. Review before copying, especially if clipboard synchronization is enabled.

## Network and printer tools

- Dashboard charts show up to 30 recent readings on a 0–100% scale, held in memory. Free and total system storage use GiB. Windows edition is read from the registry where available.
- TCP Port Checker opens one connection to one host and port with a five-second timeout. A connection alone cannot verify the application protocol.
- Traceroute uses IPv4 ICMP with a 30-hop maximum and a 45-second deadline. Missing replies are common on filtered networks.
- Local Scanner sends one ICMP request per address, sequentially. Enter both IPv4 endpoints, choose 200–2000 ms per address and confirm authorization before each run. Only RFC 1918 ranges on a directly attached active Ethernet or Wi-Fi subnet qualify, including some virtual adapters. Choose up to 64 usable addresses within the same /24. No automatic scanning. Results list responders only.
- MAC Lookup reads the local Windows ARP cache. Use IP Configuration for adapter addresses, link speeds and DNS cache flushing. Link speed is nominal. Flush DNS changes the local resolver cache and may require additional rights.
- Printer diagnostics displays the spooler, installed printers, driver-reported status, known TCP/IP destinations and visible jobs. WSD, USB and shared printers may lack an IP. Use Printer Ping with a numeric address. A successful reply verifies IP reachability only.
- Start and restart request Windows elevation for the service operation. Restart may interrupt printing. Clear queue requires the exact name of one local, non-network queue and sufficient document permissions. It cancels all pending jobs, potentially including other users' documents. Each modification requires a separate confirmation. Refresh afterward to verify. If a change times out it may still finish. Verify before retrying.

NetworkTools.cs contains network diagnostics and range validation. Printers.cs contains fixed Windows commands for printer diagnostics and maintenance. The app does not save scan results.

## Help Desk update

After a diagnostic, choose **Copy for ticket**. Enter an optional ticket number and notes. Review the preview and copy, export TXT/PDF or save locally. Raw output is excluded by default. Include it only after checking for sensitive information. Notes, ticket numbers and opted-in output are not redacted. Copy results still copies the main output directly.

Ticket history is separate from report history in the same unencrypted database. Select a saved entry to view, delete or compare with the current diagnostic summary. Clear history removes all saved tickets after confirmation. No automatic ticket uploads or background logging occur.

Printer diagnostics → Restart spooler prompts for confirmation and Windows elevation. This can interrupt printing. The operation does not request queue deletion. Review the before and after states. If elevation fails, status may be unavailable.

In Windows Repair, select SFC or DISM for a command preview. Exit codes describe execution. Check full output for findings, especially on non-English Windows. Pending reboot checks common registry indicators. Recent system events lists up to 30 warnings, errors and critical System events from the last day.
