# IT Technician Toolbox

**1.1.0 release candidate · Windows x64 · .NET 10 LTS · WPF**

**Help Desk update** — Preview support tickets, export TXT or PDF, compare a saved ticket with a current summary and review Print Spooler transitions. See [the guide](USER-GUIDE.md).

A local desktop toolkit for IT support. Inspect a workstation, troubleshoot a network or printer, and export a diagnostic report. There is no account, telemetry or backend service. Network diagnostics use the selected targets and local resolver.

## Downloads and verification

Use Toolbox-1.1.0-Setup.exe for a per-user installation or extract Toolbox-1.1.0-win-x64.zip into an empty folder. Both bundle the .NET runtime. This build is unsigned. Check SHA256SUMS.txt against the file you downloaded.

~~~powershell
Get-FileHash .\Toolbox-1.1.0-Setup.exe -Algorithm SHA256
~~~

Read the [user guide](USER-GUIDE.md), [security review](SECURITY.md), [test record](PROGRESS.md) and [third-party notices](THIRD-PARTY.md). Windows installation, UAC and hardware validation are pending for this candidate.

## Development

Open Toolbox.slnx in Visual Studio with the .NET desktop workload and .NET 10 SDK. The first restore requires access to NuGet. From the source root run

~~~powershell
dotnet build Toolbox.slnx -c Release
dotnet run --project tests/Checks.csproj
dotnet publish Toolbox.csproj -c Release -r win-x64 --self-contained true
~~~

On Windows, tests/WindowsSmoke.ps1 runs checks and verifies a responsive main window. It closes the copy it launched. Automated tests decline Windows changes. See [release instructions](RELEASE.md) for installer builds, Authenticode signing and the Windows acceptance checklist.

## Architecture

- MainWindow.xaml, Workspace.cs and Operations.cs implement the WPF views and MVVM state. Navigation cancels outstanding diagnostic requests and ignores stale results.
- Diagnostics.cs, NetworkTools.cs and Printers.cs handle local inventory, bounded network checks and printer operations. Advanced.cs isolates Windows maintenance commands and their live output.
- Cleanup.cs and Maintenance.cs implement preview-based temp removal and local memory and file tools.
- History.cs stores opt-in reports and settings in SQLite. Report.cs renders the chosen privacy scope into PDF, CSV or TXT.
- packaging/release.py generates a matching installer payload and explicit uninstall file list from a clean publish directory.

## Contributing

Include the Windows version, safe reproduction steps and expected result with any issue. Remove serial numbers, internal addresses, queue names and personal paths from screenshots. Include tests for state changes and decline paths. Never include credentials or private certificates.
