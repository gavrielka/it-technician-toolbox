using System.Windows;
using System.Windows.Media;

namespace Toolbox;

public partial class App : Application { }

public partial class MainWindow : Window
{
    readonly Workspace model = new();
    readonly CancellationTokenSource lifetime = new();
    bool dark;

    public MainWindow()
    {
        InitializeComponent();
        try { dark = model.Store.Dark; }
        catch (Exception ex) { ThemeButton.ToolTip = ex.Message; }
        ApplyPalette();
        model.Confirm = prompt => MessageBox.Show(this, prompt, "Confirm action",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        Closing += (_, e) => e.Cancel = model.Changing;
        DataContext = model;
        Loaded += async (_, _) => await model.MonitorAsync(lifetime.Token);
        Closed += (_, _) => { lifetime.Cancel(); model.Cancel.Execute(null); };
    }

    void ApplyPalette()
    {
        string[] keys = ["Canvas","Panel","Ink","Muted","Line","Hover","Accent"];
        string[] colors = dark
            ? ["101927","192638","F2F6FF","ADBED5","30435C","233955","65DDF5"]
            : ["F3F6FB","FFFFFF","122440","516580","DCE5EF","E6F2FF","075CD0"];
        for (int i = 0; i < keys.Length; i++)
            Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + colors[i]));
        ThemeButton.Content = dark ? "Use light theme" : "Use dark theme";
    }

    async void Change(object sender, RoutedEventArgs e) =>
        await model.ChangeAsync((string)((FrameworkElement)sender).Tag);
    void OpenTool(object sender, RoutedEventArgs e) => model.Page = (string)((FrameworkElement)sender).DataContext;
    void SwitchTheme(object sender, RoutedEventArgs e)
    {
        dark = !dark;
        ApplyPalette();
        try { model.Store.Dark = dark; }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not save theme"); }
    }

    void FollowOutput(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (model.Repairs) ((System.Windows.Controls.TextBox)sender).ScrollToEnd();
    }

    void Manage(object sender, RoutedEventArgs e)
    {
        model.Manage((string)((FrameworkElement)sender).Tag);
        if (model.SelectedReport is { } item) ReportList.ScrollIntoView(item);
    }
    void Export(object sender, RoutedEventArgs e)
    {
        if (model.VisibleReport is not { } report || !model.HasReport) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"Diagnostics-{report.Created:yyyyMMdd-HHmmss}",
            Filter = "PDF document|*.pdf|CSV spreadsheet|*.csv|Text file|*.txt",
            AddExtension = true, OverwritePrompt = true
        };
        try
        {
            if (dialog.ShowDialog(this) != true) return;
            report.Export(dialog.FileName);
            model.Status = "Exported to file. Use Save to history to keep a local entry.";
        }
        catch (Exception ex) { model.Status = "Export failed. " + ex.Message; }
    }
    void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a local folder" };
        if (dialog.ShowDialog(this) == true)
        {
            model.Folder = dialog.FolderName;
            model.Status = "Folder selected. Choose Find large files to update results.";
        }
    }

    void SelectFiles(object sender, RoutedEventArgs e) => TempList.SelectAll();
    async void Maintain(object sender, RoutedEventArgs e) =>
        await model.MaintainAsync((string)((FrameworkElement)sender).Tag, TempList.SelectedItems.Cast<TempItem>().ToArray());

    void About(object sender, RoutedEventArgs e) =>
        MessageBox.Show(this, """
            IT Technician Toolbox   1.1.0
            Windows x64  •  .NET 10
            IT Technician Toolbox Project

            Diagnostics run locally. Reports are saved only on request.
            History and settings are stored in
            %LOCALAPPDATA%\IT Technician Toolbox

            For usage and safety guidance, see USER-GUIDE.md
            in the application folder.
            """, "About IT Technician Toolbox", MessageBoxButton.OK, MessageBoxImage.Information);

    void HistoryClick(object sender, RoutedEventArgs e) => OpenTickets(null);
    void TicketClick(object sender, RoutedEventArgs e) => OpenTickets(model.Latest);
    void OpenTickets(Ticket? entry)
    {
        try { new TicketWindow(this,model.Store,entry,model.Latest) { Owner = this }.ShowDialog(); }
        catch (Exception ex) { model.Status = "Ticket unavailable. " + ex.Message; }
    }

    void Copy(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(model.Output); model.Status = "Copied to clipboard"; }
        catch (Exception ex) { model.Status = "Clipboard unavailable • " + ex.Message; }
    }
}
