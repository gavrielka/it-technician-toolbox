using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Xml;
using System.Xml.Linq;

namespace Toolbox;

public static class Advanced
{
    private static readonly string[] Names =
    [
        "SFC /scannow", "DISM CheckHealth", "DISM ScanHealth", "DISM RestoreHealth",
        "Windows Update diagnostics", "Network diagnostics", "Recent system events", "Pending reboot", "List services", "Start service", "Restart service"
    ];
    private static readonly string[] Allowed = ["Spooler", "WSearch", "AudioSrv"];
    public static string[] Actions => [.. Names];
    public static string[] Services => [.. Allowed];
    public static bool NeedsService(string action) => action is "Start service" or "Restart service";

    private const string Updates = """
        Get-Service -Name wuauserv,BITS,cryptsvc,TrustedInstaller | Format-Table Name,Status,StartType
        Get-HotFix | Sort-Object InstalledOn -Descending | Select-Object -First 10 HotFixID,InstalledOn | Format-Table
        Get-WinEvent -LogName 'Microsoft-Windows-WindowsUpdateClient/Operational' -MaxEvents 12 |
            Format-List TimeCreated,Id,LevelDisplayName,Message
        """;
    private const string Network = """
        Get-NetAdapter | Format-Table Name,Status,LinkSpeed
        Get-NetIPConfiguration | Format-List InterfaceAlias,IPv4Address,IPv6Address,IPv4DefaultGateway,DNSServer
        Get-NetRoute -DestinationPrefix '0.0.0.0/0' | Format-Table ifIndex,NextHop,RouteMetric
        """;
    private const string ListServices = """
        Get-Service | Sort-Object Name | Format-Table Name,Status,StartType,DisplayName -Wrap
        """;

    private const string Hardware = """
        $ErrorActionPreference = 'Stop'
        'LOCAL VOLUMES'
        try {
            $volumes = @(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3')
            if (!$volumes.Count) { 'Unavailable' }
            foreach ($v in $volumes) {
                if (!$v.Size -or $null -eq $v.FreeSpace) { $v.DeviceID + '  Capacity unavailable'; continue }
                '{0}   {1:N1} GiB free of {2:N1} GiB   ({3:P0} used)' -f $v.DeviceID,($v.FreeSpace/1GB),($v.Size/1GB),(1-$v.FreeSpace/$v.Size)
            }
        } catch { 'Unavailable: ' + $_.Exception.Message }
        ''
        'PHYSICAL DISKS'
        try {
            $devices = @(Get-PhysicalDisk)
            if (!$devices.Count) { 'Unavailable' }
            foreach ($disk in $devices) {
                $size = if ($disk.Size) { '{0:N1} GiB' -f ($disk.Size/1GB) } else { 'Capacity unavailable' }
                '{0}   {1}   {2}   {3}   {4}' -f $disk.FriendlyName,$disk.BusType,$disk.MediaType,$size,$disk.HealthStatus
                try {
                    $r = Get-StorageReliabilityCounter -PhysicalDisk $disk -WarningAction SilentlyContinue
                    $metrics = @()
                    if ($r.Temperature -gt 0 -and $r.Temperature -lt 255) { $metrics += ('Temperature {0} C' -f $r.Temperature) }
                    if ($r.Wear -gt 0 -and $r.Wear -le 100) { $metrics += ('Wear {0}%' -f $r.Wear) }
                    if ($r.PowerOnHours -gt 0) { $metrics += ('Power-on hours {0}' -f $r.PowerOnHours) }
                    if ($metrics.Count) { '  Reliability counters    ' + ($metrics -join '    ') }
                    else { '  Reliability counters unavailable or only zero values reported.' }
                } catch { '  Reliability counters unavailable. The driver may not expose them or access may be restricted.' }
            }
        } catch { 'Unavailable: ' + $_.Exception.Message }
        ''
        'SMART FAILURE PREDICTION'
        try {
            $rows = @(Get-CimInstance -Namespace root/wmi -ClassName MSStorageDriver_FailurePredictStatus)
            if (!$rows.Count) { 'SMART prediction unsupported by the current storage driver. See reliability counters above.' }
            foreach ($r in $rows) {
                $state = 'SMART prediction unavailable or inactive.'
                if ($null -ne $r.PredictFailure -and $r.Active) {
                    if ($r.PredictFailure) { $state = 'Failure predicted' } else { $state = 'No failure predicted' }
                }
                $r.InstanceName + '   ' + $state
            }
        } catch { 'SMART prediction unavailable. The driver may not support it or access may be restricted. See reliability counters above.' }
        ''
        'BATTERY HEALTH'
        try {
            $batteries = @(Get-CimInstance -Namespace root/wmi -ClassName BatteryStaticData)
            if (!$batteries.Count) { throw 'No capacity records' }
            $charges = @(Get-CimInstance -Namespace root/wmi -ClassName BatteryFullChargedCapacity)
            $summary = foreach ($b in $batteries) {
                $full = $charges | Where-Object { $_.InstanceName -eq $b.InstanceName } | Select-Object -First 1
                $design = $b.DesignedCapacity
                $capacity = $full.FullChargedCapacity
                if (!$design -or !$capacity -or $design -ge 4294967295 -or $capacity -ge 4294967295) { throw 'Incomplete capacity records' }
                $b.InstanceName
                'Design {0} mWh    Full charge {1} mWh' -f $design,$capacity
                'Retained capacity {0:P1}    Estimated wear {1:P1}' -f ($capacity/$design),[Math]::Max(0.0,(1-$capacity/$design))
            }
            $summary
        } catch {
            try {
                if (@(Get-CimInstance Win32_Battery).Count) { 'POWERCFG_FALLBACK' }
                else { 'No battery detected by Windows.' }
            } catch { 'POWERCFG_FALLBACK' }
        }
        """;

    public static string Preview(string action, string service)
    {
        if (NeedsService(action))
        {
            // Use only canonical constants, even when a caller bypasses the dropdown.
            string name = Allowed.FirstOrDefault(n => n == service)
                ?? throw new ArgumentException("Select a supported service.");
            return (action == "Start service" ? "Start-Service" : "Restart-Service") + " -Name " + name;
        }
        return action switch
        {
            "SFC /scannow" => "sfc.exe /scannow",
            "DISM CheckHealth" => "Dism.exe /Online /Cleanup-Image /CheckHealth",
            "DISM ScanHealth" => "Dism.exe /Online /Cleanup-Image /ScanHealth",
            "DISM RestoreHealth" => "Dism.exe /Online /Cleanup-Image /RestoreHealth /LimitAccess",
            "Windows Update diagnostics" => Updates,
            "Network diagnostics" => Network,
            "Recent system events" => """
                Get-WinEvent -FilterHashtable @{LogName='System';Level=1,2,3;StartTime=(Get-Date).AddDays(-1)} -MaxEvents 30 |
                    Format-List TimeCreated,LevelDisplayName,ProviderName,Id,Message
                """,
            "Pending reboot" => """
                $ErrorActionPreference = 'Stop'
                $base = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion'
                'Component servicing pending: ' + (Test-Path "$base\Component Based Servicing\RebootPending")
                'Windows Update pending: ' + (Test-Path "$base\WindowsUpdate\Auto Update\RebootRequired")
                $session = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager'
                'Pending file operations: ' + [bool]$session.PendingFileRenameOperations
                'Indicators only. Other restart requests may exist.'
                """,
            "List services" => ListServices,
            _ => throw new ArgumentException("Choose a supported Windows action.")
        };
    }

    public static async Task<string> HardwareAsync(CancellationToken token)
    {
        var report = await Execute(Hardware, false, null, token).ConfigureAwait(false);
        if (!report.Contains("POWERCFG_FALLBACK", StringComparison.Ordinal)) return report;
        string summary;
        try { summary = await BatteryFallback(token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or XmlException)
        {
            summary = "Battery capacity unavailable. Could not create or read the powercfg report.";
        }
        return report.Replace("POWERCFG_FALLBACK", summary);
    }

    internal static string ParseBatteryReport(Stream xml)
    {
        using var reader = XmlReader.Create(xml, new XmlReaderSettings
        {
            XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 16_000_000
        });
        var root = XDocument.Load(reader).Root!;
        var batteries = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Batteries");
        if (batteries is null) return "Battery capacity unavailable.";
        var output = new StringBuilder();
        int index = 0;
        foreach (var battery in batteries.Elements().Where(e => e.Name.LocalName == "Battery"))
        {
            uint Read(string field) => uint.TryParse(battery.Elements().FirstOrDefault(
                e => e.Name.LocalName == field)?.Value, out var value) ? value : 0;
            uint design = Read("DesignCapacity"), full = Read("FullChargeCapacity");
            output.AppendLine($"Battery {++index} (powercfg)");
            if (design is 0 or uint.MaxValue || full is 0 or uint.MaxValue)
            {
                output.AppendLine("Capacity and wear unavailable.");
                continue;
            }
            double retained = (double)full / design;
            output.AppendLine($"Design {design} mWh    Full charge {full} mWh");
            output.AppendLine($"Retained capacity {retained:P1}    Estimated wear {Math.Max(0, 1 - retained):P1}");
        }
        return index == 0 ? "No battery detected by powercfg." : output.ToString().TrimEnd();
    }

    private static async Task<string> BatteryFallback(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var identity = WindowsIdentity.GetCurrent();
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var temp = new DirectoryInfo(Path.Combine(LocalFolders.Temp(), "Toolbox-" + Guid.NewGuid().ToString("N")));
        var path = Path.Combine(temp.FullName, "battery.xml");
        temp.Create(acl);
        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "powercfg.exe"),
                WorkingDirectory = Environment.SystemDirectory, UseShellExecute = false, CreateNoWindow = true,
                ArgumentList = { "/batteryreport", "/output", path, "/xml" }
            }) ?? throw new IOException();
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            try { await process.WaitForExitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill();
                await process.WaitForExitAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return "Battery capacity unavailable. Powercfg timed out.";
            }
            if (process.ExitCode != 0) return $"Battery capacity unavailable. Powercfg exit code {process.ExitCode}.";
            using var xml = File.OpenRead(path);
            return ParseBatteryReport(xml);
        }
        finally
        {
            File.Delete(path);
            temp.Delete();
        }
    }

    public static Task<string> RunAsync(string action, string service, IProgress<string> progress, CancellationToken token)
    {
        string command = Preview(action, service);
        bool admin = NeedsService(action) || command.StartsWith("sfc.exe ", StringComparison.Ordinal)
            || command.StartsWith("Dism.exe ", StringComparison.Ordinal);
        return Execute(command, admin, progress, token);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(
        Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint processId);

    // The elevated process can only send text. It never reads requests from the UI
    // and never opens a user-supplied log file. Disable pipe client impersonation.
    private static string ElevatedScript(string command, string channel)
    {
        bool native = command.StartsWith("Dism.exe ", StringComparison.Ordinal) || command == "sfc.exe /scannow";
        string line = native ? @"& ([Environment]::SystemDirectory + '\" + command.Split(' ')[0] + "') " +
            command[(command.IndexOf(' ') + 1)..] : command;
        if (!native)
        {
            // Service names come exclusively from Preview's allowlist.
            string name = command.Split(' ')[^1];
            line = $$"""
                $svc = Get-Service -Name {{name}}
                $writer.WriteLine('Before: ' + $svc.Status)
                try {
                    {{command}}
                    $svc.WaitForStatus('Running',[TimeSpan]::FromSeconds(20))
                } finally {
                    $svc.Refresh()
                    $writer.WriteLine('After: ' + $svc.Status)
                }
                """;
        }
        string encoding = command == "sfc.exe /scannow" ? "[Console]::OutputEncoding = [Text.Encoding]::Unicode" : "";
        return $$"""
            $ErrorActionPreference = 'Stop'
            $env:PSModulePath = [IO.Path]::Combine($PSHOME, 'Modules')
            $pipe = [IO.Pipes.NamedPipeClientStream]::new('.', '{{channel}}', [IO.Pipes.PipeDirection]::Out, [IO.Pipes.PipeOptions]::None, [Security.Principal.TokenImpersonationLevel]::Anonymous)
            $pipe.Connect(10000)
            $writer = [IO.StreamWriter]::new($pipe, [Text.UTF8Encoding]::new($false))
            $writer.AutoFlush = $true
            $code = 0
            try {
                {{encoding}}
                {{(native ? line : "& { " + line + " }")}} 2>&1 | ForEach-Object { $writer.WriteLine([string]$_) }
                {{(native ? "$code = $LASTEXITCODE" : "$writer.WriteLine('Service command completed.')")}}
            } catch {
                $writer.WriteLine($_.Exception.Message)
                $code = 1
            } finally { $writer.Dispose(); $pipe.Dispose() }
            exit $code
            """;
    }

    private static Task<string> Execute(string command, bool admin, IProgress<string>? progress, CancellationToken token)
        => Task.Run(async () =>
    {
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires Windows.");
        var channel = "Toolbox-" + Guid.NewGuid().ToString("N");
        using var pipe = admin ? new NamedPipeServerStream(channel, PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous) : null;
        var script = admin ? ElevatedScript(command, channel) :
            "$env:PSModulePath = [IO.Path]::Combine($PSHOME, 'Modules')\n" +
            "[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)\n" + command;
        var info = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = admin, Verb = admin ? "runas" : "",
            WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = !admin,
            RedirectStandardOutput = !admin, RedirectStandardError = !admin,
            ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script }
        };
        if (!admin) info.StandardOutputEncoding = Encoding.UTF8;
        using var child = new Process { StartInfo = info };
        try
        {
            if (!child.Start()) throw new InvalidOperationException("Could not start Windows PowerShell.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("Administrator approval declined. No action started.", ex);
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(admin ? CancellationToken.None : token);
        if (!admin) timeout.CancelAfter(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        var output = new StringBuilder();
        void Append(string text) { output.AppendLine(text); progress?.Report(text + Environment.NewLine); }
        try
        {
            var done = child.WaitForExitAsync(ct);
            if (pipe != null)
            {
                using var handshake = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var connected = pipe.WaitForConnectionAsync(handshake.Token);
                if (await Task.WhenAny(connected, done) == done && !connected.IsCompletedSuccessfully)
                    throw new InvalidOperationException("Administrator process exited before connecting. Check PowerShell policy.");
                await connected;
                if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid) || pid != child.Id)
                    throw new InvalidOperationException("Could not verify the administrator process.");
            }
            var errors = admin ? Task.FromResult("") : child.StandardError.ReadToEndAsync(ct);
            using var reader = pipe == null ? child.StandardOutput : new StreamReader(pipe, Encoding.UTF8);
            while (await reader.ReadLineAsync(ct) is { } line) Append(line.Replace("\0", ""));
            await done;
            if ((await errors).Trim() is { Length: > 0 } error) Append(error);
            if (command != Hardware || child.ExitCode != 0) Append($"Exit code {child.ExitCode}. Review the output for findings.");
            return output.ToString();
        }
        catch (OperationCanceledException) when (!admin)
        {
            if (!child.HasExited) child.Kill();
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Windows diagnostics exceeded 90 seconds.");
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("Could not connect to the administrator process. Verify its status before retrying.");
        }
    }, token);
}
