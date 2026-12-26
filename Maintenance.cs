using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime;

namespace Toolbox;

public record AppUsage(int Id, long Started, string Name, long Bytes)
{
    public override string ToString() => $"{Bytes / 1048576d:N1} MiB    {Name}    (PID {Id})";
}

internal static class Maintenance
{
    internal static AppUsage[] Apps(CancellationToken token)
    {
        using var self = Process.GetCurrentProcess();
        var list = new List<AppUsage>();
        var processes = Process.GetProcesses();
        try
        {
            foreach (var p in processes)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (p.Id != self.Id && p.SessionId == self.SessionId && p.MainWindowHandle != IntPtr.Zero &&
                        !p.ProcessName.Equals("explorer",StringComparison.OrdinalIgnoreCase))
                        list.Add(new(p.Id,p.StartTime.ToUniversalTime().Ticks,p.ProcessName,p.WorkingSet64));
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        finally { foreach (var p in processes) p.Dispose(); }
        return list.OrderByDescending(p => p.Bytes).ToArray();
    }

    internal static string RequestClose(AppUsage app)
    {
        using var p = Process.GetProcessById(app.Id);
        using var self = Process.GetCurrentProcess();
        if (p.Id == self.Id || p.SessionId != self.SessionId || p.ProcessName != app.Name ||
            p.StartTime.ToUniversalTime().Ticks != app.Started || p.MainWindowHandle == IntPtr.Zero ||
            p.ProcessName.Equals("explorer",StringComparison.OrdinalIgnoreCase))
            return "The app changed. Refresh before trying again.";
        if (!p.CloseMainWindow()) return "Windows could not send the close request. Check for an open dialog.";
        return p.WaitForExit(3000) ? $"{app.Name} exited." :
            "Close requested. The app is still running. Check for a save prompt or a tray icon.";
    }

    internal static string Compact()
    {
        long before = GC.GetTotalMemory(false);
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration,GCCollectionMode.Forced,true,true);
        long after = GC.GetTotalMemory(false);
        return $"Toolbox managed heap\nBefore  {before/1048576d:N2} MiB\nAfter   {after/1048576d:N2} MiB\nWindows controls when physical RAM is released.";
    }

    internal static string Largest(string root, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var folder = new DirectoryInfo(root);
        LocalFolders.Verify(folder);
        const FileAttributes skip = FileAttributes.System | FileAttributes.Offline | FileAttributes.ReparsePoint;
        var options = new EnumerationOptions { AttributesToSkip = skip, IgnoreInaccessible = true,
            RecurseSubdirectories = true, MaxRecursionDepth = 48 };
        var top = new PriorityQueue<string,long>();
        int count = 0;
        foreach (var entry in folder.EnumerateFileSystemInfos("*",options))
        {
            token.ThrowIfCancellationRequested();
            if (entry is not FileInfo file) continue;
            try
            {
                long bytes = file.Length;
                count++;
                if (bytes < 10L*1024*1024) continue;
                top.Enqueue(file.FullName,bytes);
                if (top.Count > 50) top.Dequeue();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        token.ThrowIfCancellationRequested();
        return $"Checked {count:N0} files • {top.Count} shown (10 MiB or larger)\n" +
            "Protected, offline or linked items may be omitted.\n\n" +
            string.Join("\n",top.UnorderedItems.OrderByDescending(x=>x.Priority)
                .Select(x=>$"{x.Priority/1048576d:N1} MiB    {x.Element}"));
    }
}

public sealed partial class Workspace
{
    public bool MemoryPage => Page == "RAM Manager";
    public bool TempPage => Page == "Temp Cleaner";
    public bool FilesPage => Page == "Large Files";
    public string Folder { get; set; } = "";
    public int[] Ages { get; } = [7,14,30,60,90];
    int age = 14;
    public int Age
    {
        get => age;
        set
        {
            if (Busy || age == value || !Ages.Contains(value)) return;
            age = value;
            Candidates = [];
            Output = "";
            Status = "Preview files for the new age limit.";
        }
    }
    public AppUsage[] Applications { get; private set; } = [];
    public AppUsage? SelectedApp { get; set; }
    public TempItem[] Candidates { get; private set; } = [];
    public bool HasFiles => Candidates.Length > 0;
    public string RamDisplay => Live?.Ram is double ram ? $"System RAM in use   {ram:N1}%" : "System RAM unavailable";

    public async Task MaintainAsync(string operation, TempItem[]? selection = null)
    {
        if (Busy) return;
        var app = SelectedApp;
        var chosen = (selection ?? []).Intersect(Candidates).ToArray();
        string prompt;
        Func<Task<string>> work;
        if (TempPage && operation == "Clean")
        {
            if (chosen.Length == 0) { Status = "Select files from the preview first."; return; }
            prompt = $"Permanently delete {chosen.Length} selected .tmp files ({chosen.Sum(f=>f.Bytes)/1048576d:N2} MiB) from your local Temp folder? This bypasses the Recycle Bin.";
            work = () => Cleanup.CleanAsync(chosen,Age);
        }
        else if (MemoryPage && operation == "Close")
        {
            if (app == null || !Applications.Contains(app)) { Status = "Select a windowed app first."; return; }
            prompt = $"Ask {app.Name} (PID {app.Id}) to close? Save your work first. The app may close without prompting.";
            work = () => Task.Run(() => Maintenance.RequestClose(app));
        }
        else if (MemoryPage && operation == "Compact")
        {
            prompt = "Collect unused managed memory in Toolbox? This can briefly pause the interface. Other apps are unaffected.";
            work = () => Task.Run(Maintenance.Compact);
        }
        else return;
        if (!Confirm(prompt)) return;
        using var operationToken = new CancellationTokenSource();
        current = operationToken;
        Changing = true;
        Status = "Working…";
        try { Output = await work(); }
        catch (Exception ex) { Output = "Unable to complete the operation. " + ex.Message; }
        finally
        {
            if (operation == "Close") { SelectedApp = null; Applications = []; }
            Candidates = [];
            current = null;
            Changing = false;
            Status = "Review the result below. Refresh for a new reading.";
        }
    }
}
