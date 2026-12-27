using System.ComponentModel;
using System.Windows.Input;

namespace Toolbox;

public sealed class ActionCommand(Action execute) : ICommand
{
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute();
    public event EventHandler? CanExecuteChanged { add { } remove { } }
}

public record Meter(string Label, double? Reading, double[] History)
{
    public string Display => Reading is double n ? $"{n:0}%" : "Unavailable";
    public double Value => Reading ?? 0;
}

public sealed partial class Workspace : INotifyPropertyChanged
{
    readonly Func<string, string, CancellationToken, Task<string>> network;
    public Workspace() : this(Diagnostics.RunAsync) { }
    internal Workspace(Func<string, string, CancellationToken, Task<string>> network) => this.network = network;

    public event PropertyChangedEventHandler? PropertyChanged;
    void Refresh() => PropertyChanged?.Invoke(this, new(null));

    public string[] Pages { get; } = ["Dashboard","System Information","Ping","DNS Lookup","IP Configuration",
        "TCP Port Checker","Traceroute","Local Scanner","MAC Lookup","Printer diagnostics","Printer Ping",
        "Hardware Health","Windows Repair","Reports","RAM Manager","Temp Cleaner","Large Files"];
    string search = "";
    public string Search
    {
        get => search;
        set
        {
            if (search == value) return;
            search = value;
            PropertyChanged?.Invoke(this, new(nameof(Shortcuts)));
            PropertyChanged?.Invoke(this, new(nameof(NoMatches)));
        }
    }
    public IEnumerable<string> Shortcuts => Pages.Skip(1)
        .Where(name => name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
    public bool NoMatches => !Shortcuts.Any();
    public Snapshot? Live { get; private set; }
    readonly Queue<Snapshot> samples = new();
    public Meter[] Meters => [
        new("CPU usage", Live?.Cpu, History(s => s.Cpu)),
        new("Memory usage", Live?.Ram, History(s => s.Ram)),
        new("System disk", Live?.Disk, History(s => s.Disk))];
    double[] History(Func<Snapshot,double?> select) =>
        samples.Select(select).Select(n => n is null ? 0 : Math.Max(1,n.Value * .32)).ToArray();
    public string Sample { get; private set; } = "Reading counters…";
    public string Target { get; set; } = "localhost";
    public Ticket? Latest { get; private set; }
    public bool CanTicket => Ready && Latest != null;
    string output = "";
    public string Output
    {
        get => output;
        private set { output = value; Latest = null; }
    }
    string status = "";
    public string Status { get => status; set { status = value; Refresh(); } }
    string page = "Dashboard";
    CancellationTokenSource? current;
    public bool Busy => current != null;
    public bool Ready => !Busy;
    public bool Dashboard => Page == Pages[0];
    public bool Tool => !Dashboard;
    public bool IsTcp => Page == "TCP Port Checker";
    public bool Scanner => Page == "Local Scanner";
    public bool Printing => Page == "Printer diagnostics";
    public bool Configuration => Page == "IP Configuration";
    public bool NeedsTarget => Page is "Ping" or "DNS Lookup" or "Printer Ping" or "Traceroute" || IsTcp || Scanner;
    public string Port { get; set; } = "443";
    public string End { get; set; } = "";
    public string TimeoutMs { get; set; } = "750";
    public string Printer { get; set; } = "";
    public bool Authorized { get; set; }
    public bool Changing { get; private set; }
    public bool CanNavigate => !Changing;
    public bool CanCancel => Busy && !Changing;
    public string InputHint => Scanner ? "First IPv4 address" : Page == "Printer Ping" ? "Printer IP address" : "Hostname or IP address";
    public string Hint => Scanner ? "Up to 64 addresses on your local private network, within one /24."
        : Page == "Printer Ping" ? "Enter the printer IP shown in Printer diagnostics."
        : NeedsTarget ? "Enter a hostname or IP address." : "";
    public Func<string,bool> Confirm { get; set; } = _ => false;
    public async Task ChangeAsync(string action)
    {
        if (Busy || !(Printing && action is ("Clear queue" or "Start spooler" or "Restart spooler")
            || Configuration && action == "Flush DNS")) return;
        string name = Printer.Trim();
        if (action == "Clear queue" && (name.Length == 0 || name.Any(char.IsControl)))
        {
            Status = "Enter the exact local printer name first.";
            return;
        }
        string prompt = action switch
        {
            "Clear queue" => $"Remove all pending jobs on “{name}”, including other users’ jobs? This cannot be undone.",
            "Restart spooler" => "Restart the local Print Spooler? This may interrupt all active printing.",
            "Start spooler" => "Start the local Print Spooler service?",
            _ => "Flush the local Windows DNS resolver cache?"
        };
        if (!Confirm(prompt)) return;
        Changing = true;
        using var operation = new CancellationTokenSource();
        current = operation;
        Status = "Applying change…";
        var start = DateTimeOffset.Now;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string cmd = "", result, outcome;
        try
        {
            if (action is "Restart spooler" or "Start spooler")
            {
                string change = action == "Restart spooler" ? "Restart service" : "Start service";
                cmd = Advanced.Preview(change,"Spooler");
                result = await Advanced.RunAsync(change, "Spooler", new Progress<string>(), operation.Token);
                outcome = Ticket.Outcome(result);
            }
            else
            {
                result = await Printers.RunAsync(action, operation.Token, name);
                outcome = "Command completed • verify result";
            }
        }
        catch (Exception ex) { result = ex.Message; outcome = "Failed or declined • verify status"; }
        current = null;
        Changing = false;
        var entry = new Ticket(start, clock.Elapsed, action, cmd, outcome, result);
        Output = entry.Summary() + Environment.NewLine + result;
        Latest = entry;
        Status = outcome;
    }
    public string ButtonLabel => TempPage ? "Preview files" : FilesPage ? "Find large files" : Repairs ? "Review and run…" : Reports ? "Generate report" : NeedsTarget ? "Run test" : "Refresh";
    public string Page
    {
        get => page;
        set
        {
            if (Changing || page == value || !Pages.Contains(value)) return;
            current?.Cancel();
            current = null;
            if (Scanner || value == "Local Scanner" || value == "Printer Ping") Target = "";
            Authorized = false;
            report = null;
            full = false;
            Applications = [];
            Candidates = [];
            SelectedApp = null;
            page = value;
            Output = "";
            Status = Hint;
            if (Reports) { ShowReport(); Manage("Refresh"); }
            else if (TempPage) Status = "Preview old files, then select what to remove.";
            else if (FilesPage) Status = "Select a local folder to inspect.";
            else if (Repairs) Status = "Choose an action and review its command.";
            else if (Tool && !NeedsTarget) _ = RunAsync();
        }
    }
    public ICommand Run => new ActionCommand(() => _ = RunAsync());
    public ICommand Cancel => new ActionCommand(() => current?.Cancel());

    public async Task RunAsync()
    {
        if (Busy || Dashboard) return;
        if (Repairs)
        {
            if (!Confirm($"{action}\n\n{CommandText}\n\n{Impact} Continue?")) return;
            Changing = true;
        }
        if (Reports) report = null;
        if (FilesPage && Folder.Length == 0) { Status = "Choose a folder first."; return; }
        if (TempPage) Candidates = [];
        if (MemoryPage) { Applications = []; SelectedApp = null; }
        string host = Target.Trim();
        Output = "";
        if (NeedsTarget && !Scanner && !Diagnostics.ValidHost(host))
        {
            Status = "Use a valid hostname or IP address without a URL, port or spaces.";
            return;
        }
        using var request = new CancellationTokenSource();
        current = request;
        var start = DateTimeOffset.Now;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Status = "Running…";
        AppUsage[]? apps = null;
        TempItem[]? files = null;
        Report? captured = null;
        string result, message;
        try
        {
            var progress = new Progress<string>(text =>
            {
                if (current != request) return;
                Output = text;
                PropertyChanged?.Invoke(this, new(nameof(Output)));
            });
            var ct = request.Token;
            var folder = Folder;
            if (MemoryPage)
            {
                apps = await Task.Run(() => Maintenance.Apps(ct),ct);
                result = $"Windowed apps by working set ({apps.Length})\n" + string.Join("\n", apps.Select(a => a.ToString()));
            }
            else if (TempPage)
            {
                files = await Cleanup.PreviewAsync(Age,ct);
                result = files.Length == 0 ? "No eligible files found." :
                    $"{files.Length:N0} eligible files • {files.Sum(f=>f.Bytes)/1048576d:N2} MiB total. Select files above to clean.";
            }
            else result = Page switch
            {
                "Large Files" => await Task.Run(() => Maintenance.Largest(folder,ct),ct),
                "Reports" => (captured = await Report.CaptureAsync(ct)).Private().Text(),
                "Hardware Health" => await Advanced.HardwareAsync(ct),
                "Windows Repair" => await Advanced.RunAsync(action, service, new Progress<string>(line =>
                {
                    if (current != request) return;
                    Output += line;
                    PropertyChanged?.Invoke(this, new(nameof(Output)));
                }), ct),
                "System Information" => await Diagnostics.InventoryAsync(ct),
                "TCP Port Checker" => await NetworkTools.ConnectAsync(host,Port,ct),
                "Traceroute" => await NetworkTools.TraceAsync(host,ct,progress),
                "MAC Lookup" => await NetworkTools.NeighborsAsync(ct),
                "Local Scanner" => await NetworkTools.DiscoverAsync(host,End.Trim(),
                    int.TryParse(TimeoutMs,out var ms) ? ms : 0, Authorized, ct, progress),
                "Printer diagnostics" => await Printers.RunAsync(Page,ct),
                "Printer Ping" => System.Net.IPAddress.TryParse(host, out _)
                    ? await network("Ping",host,ct) : throw new ArgumentException("Enter the printer IP address."),
                _ => await network(Page,host,ct)
            };
            request.Token.ThrowIfCancellationRequested();
            message = $"Finished at {DateTime.Now:T}";
        }
        catch (OperationCanceledException) { result = ""; message = request.IsCancellationRequested ? "Cancelled" : "Timed out"; }
        catch (Exception ex) { result = ex.Message; message = "Unable to complete diagnostic"; }
        if (current != request) return;
        Authorized = false;
        current = null;
        Changing = false;
        Output = result;
        if (!request.IsCancellationRequested)
        {
            if (apps != null) Applications = apps;
            if (files != null) Candidates = files;
        }
        if (captured != null && !request.IsCancellationRequested)
        {
            report = captured;
            ShowReport();
        }
        else
        {
            if (!Reports && result.Length > 0)
            {
                string outcome = message.StartsWith("Finished") ?
                    (Repairs ? Ticket.Outcome(result) : "Completed • review output") : message;
                Latest = new(start,clock.Elapsed,Repairs ? action : Page,
                    Repairs && (ServiceNeeded || action.StartsWith("SFC") || action.StartsWith("DISM")) ? CommandText : "",
                    outcome,result);
                if (Repairs) message = outcome;
            }
            Status = message;
        }
    }

    public async Task MonitorAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                Live = await Diagnostics.ReadAsync(token);
                samples.Enqueue(Live);
                if (samples.Count > 30) samples.Dequeue();
                Sample = $"Updated {DateTime.Now:T}";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex) { Live = null; Sample = "Unavailable • " + ex.Message; }
            PropertyChanged?.Invoke(this, new(nameof(Live)));
            PropertyChanged?.Invoke(this, new(nameof(Meters)));
            PropertyChanged?.Invoke(this, new(nameof(RamDisplay)));
            PropertyChanged?.Invoke(this, new(nameof(Sample)));
            try { await Task.Delay(2000, token); }
            catch (OperationCanceledException) { return; }
        }
    }
}
