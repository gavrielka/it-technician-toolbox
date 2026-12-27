using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Toolbox;

public partial class TicketWindow : Window
{
    readonly History store;
    readonly Ticket? entry, latest;
    public TicketWindow(Window parent, History history, Ticket? ticket, Ticket? last)
    {
        InitializeComponent();
        foreach (string key in new[]{"Canvas","Ink","Panel","Accent","Line","Muted"})
            Resources[key] = parent.Resources[key];
        store = history;
        entry = ticket;
        latest = last;
        if (entry == null)
        {
            Heading.Text = "Ticket history";
            Editor.Visibility = Save.Visibility = Visibility.Collapsed;
            Compare.IsEnabled = latest != null;
            Entries.SelectionChanged += (_,_) => Try(() => ShowSaved(false));
            Reload();
        }
        else
        {
            Heading.Text = "Ticket reference (optional)";
            Archive.Visibility = Visibility.Collapsed;
            Reference.TextChanged += (_,_) => Update();
            Notes.TextChanged += (_,_) => Update();
            Raw.Click += (_,_) => Update();
            Update();
        }
    }

    void Update()
    {
        Preview.Text = entry!.Summary()
            + (Reference.Text.Trim() == "" ? "" : $"Ticket: {Reference.Text.Trim()}\n")
            + (Notes.Text.Trim() == "" ? "" : $"Notes: {Notes.Text.Trim()}\n")
            + (Raw.IsChecked == true ? "\nFull output\n" + entry.Output : "");
        Message.Text = "Only the preview text will be copied, saved or exported.";
    }

    void Reload()
    {
        var items = store.Tickets();
        Entries.ItemsSource = items;
        Actions.IsEnabled = Archive.IsEnabled = items.Count > 0;
        Entries.SelectedIndex = items.Count > 0 ? 0 : -1;
        if (items.Count == 0) Preview.Text = "No tickets saved. Choose Copy for ticket after a diagnostic, then Save locally.";
    }

    bool comparing;
    void ShowSaved(bool compare)
    {
        comparing = compare;
        Compare.Content = compare ? "Show saved ticket" : "Compare with latest run";
        Preview.Text = "";
        if (Entries.SelectedItem is HistoryItem item)
            Preview.Text = store.ReadTicket(item.Id) + (compare ? "\n\nLatest run (summary)\n" + latest!.Summary() : "");
        Message.Text = compare ? "Select a saved entry to exit comparison." : "";
    }

    void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) { Message.Text = ex.Message; }
    }

    void CompareClick(object sender, RoutedEventArgs e) => Try(() => ShowSaved(!comparing));
    void CopyClick(object sender, RoutedEventArgs e) => Try(() =>
    {
        Clipboard.SetText(Preview.Text);
        Message.Text = "Copied to clipboard.";
    });
    void SaveClick(object sender, RoutedEventArgs e) => Try(() =>
    {
        store.SaveTicket(entry!.Label, Preview.Text);
        Message.Text = "Saved in local ticket history.";
    });
    void DeleteClick(object sender, RoutedEventArgs e) => Try(() =>
    {
        if (Entries.SelectedItem is not HistoryItem item) return;
        bool all = ((Button)sender).Tag is "All";
        if (MessageBox.Show(this,all ? "Delete all saved tickets?" : "Delete this saved ticket?",
            "Permanent deletion",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (all) store.ClearTickets(); else store.DeleteTicket(item.Id);
        Reload();
    });
    void ExportClick(object sender, RoutedEventArgs e) => Try(() =>
    {
        var dialog = new SaveFileDialog { Filter="Text (*.txt)|*.txt|PDF (*.pdf)|*.pdf", FileName="Support-ticket" };
        if (dialog.ShowDialog(this) != true) return;
        switch (Path.GetExtension(dialog.FileName).ToLowerInvariant())
        {
            case ".txt": File.WriteAllText(dialog.FileName,Preview.Text); break;
            case ".pdf": Report.WritePdf(dialog.FileName,Preview.Text,true,"Support ticket"); break;
            default: throw new ArgumentException("Choose .txt or .pdf.");
        }
        Message.Text = "Exported to file.";
    });
}
