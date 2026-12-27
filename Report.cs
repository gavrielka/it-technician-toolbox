using System.IO;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace Toolbox;

public record Report(DateTimeOffset Created, Snapshot Data, string Details, bool Identified)
{
    public Report Private() => this with
    {
        Data = Data with { Computer = "", Ip = "" }, Details = "", Identified = false
    };

    public static async Task<Report> CaptureAsync(CancellationToken ct)
    {
        var snapshot = await Diagnostics.ReadAsync(ct);
        var inventory = await Read(() => Diagnostics.InventoryAsync(ct));
        var hardware = await Read(() => Advanced.HardwareAsync(ct));
        return new(DateTimeOffset.Now, snapshot, inventory + "\n\n" + hardware, true);

        static async Task<string> Read(Func<Task<string>> get)
        {
            try { return await get(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { return "Unavailable • " + ex.Message; }
        }
    }

    IEnumerable<(string,string)> Rows()
    {
        static string Percent(double? x) => x is null ? "Unavailable" : $"{x:0.0}%";
        yield return ("Captured",Created.ToString("yyyy-MM-dd HH:mm:ss zzz"));
        yield return ("Scope", Identified ? "Full inventory" : "Identifiers and raw inventory excluded");
        if (Identified) yield return ("Computer",Data.Computer);
        yield return ("Windows",Data.Windows);
        yield return ("CPU usage",Percent(Data.Cpu));
        yield return ("Memory usage",Percent(Data.Ram));
        yield return ("System disk",Percent(Data.Disk));
        yield return ("Space",Data.Space);
        yield return ("Network link",Data.Network);
        if (Identified) yield return ("Local IP",Data.Ip);
        yield return ("Uptime",Data.Uptime);
        if (Identified)
            foreach (var line in Details.ReplaceLineEndings("\n").Split('\n'))
                yield return ("Inventory",line);
    }

    public string Text() => string.Join(Environment.NewLine,Rows().Select(row =>
        row.Item1 == "Inventory" ? row.Item2 : $"{row.Item1,-16} {row.Item2}"));

    static string Cell(string value)
    {
        if (value.TrimStart() is [ '=' or '+' or '-' or '@', .. ]) value = "'" + value;
        return "\"" + value.Replace("\"","\"\"") + "\"";
    }

    public void Export(string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".txt": File.WriteAllText(path, Text(), Encoding.UTF8); break;
            case ".csv":
                File.WriteAllLines(path, Rows().Select(x => Cell(x.Item1)+","+Cell(x.Item2)).Prepend("Field,Value"),Encoding.UTF8);
                break;
            case ".pdf": WritePdf(path, Text(), Identified); break;
            default: throw new ArgumentException("Choose a PDF, CSV or TXT extension.");
        }
    }

    sealed class ReportFonts : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName,bool bold,bool italic) =>
            new(bold ? "bold" : "regular");
        public byte[] GetFont(string faceName) => File.ReadAllBytes(OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), faceName == "bold" ? "arialbd.ttf" : "arial.ttf")
            : "/usr/share/fonts/truetype/dejavu/DejaVuSans" + (faceName == "bold" ? "-Bold" : "") + ".ttf");
    }

    public static void WritePdf(string path, string text, bool identified, string title = "System diagnostic report")
    {
        GlobalFontSettings.FontResolver ??= new ReportFonts();
        using var doc = new PdfDocument();
        doc.Info.Title = title;
        var font = new XFont("Arial",10);
        var heading = new XFont("Arial",19,XFontStyleEx.Bold);
        var blue = new XSolidBrush(XColor.FromArgb(21,88,199));
        var ink = new XSolidBrush(XColor.FromArgb(16,31,56));
        var lines = new Queue<string>(text.ReplaceLineEndings("\n").Split('\n'));
        string rest = "";
        while (lines.Count > 0 || rest.Length > 0)
        {
            var page = doc.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            using var g = XGraphics.FromPdfPage(page);
            g.DrawRectangle(ink,0,0,596,86);
            g.DrawString("IT TECHNICIAN TOOLBOX",font,XBrushes.Cyan,40,30);
            g.DrawString(title,heading,XBrushes.White,40,62);
            for (int y = 118; y < 785 && (lines.Count > 0 || rest.Length > 0); y += 15)
            {
                var line = rest.Length > 0 ? rest : lines.Dequeue().Replace("\t","    ");
                int n = Math.Min(110,line.Length);
                while (n > 1 && g.MeasureString(line[..n],font).Width > 510) n--;
                if (n > 1 && char.IsHighSurrogate(line[n-1])) n--;
                if (n > 0) g.DrawString(line[..n],font,ink,40,y);
                rest = line[n..];
            }
            g.DrawLine(XPens.LightGray,40,797,555,797);
            g.DrawString(identified ? "May contain identifiers" : "Private summary",font,blue,40,818);
            g.DrawString($"Page {doc.PageCount}",font,ink,500,818);
        }
        doc.Save(path);
    }
}
