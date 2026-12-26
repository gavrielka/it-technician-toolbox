# LinkedIn project draft

I built IT Technician Toolbox to bring routine Windows support tasks into one desktop application. It combines workstation monitoring, network checks, printer diagnostics and private diagnostic reports.

One design decision came from testing the early versions. Exporting a file and keeping a local history entry are different actions, but the original empty dropdown made that hard to see. The updated history table shows a count, selects the newly saved entry and explains what happens when you export.

The project uses C#, .NET 10, WPF, MVVM and SQLite. I designed the maintenance tools around previews, confirmation and limited permissions. The 1.0.0 candidate includes a portable build and a per-user installer. Windows release validation is the next milestone.

#ITSupport #Windows #DotNet #WPF
