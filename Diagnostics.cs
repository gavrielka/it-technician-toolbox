using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace Toolbox;

public record Snapshot(string Computer, string Windows, double? Cpu, double? Ram,
    double? Disk, string Network, string Ip, string Uptime, string Space);

public static class Diagnostics
{
    private const string Missing = "Unavailable";

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong Total, Free, Page, FreePage, Virtual, FreeVirtual, Extended;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    private static string Uptime() =>
        TimeSpan.FromMilliseconds(Environment.TickCount64).ToString(@"d\d\ hh\:mm\:ss");

    private static async Task<double?> SampleCpuAsync(CancellationToken token)
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        await Task.Delay(350, token).ConfigureAwait(false);
        if (!GetSystemTimes(out var i, out var k, out var u)) return null;
        // Windows includes idle time in kernel time.
        long total = (k - kernel) + (u - user);
        return total > 0 ? Math.Clamp(100.0 * (total - (i - idle)) / total, 0, 100) : null;
    }

    private static double? DiskUsage(out string space)
    {
        space = Missing;
        try
        {
            var disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            long total = disk.TotalSize;
            space = $"{disk.TotalFreeSpace / 1073741824d:N1} GiB free of {total / 1073741824d:N1} GiB";
            return total > 0 ? 100.0 * (total - disk.TotalFreeSpace) / total : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static (string State, string Ip) NetworkState()
    {
        try
        {
            var links = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(n => n.GetIPProperties())
                .OrderByDescending(p => p.GatewayAddresses.Count > 0).ToArray();
            if (links.Length == 0) return ("Disconnected", Missing);
            var ip = links.SelectMany(p => p.UnicastAddresses
                .Select(a => a.Address).Where(a => !IPAddress.IsLoopback(a))
                .OrderBy(a => a.AddressFamily != AddressFamily.InterNetwork))
                .FirstOrDefault();
            return ("Connected", ip?.ToString() ?? Missing);
        }
        catch (NetworkInformationException) { return (Missing, Missing); }
    }

    static readonly Lazy<string> WindowsName = new(() =>
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key?.GetValue("ProductName") is string name)
                {
                    int build = Environment.OSVersion.Version.Build;
                    if (build >= 22000) name = name.Replace("Windows 10","Windows 11");
                    return $"{name}  {key.GetValue("DisplayVersion")}  •  Build {build}";
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        }
        return RuntimeInformation.OSDescription;
    });

    public static Task<Snapshot> ReadAsync(CancellationToken token) => Task.Run(async () =>
    {
        var (state, ip) = NetworkState();
        string space = Missing;
        double? ram = null, cpu = null, disk = null;
        if (OperatingSystem.IsWindows())
        {
            var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
            if (GlobalMemoryStatusEx(ref memory) && memory.Total > 0)
                ram = 100.0 * (memory.Total - memory.Free) / memory.Total;
            disk = DiskUsage(out space);
            cpu = await SampleCpuAsync(token);
        }
        return new Snapshot(Environment.MachineName, WindowsName.Value,
            cpu, ram, disk, state, ip, Uptime(), space);
    }, token);

    public static bool ValidHost(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || target.Length > 254) return false;
        if (target.Contains(':'))
            return target.All(c => char.IsAsciiHexDigit(c) || c is ':' or '.')
                && IPAddress.TryParse(target, out var v6) && v6.AddressFamily == AddressFamily.InterNetworkV6;

        if (IPAddress.TryParse(target, out var ip)) return ip.ToString() == target;
        string host = target.EndsWith('.') ? target[..^1] : target;
        return host.Length <= 253 && host.Any(char.IsAsciiLetter) && host.Split('.').All(label =>
            label.Length is > 0 and <= 63 && label[0] != '-' && label[^1] != '-' &&
            label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
    }

    public static async Task<string> RunAsync(string tool, string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (tool == "IP Configuration") return await Task.Run(() => Configuration(token), token);
        if (tool is not ("Ping" or "DNS Lookup")) throw new ArgumentException("Unknown network tool.");
        if (!ValidHost(target))
            throw new ArgumentException("Enter a hostname or IP address without a URL scheme, port or path.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(16));
        var ct = timeout.Token;
        try
        {
            if (tool == "DNS Lookup" && IPAddress.TryParse(target, out _))
            {
                var entry = await Dns.GetHostEntryAsync(target, ct).WaitAsync(ct);
                return $"{target}  →  {entry.HostName}";
            }
            var addresses = await Dns.GetHostAddressesAsync(target, ct).WaitAsync(ct);
            if (addresses.Length == 0) throw new InvalidOperationException("No addresses found.");
            if (tool == "DNS Lookup")
                return target + Environment.NewLine + string.Join(Environment.NewLine,
                    addresses.Select(a => $"{(a.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6")}    {a}"));

            var address = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
                ?? addresses[0];
            var output = new StringBuilder().AppendLine($"Ping {target} ({address})");
            using var ping = new Ping();
            int received = 0;
            for (int n = 1; n <= 4; n++)
            {
                var reply = await ping.SendPingAsync(address, TimeSpan.FromSeconds(2),
                    buffer: new byte[32], options: null, cancellationToken: ct);
                if (reply.Status == IPStatus.Success)
                {
                    received++;
                    output.AppendLine($"{n}    Reply from {reply.Address}    {reply.RoundtripTime} ms");
                }
                else output.AppendLine($"{n}    {reply.Status}");
                if (n < 4) await Task.Delay(300, ct);
            }
            return output.AppendLine().Append($"4 sent, {received} received, {(4 - received) * 25}% loss").ToString();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("The request timed out. Check the target and your network connection.");
        }
        catch (SocketException ex)
        {
            throw new InvalidOperationException($"Could not resolve {target}. {ex.Message}", ex);
        }
        catch (PingException ex)
        {
            throw new InvalidOperationException($"Ping failed. {ex.InnerException?.Message ?? ex.Message}", ex);
        }
    }

    private static string Configuration(CancellationToken token)
    {
        var output = new StringBuilder().AppendLine(Environment.MachineName);
        var adapters = NetworkInterface.GetAllNetworkInterfaces();
        if (adapters.Length == 0) output.AppendLine("No adapters found.");
        foreach (var adapter in adapters)
        {
            token.ThrowIfCancellationRequested();
            output.AppendLine().AppendLine($"{adapter.Name}    {adapter.OperationalStatus}")
                .AppendLine(adapter.Description);
            try
            {
                var p = adapter.GetIPProperties();
                var mac = adapter.GetPhysicalAddress().GetAddressBytes();
                if (mac.Length > 0) output.AppendLine($"MAC        {BitConverter.ToString(mac)}");
                if (adapter.Speed > 0) output.AppendLine($"Link       {adapter.Speed / 1000000d:N1} Mbps");
                foreach (var a in p.UnicastAddresses) output.AppendLine($"Address    {a.Address}/{a.PrefixLength}");
                foreach (var g in p.GatewayAddresses) output.AppendLine($"Gateway    {g.Address}");
                foreach (var d in p.DnsAddresses) output.AppendLine($"DNS        {d}");
            }
            catch (NetworkInformationException e) { output.AppendLine($"{Missing} ({e.Message})"); }
        }
        return output.ToString().TrimEnd();
    }

    // This fixed local inventory has no user-provided arguments or remote CIM sessions.
    private const string InventoryScript = """
        $env:PSModulePath = [IO.Path]::Combine($PSHOME, 'Modules')
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        function Show-Inventory($title, $class, $fields) {
            Write-Output $title
            try {
                $items = @(Get-CimInstance -ClassName $class -ErrorAction Stop)
                if (!$items.Count) { Write-Output '  Unavailable' }
                foreach ($item in $items) {
                    foreach ($key in $fields.Keys) {
                        $value = $item.$key
                        if ([string]::IsNullOrWhiteSpace([string]$value)) { $value = 'Unavailable' }
                        elseif ($key -in 'Capacity','Size','FreeSpace') { $value = '{0:N1} GiB' -f ($value / 1GB) }
                        '  {0,-19} {1}' -f $fields[$key], $value
                    }
                    Write-Output ''
                }
            } catch { Write-Output "  Unavailable ($($_.Exception.Message))" }
        }
        Show-Inventory 'WINDOWS' Win32_OperatingSystem ([ordered]@{Caption='Edition';Version='Version';BuildNumber='Build'})
        Show-Inventory 'CPU' Win32_Processor ([ordered]@{Name='Processor';NumberOfCores='Cores';NumberOfLogicalProcessors='Logical processors'})
        Show-Inventory 'RAM' Win32_PhysicalMemory ([ordered]@{DeviceLocator='Slot';Capacity='Capacity';Speed='Speed (MHz)'})
        Show-Inventory 'GPU' Win32_VideoController ([ordered]@{Name='Graphics adapter';DriverVersion='Driver version'})
        Show-Inventory 'MOTHERBOARD' Win32_BaseBoard ([ordered]@{Manufacturer='Manufacturer';Product='Model'})
        Show-Inventory 'BIOS' Win32_BIOS ([ordered]@{SMBIOSBIOSVersion='Version';SerialNumber='Serial number'})
        Show-Inventory 'STORAGE' Win32_DiskDrive ([ordered]@{Model='Disk';Size='Size'})
        """;

    public static async Task<string> InventoryAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Inventory requires Windows.");
        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", InventoryScript }
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start Windows PowerShell.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            var result = (await stdout).Trim();
            var errors = (await stderr).Trim();
            if (process.ExitCode != 0 || result.Length == 0)
                throw new InvalidOperationException($"Inventory unavailable. {errors}");
            return $"{Environment.MachineName}    Uptime {Uptime()}\n\n{result}" +
                (errors.Length > 0 ? $"\n\n{errors}" : "");
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill();
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Inventory took longer than 30 seconds. Check the Windows Management Instrumentation service.");
        }
    }
}
