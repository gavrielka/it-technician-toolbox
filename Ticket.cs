using System.Text;

namespace Toolbox;

public sealed record Ticket(DateTimeOffset Start, TimeSpan Duration, string Action, string Command,
    string Result, string Output)
{
    public string Label => $"{Start:yyyy-MM-dd HH:mm:ss zzz} • {Action}";

    public static string Outcome(string output)
    {
        var last = output.TrimEnd().Split('\n').Last();
        if (!last.StartsWith("Exit code ") || !int.TryParse(last[10..].Split('.')[0], out int code))
            return "Completed • review output";
        if (code == 0 && output.Contains("Service command completed.")) return "Service command succeeded";
        if (code == 3010) return "Exit code 3010 • restart required";
        if (code != 0) return $"Exit code {code} • check for errors";
        if (output.Contains("unable to fix",StringComparison.OrdinalIgnoreCase) ||
            output.Contains("store is repairable",StringComparison.OrdinalIgnoreCase))
            return "Exit code 0 • possible unresolved corruption";
        if (output.Contains("successfully repaired",StringComparison.OrdinalIgnoreCase))
            return "Exit code 0 • repairs reported";
        return "Exit code 0 • review output";
    }

    public string Summary()
    {
        var text = new StringBuilder("IT Technician Toolbox").AppendLine()
            .AppendLine(Label).AppendLine($"Duration: {Duration.TotalSeconds:F2} s");
        if (Command.Length > 0) text.AppendLine($"Command: {Command}");
        text.AppendLine($"Result: {Result}");
        if (Command.StartsWith("Restart-Service ") || Command.StartsWith("Start-Service "))
        {
            foreach (var line in Output.ReplaceLineEndings("\n").Split('\n'))
            {
                var fields = line.Split(": ");
                if (fields.Length == 2 && fields[0] is "Before" or "After" &&
                    fields[1] is "Running" or "Stopped" or "Paused" or "StartPending" or "StopPending" or "PausePending" or "ContinuePending")
                    text.AppendLine(line);
            }
            if (Command.EndsWith(" Spooler")) text.AppendLine("Queue clearing was not requested.");
        }
        return text.ToString();
    }
}
