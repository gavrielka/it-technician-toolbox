using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Toolbox;

public record HistoryItem(long Id, string Label)
{
    public string Captured => Label.Split(" • ", 2)[0];
    public string Scope => Label.Split(" • ", 2).ElementAtOrDefault(1) ?? "Unknown";
    public override string ToString() => Label;
}

public sealed class History(string path)
{
    public static History Local { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IT Technician Toolbox", "toolbox.db"));

    SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Pooling = false, DefaultTimeout = 2
        }.ToString());
        try
        {
            db.Open();
            using var init = db.CreateCommand();
            init.CommandText = """
                PRAGMA secure_delete=ON;
                CREATE TABLE IF NOT EXISTS reports(id INTEGER PRIMARY KEY AUTOINCREMENT, label TEXT NOT NULL, data TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS tickets(id INTEGER PRIMARY KEY AUTOINCREMENT, label TEXT NOT NULL, body TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS settings(name TEXT PRIMARY KEY, value TEXT NOT NULL);
                """;
            init.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    public void SaveTicket(string label, string body) =>
        Execute("INSERT INTO tickets(label,body) VALUES($label,$body)", ("$label",label), ("$body",body));
    public string ReadTicket(long id) => Execute("SELECT body FROM tickets WHERE id=$id", ("$id",id)) as string
        ?? throw new InvalidOperationException("Entry no longer exists.");
    public void DeleteTicket(long id) => Execute("DELETE FROM tickets WHERE id=$id", ("$id",id));
    public void ClearTickets() => Execute("DELETE FROM tickets");
    public List<HistoryItem> Tickets()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id,label FROM tickets ORDER BY id DESC";
        using var rows = cmd.ExecuteReader();
        var list = new List<HistoryItem>();
        while (rows.Read()) list.Add(new(rows.GetInt64(0),rows.GetString(1)));
        return list;
    }

    object? Execute(string sql, params (string Key, object Value)[] args)
    {
        using var db = Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        foreach (var arg in args) command.Parameters.AddWithValue(arg.Key, arg.Value);
        return command.ExecuteScalar();
    }

    public bool Dark
    {
        get => Execute("SELECT value FROM settings WHERE name='dark'") as string == "1";
        set => Execute("INSERT OR REPLACE INTO settings VALUES('dark',$theme)", ("$theme", value ? "1" : "0"));
    }

    public long Save(Report report)
    {
        return (long)Execute("INSERT INTO reports(label,data) VALUES($label,$data) RETURNING id",
            ("$label",report.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") +
                (report.Identified ? " • Full" : " • Private")),
            ("$data",JsonSerializer.Serialize(report)))!;
    }

    public HistoryItem[] List()
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT id,label FROM reports ORDER BY id DESC";
        using var reader = cmd.ExecuteReader();
        var result = new List<HistoryItem>();
        while (reader.Read()) result.Add(new(reader.GetInt64(0), reader.GetString(1)));
        return result.ToArray();
    }

    public Report Read(long id) => JsonSerializer.Deserialize<Report>(
        Execute("SELECT data FROM reports WHERE id=$id", ("$id",id)) as string
            ?? throw new InvalidOperationException("Report no longer exists.")) ?? throw new InvalidDataException();

    public void Delete(long id) => Execute("DELETE FROM reports WHERE id=$id", ("$id",id));
    public void Clear() => Execute("DELETE FROM reports");
}
