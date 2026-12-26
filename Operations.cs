namespace Toolbox;

public sealed partial class Workspace
{
    public bool Repairs => Page == "Windows Repair";
    public bool Reports => Page == "Reports";
    public bool Hardware => Page == "Hardware Health";
    public string[] Actions { get; } = Advanced.Actions;
    public string[] Services { get; } = Advanced.Services;
    string action = "List services", service = "Spooler";
    public string SelectedAction
    {
        get => action;
        set { if (!Busy && action != value && Actions.Contains(value)) { action = value; Output = ""; Status = "Review the command before running."; } }
    }
    public string Service
    {
        get => service;
        set { if (!Busy && service != value && Services.Contains(value)) { service = value; Output = ""; Refresh(); } }
    }
    public bool ServiceNeeded => Advanced.NeedsService(action);
    public string CommandText => Advanced.Preview(action,service);
    public string Impact => action switch
    {
        "SFC /scannow" => "May replace protected Windows files. Allow the scan to finish.",
        "DISM RestoreHealth" => "Repairs the component store using local sources only.",
        "Start service" => "Starts the selected service.",
        "Restart service" => "May interrupt tasks that depend on the selected service.",
        _ => "Runs a diagnostic check."
    };

    Report? report;
    bool full;
    public bool Full
    {
        get => full;
        set
        {
            if (full == value) return;
            full = value;
            if (Reports && !Busy) ShowReport();
        }
    }
    public Report? VisibleReport => full ? report : report?.Private();
    public bool HasReport => Reports && !Busy && report != null;
    public HistoryItem[] Saved { get; private set; } = [];
    HistoryItem? selectedReport;
    public HistoryItem? SelectedReport
    {
        get => selectedReport;
        set
        {
            if (selectedReport == value) return;
            selectedReport = value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedReport)));
            PropertyChanged?.Invoke(this, new(nameof(HasSelection)));
        }
    }
    public bool HasSelection => SelectedReport != null;
    public bool HasHistory => Saved.Length > 0;
    public bool HistoryEmpty => !HasHistory;
    public string HistoryTitle => $"Saved on this computer ({Saved.Length})";
    public string HistoryHint { get; private set; } = "";
    public History Store { get; set; } = Toolbox.History.Local;

    void ShowReport()
    {
        Output = VisibleReport?.Text() ?? "";
        Status = report == null ? "Generate a new report or open a saved report." :
            VisibleReport!.Identified ? "Full report includes device identifiers." :
            full ? "This saved summary has no raw inventory." : "Private summary • raw inventory and identifiers omitted.";
    }

    void ReloadHistory(long? selectId = null)
    {
        SelectedReport = null;
        Saved = Store.List();
        HistoryHint = "No saved reports yet. Generate a report and choose Save to history. Export saves a separate file.";
        Refresh();
        SelectedReport = Saved.FirstOrDefault(row => row.Id == selectId) ?? Saved.FirstOrDefault();
    }

    public void Manage(string operation)
    {
        if (Busy || !Reports) return;
        try
        {
            var selected = SelectedReport;
            switch (operation)
            {
                case "Refresh": ReloadHistory(); break;
                case "Save" when VisibleReport is { } data:
                    if (data.Identified && !Confirm("Save the full inventory and identifiers in local, unencrypted history?")) return;
                    var id = Store.Save(data);
                    ReloadHistory(id);
                    Status = $"Saved report #{id} to local history.";
                    break;
                case "Open" when selected != null:
                    report = Store.Read(selected.Id);
                    full = false;
                    ShowReport();
                    break;
                case "Delete" when selected != null:
                    if (!Confirm($"Delete the saved report from {selected.Label}?")) return;
                    Store.Delete(selected.Id);
                    ResetReports();
                    break;
                case "Clear":
                    if (!Confirm("Permanently delete all local report history? Exported files will remain.")) return;
                    Store.Clear();
                    ResetReports();
                    break;
                default: Status = "Select a saved report first."; break;
            }
        }
        catch (Exception ex)
        {
            SelectedReport = null;
            Saved = [];
            HistoryHint = "Could not load local history. Use Refresh to retry.";
            Status = "Local history unavailable. " + ex.Message;
        }
    }

    void ResetReports()
    {
        report = null;
        full = false;
        ShowReport();
        ReloadHistory();
    }
}
