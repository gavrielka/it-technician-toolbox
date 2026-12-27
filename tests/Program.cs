using Toolbox;

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception("Failed: " + description);
    Console.WriteLine("PASS " + description);
}

string[] good = ["localhost", "pc-23.office.test.", "127.0.0.1", "::1"];
string[] bad = ["", " ", "https://host", "a..b", "-flag", "host:80", "a;b", "a|b", "a\nb", "a && whoami", "999.0.0.1", new string('a',64)];
Check(good.All(Diagnostics.ValidHost) && !bad.Any(Diagnostics.ValidHost), "host validation");
// Hold the operation open so cancellation is deterministic even without ICMP.
var vm = new Workspace(async (_, _, token) =>
{
    await Task.Delay(Timeout.Infinite, token);
    throw new InvalidOperationException();
});
Check(vm.Dashboard && vm.Meters.All(m => m.Display == "Unavailable"), "initial state");
vm.Page = "Ping";
vm.Target = "bad;target";
await vm.RunAsync();
Check(vm.Ready && vm.Status.StartsWith("Use a valid"), "invalid target rejected");
vm.Target = "127.0.0.1";
var run = vm.RunAsync();
vm.Cancel.Execute(null);
await run;

Check(vm.Ready && vm.Status == "Cancelled", "cancel");
run = vm.RunAsync();
vm.Page = "DNS Lookup";
await run;
Check(vm.Output == "" && vm.Status.StartsWith("Enter"), "discard stale results");
vm = new Workspace { Page = "DNS Lookup", Target = "localhost" };
await vm.RunAsync();
Check(vm.Output.Contains("127.0.0.1") || vm.Output.Contains("::1"), "localhost resolution");
Check((await Diagnostics.RunAsync("IP Configuration","",default)).Contains(Environment.MachineName), "adapter query");
var sample = await Diagnostics.ReadAsync(default);
Check(sample.Computer == Environment.MachineName && sample.Uptime.Length > 0, "dashboard identity and uptime");
if (OperatingSystem.IsWindows())
{
    Check(sample.Cpu is >= 0 and <= 100 && sample.Ram is >= 0 and <= 100 && sample.Disk is >= 0 and <= 100, "Windows metrics");
    var inventory = await Diagnostics.InventoryAsync(default);
    Check(inventory.Contains("Build") && inventory.Contains("Processor") && inventory.Contains("BIOS"), "CIM inventory");
}
else Check(sample.Cpu == null && sample.Ram == null && sample.Disk == null, "unsupported measurements");
vm.Page = "Ping";
vm.Target = "127.0.0.1";
await vm.RunAsync();
Console.WriteLine(vm.Output);
if (!OperatingSystem.IsWindows() && vm.Output.Contains("ping utility could not be found"))
    Console.WriteLine("BLOCKED loopback ping (Linux host lacks ICMP access)");
else Check(vm.Output.Contains("4 sent, 4 received"), "loopback ping");

static bool Rejects(Action action)
{
    try { action(); return false; }
    catch (ArgumentException) { return true; }
}
var links = new[] { (System.Net.IPAddress.Parse("192.168.4.10"), 25) };
Check(NetworkTools.Range("192.168.4.1","192.168.4.64",links).Length == 64, "inclusive local range");
Check(new[] { "192.168.4.0", "192.168.4.127", "192.168.4.130", "192.168.5.1", "8.8.8.8", "localhost" }
    .All(ip => Rejects(() => NetworkTools.Range(ip,ip,links))), "reserved and off-subnet ranges rejected");
Check(Rejects(() => NetworkTools.Range("192.168.4.1","192.168.4.65",links))
    && Rejects(() => NetworkTools.Range("192.168.4.8","192.168.4.2",links)), "size and order validation");
vm.Page = "Local Scanner";
vm.Target = "192.168.4.1";
vm.End = "192.168.4.10";
await vm.RunAsync();
Check(vm.Output.Contains("authorization"),"unauthorized discovery blocked");
Check(NetworkTools.ParsePort("65535") == 65535 && new[]{"0","65536","-1","80;exit","1-10"}.All(p => Rejects(() => NetworkTools.ParsePort(p))), "single TCP port validation");
using (var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0))
{
    listener.Start();
    var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port.ToString();
    vm.Page = "TCP Port Checker";
    vm.Target = "127.0.0.1";
    vm.Port = port;
    await vm.RunAsync();
    Check(vm.Output.StartsWith("Connected to"),"TCP loopback connection");
    listener.Stop();
    await vm.RunAsync();
    Check(vm.Output.Contains("failed"),"TCP refused connection");
}
var prompts = new List<string>();
vm.Confirm = prompt => { prompts.Add(prompt); return false; };
vm.Page = "IP Configuration";
await vm.ChangeAsync("Restart spooler");
Check(prompts.Count == 0,"wrong tool maintenance blocked");
while(vm.Busy) await Task.Delay(10);
await vm.ChangeAsync("Flush DNS");
Check(prompts.Count == 1 && !vm.Changing && vm.Output.Contains(Environment.MachineName), "DNS flush declined");
vm.Page = "Printer diagnostics";
while(vm.Busy) await Task.Delay(10);
var prior = vm.Output;
await vm.ChangeAsync("Clear queue");
Check(prompts.Count == 1,"empty printer rejected");
vm.Printer = "Office A";
foreach (var action in new[]{"Start spooler","Restart spooler","Clear queue"}) await vm.ChangeAsync(action);
Check(prompts.Count == 4 && prompts.Last().Contains(vm.Printer) && vm.Output == prior && !vm.Changing, "printer changes declined");
if (OperatingSystem.IsWindows())
{
    Check(prior.Contains("Print Spooler"),"Windows spooler query");
    Check((await NetworkTools.NeighborsAsync(default)).Contains("neighbor cache"),"Windows ARP command");
    Check((await NetworkTools.TraceAsync("127.0.0.1",default,new Progress<string>())).Contains("Destination reached"),"Windows loopback trace");
}

// Never approve or execute Windows maintenance during automated tests.
var temp = Directory.CreateTempSubdirectory("toolbox-checks-");
var history = new History(Path.Combine(temp.FullName,"checks.db"));
var sampleReport = new Report(DateTimeOffset.UtcNow,
    sample with { Computer = "PRIVATE-TEST-NAME", Ip = "192.0.2.2" },
    "SERIAL-TEST-999\n=1+2\n" + string.Join("\n", Enumerable.Range(1,115).Select(i => $"Test item {i}")), true);
var summary = sampleReport.Private();
bool PrivateText(string text) => !text.Contains("PRIVATE-TEST") && !text.Contains("192.0.2.2") && !text.Contains("SERIAL-TEST");
Check(PrivateText(summary.Text()) && summary.Details.Length == 0 && summary.Data.Computer.Length == 0,"private report strips raw fields");
foreach (var ext in new[]{"pdf","csv","txt"})
{
    string path = Path.Combine(temp.FullName,"private."+ext);
    summary.Export(path);
    sampleReport.Export(Path.Combine(temp.FullName,"full."+ext));
    Check(File.Exists(path) && PrivateText(File.ReadAllText(path)),ext+" export");
}
Check(File.ReadAllText(Path.Combine(temp.FullName,"full.csv")).Contains("'=1+2"),"CSV formula guard");
history.Dark = true;
Check(new History(Path.Combine(temp.FullName,"checks.db")).Dark,"theme persisted");
history.Save(sampleReport);
history.Save(summary);
Check(history.List().Length == 2 && history.Read(history.List()[0].Id) == summary,"SQLite report round trip");
vm.Store = history;
vm.Page = "Reports";
Check(vm.HasSelection && vm.SelectedReport == vm.Saved.First() && vm.HistoryTitle.EndsWith("(2)") &&
    vm.SelectedReport.Scope == "Private" && vm.Saved.Last().Scope == "Full", "existing history count and newest selection");
vm.SelectedReport = vm.Saved.Last();
vm.Manage("Open");
Check(vm.HasReport && PrivateText(vm.Output),"stored full report opens privately");
vm.Full = true;
Check(vm.Output.Contains("SERIAL-TEST"),"explicit full preview");
vm.Manage("Delete");
vm.Manage("Clear");
vm.Manage("Save");
Check(history.List().Length == 2,"declined history changes");
vm.Confirm = _ => true;
vm.Manage("Delete");
Check(vm.Saved.Length == 1 && !vm.HasReport,"delete selected history");
vm.Manage("Clear");
Check(history.List().Length == 0 && history.Dark,"clear history keeps preferences");
Check(vm.HistoryEmpty && !vm.HasSelection && vm.HistoryHint.Contains("Save to history"), "empty history guidance");
history.Save(summary);
vm.Manage("Refresh");
vm.Manage("Open");
var oldId = vm.SelectedReport!.Id;
vm.Manage("Save");
Check(vm.SelectedReport!.Id > oldId && vm.SelectedReport == vm.Saved[0] &&
    vm.Saved[1].Captured == vm.SelectedReport.Captured, "save selects exact new row for identical timestamps");
vm.Manage("Delete");
Check(vm.SelectedReport?.Id == oldId && vm.HistoryTitle.EndsWith("(1)"), "delete updates count and selection");
vm.Store = new History(Path.Combine(temp.FullName,"private.txt","blocked.db"));
vm.Manage("Refresh");
Check(vm.HistoryHint.Contains("retry") && !vm.HasSelection, "history errors distinguished from empty database");
vm.Store = history;
vm.Manage("Refresh");
Check(vm.HasHistory && vm.HasSelection, "history reload after failure");
vm.Confirm = prompt => { prompts.Add(prompt); return false; };
vm.Page = "Windows Repair";
int before = prompts.Count;
foreach (var item in vm.Actions)
{
    vm.SelectedAction = item;
    await vm.RunAsync();
}
Check(vm.Ready && prompts.Count == before + vm.Actions.Length && vm.Output == "", "all Windows actions declined before execution");
Check(Rejects(() => Advanced.Preview("Restart service","Spooler; exit")) &&
    Rejects(() => Advanced.Preview("Stop service","Spooler")) &&
    Rejects(() => Advanced.Preview("Start service","WinDefend")), "service and action allowlists");
Check(Advanced.Preview("DISM RestoreHealth","").Contains("/LimitAccess"),"DISM local source restriction");
if (Environment.GetEnvironmentVariable("TOOLBOX_KEEP_TEST_EXPORTS") == "1") Console.WriteLine(temp.FullName);
else temp.Delete(true);

static string BatteryXml(string text)
{
    using var xml = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
    return Advanced.ParseBatteryReport(xml);
}
var batteries = BatteryXml("""
    <BatteryReport xmlns="urn:test"><Batteries>
      <Battery><DesignCapacity>50000</DesignCapacity><FullChargeCapacity>40000</FullChargeCapacity></Battery>
      <Battery><DesignCapacity>0</DesignCapacity><FullChargeCapacity>4294967295</FullChargeCapacity></Battery>
    </Batteries></BatteryReport>
    """);
Check(batteries.Contains("80") && batteries.Contains("20") && batteries.Contains("Battery 2") &&
    batteries.Contains("wear unavailable"), "battery XML multiple devices and invalid capacity");
Check(BatteryXml("<BatteryReport><Batteries/></BatteryReport>").Contains("No battery") &&
    BatteryXml("<BatteryReport/>").Contains("unavailable"),"absent battery vs unavailable data");
try
{
    BatteryXml("<!DOCTYPE BatteryReport><BatteryReport/>");
    throw new Exception("Unexpected DTD accepted");
}
catch (System.Xml.XmlException) { Check(true,"battery XML rejects DTD"); }

var cutoff = DateTime.UtcNow.AddDays(-14);
var old = cutoff.AddDays(-1);
Check(Cleanup.Eligible("old.TMP",FileAttributes.Normal,old,cutoff) &&
    !Cleanup.Eligible("recent.tmp",FileAttributes.Normal,cutoff,cutoff),"strict temp cutoff");
Check(new[]{"../outside.tmp",@"..\outside.tmp","data.txt","a:stream.tmp","*.tmp",""}.All(n =>
    !Cleanup.Eligible(n,FileAttributes.Normal,old,cutoff)),"reject paths, alternate streams and non-temp files");
Check(new[]{FileAttributes.Hidden,FileAttributes.System,FileAttributes.ReparsePoint,FileAttributes.ReadOnly,
    FileAttributes.Directory,FileAttributes.Encrypted,FileAttributes.Offline}.All(a =>
    !Cleanup.Eligible("test.tmp",a,old,cutoff)), "skip protected and linked files");
var maintenance = new Workspace { Page = "Temp Cleaner" };
maintenance.Age = -1;
Check(maintenance.Age == 14 && !maintenance.HasFiles && maintenance.Ready,"temp preview is opt-in with validated age");
await maintenance.MaintainAsync("Clean",[new TempItem("fake.tmp",1,old,old,1,1,FileAttributes.Normal)]);
Check(maintenance.Status.StartsWith("Select files"),"reject unpreviewed selection");
maintenance.Page = "RAM Manager";
while(maintenance.Busy) await Task.Delay(10);
bool asked = false;
maintenance.Confirm = _ => { asked = true; return false; };
await maintenance.MaintainAsync("Compact");
Check(asked && maintenance.Ready,"declined managed collection");
Check(Maintenance.Compact().Contains("After"), "test runner managed heap collection");
var isolated = Directory.CreateTempSubdirectory("toolbox-files-");
try
{
    var sub = isolated.CreateSubdirectory("nested");
    foreach (var size in new[]{1,10,15})
    {
        using var testFile = File.Create(Path.Combine(sub.FullName,$"size-{size}.bin"));
        testFile.SetLength(size * 1048576);
    }
    var listing = Maintenance.Largest(isolated.FullName,default);
    Check(!listing.Contains("size-1.bin") && listing.Contains("size-15.bin") &&
        listing.IndexOf("size-15.bin",StringComparison.Ordinal) < listing.IndexOf("size-10.bin",StringComparison.Ordinal)
        && sub.GetFiles().Length == 3,"read-only large file filtering and ordering");
    try { Maintenance.Largest(isolated.FullName,new CancellationToken(true)); throw new Exception("Cancellation ignored"); }
    catch (OperationCanceledException) { Check(true,"large file cancellation"); }
}
finally { isolated.Delete(true); }

var searchVm = new Workspace { Search = " pRiNtEr " };
Check(searchVm.Shortcuts.Count() == 2 && searchVm.Dashboard,"dashboard tool filter");
searchVm.Search = "no such tool";
Check(searchVm.NoMatches,"empty search state");
searchVm.Search = "";
Check(searchVm.Shortcuts.Count() == searchVm.Pages.Length - 1,"all shortcuts restored");

var fixture = new Ticket(DateTimeOffset.Now,TimeSpan.FromSeconds(2),"Restart spooler",
    Advanced.Preview("Restart service","Spooler"),"Exit code 0 • review output",
    "Before: Stopped\r\nAfter: Running\r\nAfter: secret\n192.168.1.10");
string ticketText = fixture.Summary();
Check(ticketText.Contains("Before: Stopped") && ticketText.Contains("After: Running") &&
    !ticketText.Contains("secret") && !ticketText.Contains("192.168"),"allowlisted spooler status and private ticket");
Check(Ticket.Outcome("Exit code 3010. Review").Contains("restart required") &&
    Ticket.Outcome("Exit code 5. Review").Contains("errors") &&
    Ticket.Outcome("unable to fix\nExit code 0. Review").Contains("unresolved"),"repair exit and findings");
var ticketDir = Directory.CreateTempSubdirectory();
try
{
    var db = new History(Path.Combine(ticketDir.FullName,"history.db"));
    db.Dark = true;
    db.SaveTicket(fixture.Label,ticketText);
    db.SaveTicket(fixture.Label,"O'Brien");
    var rows = db.Tickets();
    Check(rows.Count == 2 && db.ReadTicket(rows[0].Id) == "O'Brien","ticket storage and order");
    db.DeleteTicket(rows[0].Id);
    Check(db.ReadTicket(db.Tickets().Single().Id) == ticketText,"delete one ticket");
    db.ClearTickets();
    Check(db.Dark && db.Tickets().Count == 0,"clear tickets preserves preferences");
    var pdf = Path.Combine(ticketDir.FullName,"ticket.pdf");
    Report.WritePdf(pdf,ticketText,true,"Support ticket");
    Check(File.ReadAllBytes(pdf).Take(4).SequenceEqual("%PDF"u8.ToArray()),"ticket PDF");
}
finally { ticketDir.Delete(true); }
var probe = new Workspace((_,_,_)=>Task.FromResult("private-device")) { Page = "Ping" };
await probe.RunAsync();
Check(probe.CanTicket && !probe.Latest!.Summary().Contains("private-device"),"private diagnostic summary");
probe.Page = "Dashboard";
Check(!probe.CanTicket,"no stale ticket after navigation");
