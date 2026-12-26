# Windows backend security review

This source review covers inventory, printer and repair commands, large-file discovery, memory management and temporary-file cleanup. See PROGRESS.md for the separate build and test record. No repair, queue purge or cleanup operation was executed for this review.

## Changes made

- Some PowerShell processes inherited user module search paths. Inventory, printer, hardware and repair scripts now restrict module discovery to Windows PowerShell's own Modules directory. They run without profiles and use absolute executable paths.
- Large-file discovery previously checked folder existence before rejecting network paths. It now checks the drive first and checks ancestors from the root down for links before enumeration.
- The battery fallback previously relied on the process temporary path, which can point to a network share. It now uses verified local AppData Temp, a unique directory restricted to the current account, bounded XML parsing without DTDs and cleanup in a finally block.

## Operating precautions

Run Toolbox as a standard user. Approve elevation only for an intended command. Service actions use a fixed allowlist. DISM restore uses /LimitAccess. The elevated repair process sends output over a local pipe and the reader checks its process ID. A timeout or closed window does not roll back an operation. Check Windows state before retrying.

Queue cancellation uses a literal local queue name and can affect other users' jobs. App closure sends a normal close request after checking process identity. Save work first. Temp cleanup permanently deletes selected old .tmp files. It checks file identity, metadata and final paths, skips linked or busy files, and requests deletion on the same exclusive handle used for verification.

## Limits

Local path checks assume a trusted account and machine. They cannot guarantee directory names stay unchanged during concurrent filesystem activity. A crash can leave a private battery report behind. Logs, reports, clipboard content and exports may contain identifiers. Review them before sharing. Network tests contact selected destinations and may use the configured DNS resolver.

Before distribution, verify Windows ACLs, UAC approval and refusal, PowerShell policy restrictions, redirected directories, locked files and stale selections on an isolated Windows test system. Report security concerns privately to the maintainer with sanitized reproduction steps.
