using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Toolbox;

public static class NetworkTools
{
    public static int ParsePort(string value) =>
        int.TryParse(value, System.Globalization.NumberStyles.None, null, out int port) && port is > 0 and <= 65535
        ? port : throw new ArgumentException("Enter one TCP port from 1 to 65535.");

    public static async Task<string> ConnectAsync(string host, string value, CancellationToken token)
    {
        if (!Diagnostics.ValidHost(host)) throw new ArgumentException("Invalid host.");
        int port = ParsePort(value);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(5000);
        using var client = new TcpClient();
        var watch = Stopwatch.StartNew();
        try
        {
            await client.ConnectAsync(host, port, timeout.Token);
            return $"Connected to {host} ({client.Client.RemoteEndPoint}) in {watch.ElapsedMilliseconds} ms.";
        }
        catch (SocketException ex) { return $"Connection to {host} on TCP {port} failed. {ex.Message}"; }
    }

    public static async Task<string> TraceAsync(string host, CancellationToken token, IProgress<string> progress)
    {
        if (!Diagnostics.ValidHost(host)) throw new ArgumentException("Invalid host.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(45000);
        var ct = limit.Token;
        var ip = (await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, ct)).FirstOrDefault()
            ?? throw new ArgumentException("Traceroute requires an IPv4 destination.");
        var result = new StringBuilder($"Route to {host} ({ip})\n");
        using var ping = new Ping();
        for (int hop = 1; hop <= 30; hop++)
        {
            var timer = Stopwatch.StartNew();
            var reply = await ping.SendPingAsync(ip, TimeSpan.FromMilliseconds(1200), new byte[32], new PingOptions(hop,false), ct);
            result.AppendLine($"{hop,2}    {reply.Address?.ToString() ?? "*",-16} {timer.ElapsedMilliseconds,5} ms    {reply.Status}");
            progress.Report(result.ToString());
            if (reply.Status == IPStatus.Success) return result.Append("Destination reached.").ToString();
            if (reply.Status is not (IPStatus.TtlExpired or IPStatus.TimedOut or IPStatus.TimeExceeded)) break;
        }
        return result.Append("Destination not reached. Some routers block ICMP.").ToString();
    }

    static uint Number(IPAddress address) =>
        System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());

    public static IPAddress[] Range(string start, string end, IEnumerable<(IPAddress Address,int Prefix)> links)
    {
        static IPAddress Parse(string s) =>
            IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() == s
            ? ip : throw new ArgumentException("Enter two full IPv4 addresses.");
        var first = Parse(start);
        var last = Parse(end);
        var bytes = first.GetAddressBytes();
        var a = Number(first);
        var b = Number(last);
        if (!(bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >=16 and <=31 || bytes[0] == 192 && bytes[1] == 168)
            || a > b || b-a >= 64 || a/256 != b/256)
            throw new ArgumentException("Choose up to 64 private addresses in ascending order within one /24.");
        foreach (var link in links)
        {
            if (link.Prefix is < 1 or > 30 || link.Address.AddressFamily != AddressFamily.InterNetwork) continue;
            uint mask = uint.MaxValue << (32-link.Prefix);
            uint network = Number(link.Address) & mask;
            if (a <= network || b >= (network | ~mask)) continue;
            return Enumerable.Range(bytes[3], (int)(b-a+1))
                .Select(n => new IPAddress(new byte[]{bytes[0],bytes[1],bytes[2],(byte)n})).ToArray();
        }
        throw new ArgumentException("Select usable addresses on a directly connected local subnet.");
    }

    public static async Task<string> DiscoverAsync(string start, string end, int milliseconds, bool authorized,
        CancellationToken token, IProgress<string> progress)
    {
        if (!authorized) throw new ArgumentException("Confirm authorization for this range first.");
        if (milliseconds is < 200 or > 2000) throw new ArgumentException("Choose a timeout from 200 to 2000 ms.");
        token.ThrowIfCancellationRequested();
        var links = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => (a.Address,a.PrefixLength));
        var addresses = Range(start,end,links);
        var output = new StringBuilder();
        int count = 0, replies = 0;
        using var ping = new Ping();
        foreach (var ip in addresses)
        {
            token.ThrowIfCancellationRequested();
            var reply = await ping.SendPingAsync(ip,TimeSpan.FromMilliseconds(milliseconds),new byte[32],null,token);
            if (reply.Status == IPStatus.Success)
            {
                replies++;
                output.AppendLine($"{ip,-16} {reply.RoundtripTime} ms");
            }
            progress.Report($"Checked {++count} of {addresses.Length}\n{output}");
        }
        return $"{replies} of {count} responded. No reply does not establish that a device is offline.\n{output}";
    }

    public static async Task<string> NeighborsAsync(CancellationToken token)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"arp.exe"))
        {
            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true, ArgumentList={"-a"}
        }) ?? throw new InvalidOperationException("Cannot read local ARP cache.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(5000);
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return "Local IPv4 neighbor cache • entries may be stale or incomplete.\n" + output;
        }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(); throw; }
    }
}
