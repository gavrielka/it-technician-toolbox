# Building and validating 1.1.0

Use Python 3.10+, .NET SDK 10 and NSIS 3.11 with amd64 Unicode stubs and plug-ins. Put makensis on PATH. Use a clean checkout and review the pinned dependencies in Packages.props.

~~~powershell
dotnet run --project tests/Checks.csproj
dotnet list Toolbox.csproj package --vulnerable --include-transitive
python packaging/release.py
~~~

Publish only the three release files and SHA256SUMS.txt from dist. The intermediate .nsh files contain build paths. The installer uses per-user registry entries and installs only application assets. Removal targets named files and empty directories. It deliberately preserves the separate SQLite data folder.

## Optional public signing

On Windows install the Windows SDK and put signtool on PATH. Provide a trusted code-signing identity with a private key in the current user's certificate store. Set TOOLBOX_CERT_SHA1 to the 40-character thumbprint and rerun the packaging script. This identifies the certificate. File signatures and RFC 3161 timestamps use SHA-256. The signing build contacts the configured DigiCert timestamp service. Keep private keys outside the repository. With the variable unset, files remain unsigned. The publisher metadata is a project label, not a verified identity.

Verify the signatures of the installed Toolbox.exe, Uninstall.exe and setup with signtool verify /pa /v. Exercise the signed build independently. A signature cannot guarantee immediate SmartScreen reputation.

## Acceptance checklist before distribution

1. On a clean x64 Windows test account verify the archive checksums. Install without admin rights. Confirm the Start menu entry, optional desktop link, version and icon.
2. Test launch without a separate runtime. Check high DPI, keyboard navigation, dark and light themes, search and resizing. Run the source smoke test on a development PC.
3. Compare readings against Windows. Test authorized loopback diagnostics, printer status, offline handling, cancellation and report privacy. Verify local history across restart.
4. Decline maintenance prompts and verify nothing changed. Reserve actual maintenance tests for a backed-up Windows test machine with explicit authorization. Verify UAC, denied access, busy files and service errors.
5. Close Toolbox and uninstall. Verify shortcuts and registered entry are removed, data is retained and unrelated files are intact. Reinstall, inspect existing reports, then test the portable ZIP separately.
