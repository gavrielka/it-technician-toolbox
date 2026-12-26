using Microsoft.Win32.SafeHandles;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using FileTime = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace Toolbox;

public sealed record TempItem(string Name, long Bytes, DateTime LastWriteUtc,
    DateTime CreatedUtc, uint Volume, ulong FileId, FileAttributes Attributes)
{
    internal long ChangeTime { get; init; }
}

// Check the drive before probing the directory, then each parent before its
// descendants. Probing a UNC path or following a junction can contact a server.
internal static class LocalFolders
{
    internal static string Temp()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        if (!Path.IsPathFullyQualified(appData)) throw new IOException("Local AppData is unavailable.");
        var folder = new DirectoryInfo(Path.Combine(appData, "Temp"));
        Verify(folder);
        return folder.FullName;
    }

    internal static void Verify(DirectoryInfo folder)
    {
        if (OperatingSystem.IsWindows() && (folder.FullName.StartsWith('\\') ||
            new DriveInfo(folder.Root.FullName).DriveType != DriveType.Fixed))
            throw new IOException("Choose a folder on a local fixed drive.");
        var parents = new Stack<DirectoryInfo>();
        for (var dir = folder; dir != null; dir = dir.Parent) parents.Push(dir);
        foreach (var dir in parents)
            if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Choose an accessible folder without links or junctions.");
    }
}

internal static class Cleanup
{
    private const uint ReadAttributes = 0x80, DeleteAccess = 0x10000;
    private const uint OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;
    private const uint OpenExisting = 3;
    private const int FileDispositionInfo = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoByHandle
    {
        public FileAttributes Attributes;
        public FileTime Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IdHigh, IdLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileBasicInfo
    {
        public long Created, Accessed, Written, Changed;
        public FileAttributes Attributes;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInfoByHandle info);

    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass,
        out FileBasicInfo info, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint size, uint flags);

    [DllImport("kernel32.dll")]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass,
        ref byte disposition, uint size);

    private static bool SafeName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length is > 4 and <= 255 &&
        name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
        !name.Any(c => char.IsControl(c) || @"\/:*?""<>|".Contains(c));

    internal static bool Eligible(string name, FileAttributes attributes, DateTime lastWriteUtc, DateTime cutoffUtc)
    {
        const FileAttributes excluded = FileAttributes.ReparsePoint | FileAttributes.Directory |
            FileAttributes.System | FileAttributes.ReadOnly | FileAttributes.Hidden |
            FileAttributes.Device | FileAttributes.Offline | FileAttributes.Encrypted;
        return SafeName(name) && (attributes & excluded) == 0 && lastWriteUtc > DateTime.FromFileTimeUtc(0)
            && lastWriteUtc < cutoffUtc;
    }

    private static DateTime Cutoff(int days)
    {
        if (days is < 1 or > 3650) throw new ArgumentOutOfRangeException(nameof(days));
        return DateTime.UtcNow.AddDays(-days);
    }

    // Never use TEMP or a path supplied by the UI. Keep the directory open without
    // delete sharing, and verify the final DOS path of every opened object.
    private static SafeFileHandle OpenFolder(out string folder)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires Windows.");
        folder = @"\\?\" + LocalFolders.Temp();
        var handle = CreateFileW(folder, ReadAttributes, FileShare.ReadWrite, IntPtr.Zero,
            OpenExisting, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        if (!handle.IsInvalid && GetFileInformationByHandle(handle, out var info) &&
            (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory &&
            SamePath(handle, folder)) return handle;

        handle.Dispose();
        throw new IOException("Cannot verify the local Temp folder. Missing, inaccessible or redirected folders are excluded.");
    }

    private static bool SamePath(SafeFileHandle handle, string expected)
    {
        var actual = new StringBuilder(expected.Length + 1);
        uint length = GetFinalPathNameByHandleW(handle, actual, (uint)actual.Capacity, 0);
        return length == expected.Length && actual.ToString().Equals(expected, StringComparison.Ordinal);
    }

    private static DateTime Timestamp(FileTime time) =>
        DateTime.FromFileTimeUtc(((long)(uint)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime);

    // With a snapshot, retain the same exclusive handle from validation through
    // disposition. Never delete by pathname after checking a different handle.
    private static TempItem? Inspect(string folder, string name, DateTime cutoff, TempItem? snapshot = null)
    {
        if (!SafeName(name)) return null;
        string path = Path.Combine(folder, name);
        uint access = ReadAttributes | (snapshot is null ? 0u : DeleteAccess);
        using var handle = CreateFileW(path, access, FileShare.None, IntPtr.Zero,
            OpenExisting, OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info) ||
            info.Links != 1 || !SamePath(handle, path)) return null;

        DateTime written, created;
        try { written = Timestamp(info.Write); created = Timestamp(info.Creation); }
        catch (ArgumentOutOfRangeException) { return null; }
        if (!Eligible(name, info.Attributes, written, cutoff) || created >= cutoff ||
            created <= DateTime.FromFileTimeUtc(0)) return null;
        long size = ((long)info.SizeHigh << 32) | info.SizeLow;
        ulong id = ((ulong)info.IdHigh << 32) | info.IdLow;
        if (id == 0 || size < 0 || !GetFileInformationByHandleEx(handle, 0, out var basic,
            (uint)Marshal.SizeOf<FileBasicInfo>()) || basic.Changed <= 0) return null;
        var item = new TempItem(name, size, written, created, info.Volume, id, info.Attributes)
            { ChangeTime = basic.Changed };
        if (snapshot is null) return item;
        if (snapshot != item) return null;
        byte delete = 1;
        return SetFileInformationByHandle(handle, FileDispositionInfo, ref delete, 1) ? item : null;
    }

    internal static Task<TempItem[]> PreviewAsync(int days, CancellationToken token) => Task.Run(() =>
    {
        DateTime cutoff = Cutoff(days);
        using var guard = OpenFolder(out var folder);
        var items = new List<TempItem>();
        foreach (string path in Directory.EnumerateFiles(folder, "*.tmp", SearchOption.TopDirectoryOnly))
        {
            token.ThrowIfCancellationRequested();
            if (Inspect(folder, Path.GetFileName(path), cutoff) is { } item) items.Add(item);
        }
        return items.OrderBy(item => item.LastWriteUtc).ToArray();
    }, token);

    internal static Task<string> CleanAsync(TempItem[] selected, int days)
    {
        var confirmed = selected.Distinct().ToArray();
        return Task.Run(() =>
        {
            DateTime cutoff = Cutoff(days);
            using var guard = OpenFolder(out var folder);
            int removed = 0;
            decimal bytes = 0;
            foreach (var snapshot in confirmed)
            {
                if (Inspect(folder, snapshot.Name, cutoff, snapshot) is null) continue;
                removed++;
                bytes += snapshot.Bytes;
            }
            return $"Windows accepted deletion of {removed} of {confirmed.Length} selected files ({bytes:N0} bytes). " +
                $"Skipped {confirmed.Length - removed} missing, changed, busy or inaccessible files.";
        });
    }
}
