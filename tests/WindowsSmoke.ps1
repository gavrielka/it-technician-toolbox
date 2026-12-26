$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    dotnet run --project tests/Checks.csproj
    if ($LASTEXITCODE) { throw 'Diagnostic checks failed. Review the output above.' }
    dotnet publish Toolbox.csproj -c Release -r win-x64 --self-contained true
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    $exe = Resolve-Path 'bin/Release/net10.0-windows/win-x64/publish/Toolbox.exe'
    $app = Start-Process -FilePath $exe.Path -PassThru
    try {
        if (!$app.WaitForInputIdle(15000)) { throw 'Window did not become idle.' }
        Start-Sleep -Seconds 4
        $app.Refresh()
        if ($app.HasExited -or !$app.Responding -or $app.MainWindowTitle -ne 'IT Technician Toolbox') {
            throw 'Expected a responsive Toolbox window.'
        }
        Write-Host 'PASS WPF startup and window responsiveness'
    } finally {
        if (!$app.HasExited) { [void]$app.CloseMainWindow() }
    }
} finally { Pop-Location }
