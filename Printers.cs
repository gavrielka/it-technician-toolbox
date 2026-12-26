using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Toolbox;

/// <summary>Call modifying actions only after the UI has confirmed the exact action and queue.</summary>
public static class Printers
{
    private const string Inventory = """
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $ErrorActionPreference = 'Stop'
        $service = Get-Service -Name Spooler
        'Print Spooler    ' + $service.Status
        if ($service.Status -ne 'Running') {
            'Printer and job information unavailable until the spooler is running.'
            exit 0
        }
        $printers = @(Get-CimInstance -ClassName Win32_Printer)
        if (!$printers.Count) { 'No printers installed.'; exit 0 }
        $ports = @{}
        try {
            foreach ($port in Get-CimInstance -ClassName Win32_TCPIPPrinterPort) {
                $ports[$port.Name] = $port.HostAddress
            }
        } catch { 'TCP/IP port details unavailable.' }
        try { $allJobs = @(Get-CimInstance -ClassName Win32_PrintJob) }
        catch { $allJobs = $null }
        $status = @{1='Other';2='Unknown';3='Idle';4='Printing';5='Warmup';6='Stopped';7='Offline'}
        foreach ($printer in $printers) {
            ''
            'Printer    ' + $printer.Name
            $state = $status[[int]$printer.PrinterStatus]
            if (!$state) { $state = 'Unavailable' }
            if ($printer.WorkOffline) { $state += ' (work offline)' }
            'Status     ' + $state
            'Port       ' + $printer.PortName
            $address = $ports[[string]$printer.PortName]
            if (!$address) { $address = 'Unavailable' }
            'Host/IP    ' + $address
            try {
                if ($null -eq $allJobs) { throw 'Could not query the print spooler.' }
                # Win32_PrintJob.Name is the printer name followed by a comma and job ID.
                $jobs = @($allJobs | Where-Object {
                    $separator = $_.Name.LastIndexOf(',')
                    $separator -gt 0 -and $_.Name.Substring(0,$separator) -eq $printer.Name
                })
                'Jobs       ' + $jobs.Count
                foreach ($job in $jobs) {
                    $state = $job.JobStatus
                    if (!$state) { $state = $job.Status }
                    '  #{0}    {1}    Pages printed {2}/{3}' -f $job.JobId,$state,$job.PagesPrinted,$job.TotalPages
                }
            } catch { 'Jobs       Unavailable (' + $_.Exception.Message + ')' }
        }
        """;

    // The name travels as data through the child environment. Never use a wildcard,
    // a WQL expression built from the name, or a remote target to clear jobs.
    private const string Clear = """
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $ErrorActionPreference = 'Stop'
        $name = $env:TOOLBOX_QUEUE
        $matchesFound = @(Get-CimInstance -ClassName Win32_Printer | Where-Object {
            $_.Local -and !$_.Network -and [string]::Equals($_.Name,$name,[StringComparison]::OrdinalIgnoreCase)
        })
        if ($matchesFound.Count -ne 1) { throw 'Enter the exact name of one installed local printer.' }
        $result = Invoke-CimMethod -InputObject $matchesFound[0] -MethodName CancelAllJobs
        if ($result.ReturnValue -ne 0) {
            throw ('Queue cancellation failed with code ' + $result.ReturnValue + '. Check Manage Documents permission.')
        }
        'Cancellation requested for all jobs on ' + $name + '. Refresh Printer diagnostics to verify.'
        """;

    private const string Start = """
        $ErrorActionPreference = 'Stop'
        try {
            Start-Service -Name Spooler
            (Get-Service -Name Spooler).WaitForStatus('Running',[TimeSpan]::FromSeconds(20))
        } catch { exit 1 }
        """;

    private const string Restart = """
        $ErrorActionPreference = 'Stop'
        try {
            Restart-Service -Name Spooler
            (Get-Service -Name Spooler).WaitForStatus('Running',[TimeSpan]::FromSeconds(20))
        } catch { exit 1 }
        """;

    public static async Task<string> RunAsync(string action, CancellationToken token, string printer = "")
    {
        token.ThrowIfCancellationRequested();
        string script = action switch
        {
            "Printer diagnostics" => Inventory,
            "Start spooler" => Start,
            "Restart spooler" => Restart,
            "Clear queue" => Clear,
            "Flush DNS" => "",
            _ => throw new ArgumentException("Unknown maintenance action.")
        };
        if (action == "Clear queue" && (string.IsNullOrWhiteSpace(printer) ||
            printer.Length > 256 || printer.Contains('\\') || printer.Any(char.IsControl)))
            throw new ArgumentException("Enter an exact local printer name without a server path.");
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires Windows.");

        var elevated = action is "Start spooler" or "Restart spooler";
        var flush = action == "Flush DNS";
        var info = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory,
                flush ? "ipconfig.exe" : @"WindowsPowerShell\v1.0\powershell.exe"),
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = elevated,
            Verb = elevated ? "runas" : "",
            WindowStyle = ProcessWindowStyle.Hidden,
            CreateNoWindow = !elevated,
            RedirectStandardOutput = !elevated,
            RedirectStandardError = !elevated
        };
        if (flush) info.ArgumentList.Add("/flushdns");
        else
        {
            script = "$env:PSModulePath = [IO.Path]::Combine($PSHOME, 'Modules')\n" + script;
            foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script })
                info.ArgumentList.Add(arg);
            if (!elevated) info.StandardOutputEncoding = Encoding.UTF8;
            if (action == "Clear queue") info.Environment["TOOLBOX_QUEUE"] = printer;
        }
        // ShellExecute can block for a UAC decision, so keep it off the UI thread.
        return await Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            using var process = new Process { StartInfo = info };
            try
            {
                if (!process.Start()) throw new InvalidOperationException("Could not launch Windows utility.");
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                return "Administrator approval declined. The service command was not started.";
            }
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(45));
            try
            {
                var output = elevated ? Task.FromResult("") : process.StandardOutput.ReadToEndAsync(limit.Token);
                var errors = elevated ? Task.FromResult("") : process.StandardError.ReadToEndAsync(limit.Token);
                await process.WaitForExitAsync(limit.Token);
                var result = (await output).Trim();
                var error = (await errors).Trim();
                if (process.ExitCode != 0)
                {
                    var detail = elevated ? "Check service permissions and dependent services."
                        : error.Length > 0 ? error : result;
                    throw new InvalidOperationException($"{action} failed ({process.ExitCode}). {detail}");
                }
                if (elevated) return "Print Spooler reached Running status.";
                if (result.Length == 0) throw new InvalidOperationException("No output from Windows. Refresh to verify.");
                return result;
            }
            catch (OperationCanceledException)
            {
                if (action == "Printer diagnostics" && !process.HasExited) process.Kill();
                token.ThrowIfCancellationRequested();
                throw new TimeoutException(action == "Printer diagnostics"
                    ? "Printer query timed out. Check the spooler and installed printers."
                    : "Stopped waiting for Windows. The action may still complete. Verify before retrying.");
            }
        }, token);
    }
}
