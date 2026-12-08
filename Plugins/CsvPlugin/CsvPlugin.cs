using CsvPlugin.Csv;
using RanseiLink.Core.Services;
using RanseiLink.GuiCore.Services;
using RanseiLink.PluginModule.Api;
using System.Text;

namespace CsvPlugin;

[Plugin("CSV Export / Import", "shaun762", "1.0")]
public class CsvPlugin : IPlugin
{
    private const int MaxListedLines = 25;

    private IAsyncDialogService _dialog = null!;
    private IServiceGetter _services = null!;

    public async Task Run(IPluginContext context)
    {
        _services = context.Services;
        _dialog = context.Services.Get<IAsyncDialogService>();
        var pluginService = context.Services.Get<IAsyncPluginService>();

        var options = new CsvOptionForm();
        if (!await pluginService.RequestOptions(options))
        {
            return;
        }

        bool all = options.Category == CsvConst.AllCategories;
        var category = all ? null : CsvCategories.Find(options.Category);
        if (!all && category == null)
        {
            return;
        }

        try
        {
            if (options.Action == CsvConst.Export)
            {
                if (all) await ExportAll(); else await ExportOne(category!);
            }
            else
            {
                if (all) await ImportAll(); else await ImportOne(category!);
            }
        }
        catch (IOException ex)
        {
            await _dialog.ShowMessageBox(MessageBoxSettings.Ok("CSV", $"Couldn't read or write the file. If it's open in Excel, close it and try again.\n\n{ex.Message}", MessageBoxType.Error));
        }
    }

    // ---------------- Export ----------------

    private async Task ExportOne(CsvCategory category)
    {
        var file = await _dialog.ShowSaveFileDialog(new SaveFileDialogSettings
        {
            Title = $"Export {category.Name} to CSV",
            DefaultExtension = ".csv",
            SuggestedFileName = category.SuggestedFileName,
            Filters = [new FileDialogFilter("CSV (.csv)", ".csv")]
        });
        if (string.IsNullOrEmpty(file))
        {
            return;
        }
        CsvExporter.Export(category, category.Load(_services), file);
        await _dialog.ShowMessageBox(MessageBoxSettings.Ok("Export complete", $"{category.Name} exported to:\n{file}"));
    }

    private async Task ExportAll()
    {
        var folder = await _dialog.ShowOpenFolderDialog(new OpenFolderDialogSettings("Choose a folder to export the CSV files into"));
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }
        var failed = new List<string>();
        await _dialog.ProgressDialog(progress =>
        {
            int done = 0;
            foreach (var category in CsvCategories.All)
            {
                progress.Report(new ProgressInfo($"Exporting {category.Name}...", done * 100 / CsvCategories.All.Count));
                try
                {
                    CsvExporter.Export(category, category.Load(_services), Path.Combine(folder, category.SuggestedFileName));
                }
                catch (Exception ex)
                {
                    failed.Add($"{category.Name}: {ex.Message}");
                }
                done++;
            }
            progress.Report(new ProgressInfo("Done!", 100));
        });
        var msg = $"Exported {CsvCategories.All.Count - failed.Count} files to:\n{folder}";
        if (failed.Count > 0)
        {
            msg += "\n\nThese failed:\n" + string.Join("\n", failed);
        }
        await _dialog.ShowMessageBox(MessageBoxSettings.Ok("Export complete", msg, failed.Count > 0 ? MessageBoxType.Warning : MessageBoxType.Information));
    }

    // ---------------- Import ----------------

    private async Task ImportOne(CsvCategory category)
    {
        var file = await _dialog.ShowOpenSingleFileDialog(new OpenFileDialogSettings($"Import {category.Name} from CSV", new FileDialogFilter("CSV (.csv)", ".csv")));
        if (string.IsNullOrEmpty(file))
        {
            return;
        }
        var data = category.Load(_services);
        var plan = CsvImporter.Plan(category, data, CsvFile.Read(file));
        await ConfirmAndApply([(category, data, plan, Path.GetFileName(file))]);
    }

    private async Task ImportAll()
    {
        var folder = await _dialog.ShowOpenFolderDialog(new OpenFolderDialogSettings("Choose the folder with the CSV files (named as exported, e.g. Moves.csv)"));
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }
        var work = new List<(CsvCategory, CsvCategoryData, CsvImportPlan, string)>();
        foreach (var category in CsvCategories.All)
        {
            var file = Path.Combine(folder, category.SuggestedFileName);
            if (!File.Exists(file))
            {
                continue;
            }
            var data = category.Load(_services);
            work.Add((category, data, CsvImporter.Plan(category, data, CsvFile.Read(file)), category.SuggestedFileName));
        }
        if (work.Count == 0)
        {
            await _dialog.ShowMessageBox(MessageBoxSettings.Ok("Nothing to import", "No CSV files with the exported names (e.g. Moves.csv, Pokemon.csv) were found in that folder."));
            return;
        }
        await ConfirmAndApply(work);
    }

    private async Task ConfirmAndApply(List<(CsvCategory Category, CsvCategoryData Data, CsvImportPlan Plan, string File)> work)
    {
        // Any error anywhere = change nothing at all.
        var errors = work.SelectMany(w => w.Plan.Errors.Select(e => $"{w.File}: {e}")).ToList();
        var warnings = work.SelectMany(w => w.Plan.Warnings.Select(e => $"{w.File}: {e}")).ToList();
        if (errors.Count > 0)
        {
            await _dialog.ShowMessageBox(MessageBoxSettings.Ok(
                "Import stopped: nothing was changed",
                $"Fix these {errors.Count} problem(s) in the CSV and import again:\n\n" + ListLines(errors),
                MessageBoxType.Error));
            return;
        }

        int changeCount = work.Sum(w => w.Plan.Changes.Count);
        if (changeCount == 0)
        {
            var noChange = "The CSV matches the current data, so there is nothing to change.";
            if (warnings.Count > 0) noChange += "\n\n" + ListLines(warnings);
            await _dialog.ShowMessageBox(MessageBoxSettings.Ok("No changes", noChange));
            return;
        }

        var sb = new StringBuilder();
        foreach (var w in work.Where(w => w.Plan.Changes.Count > 0))
        {
            sb.AppendLine($"{w.Category.Name}: {w.Plan.Changes.Count} change(s) in {w.Plan.ChangedRecordCount} row(s)");
        }
        sb.AppendLine();
        sb.AppendLine(ListLines(work.SelectMany(w => w.Plan.Changes).Select(c => c.ToString()).ToList()));
        if (warnings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Notes:");
            sb.AppendLine(ListLines(warnings));
        }
        sb.AppendLine();
        sb.Append("Apply these changes to the mod?");

        var answer = await _dialog.ShowMessageBox(new MessageBoxSettings(
            "Confirm CSV import",
            sb.ToString(),
            [new("Apply", MessageBoxResult.Yes), new("Cancel", MessageBoxResult.Cancel)],
            MessageBoxType.Information,
            MessageBoxResult.Cancel));
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        foreach (var w in work.Where(w => w.Plan.Changes.Count > 0))
        {
            CsvImporter.Apply(w.Plan);
            w.Data.Save();
        }

        await _dialog.ShowMessageBox(MessageBoxSettings.Ok("Import complete",
            $"Applied {changeCount} change(s) and saved them to the mod."));
    }

    private static string ListLines(List<string> lines)
    {
        var shown = lines.Take(MaxListedLines).ToList();
        var text = string.Join("\n", shown);
        if (lines.Count > shown.Count)
        {
            text += $"\n...and {lines.Count - shown.Count} more";
        }
        return text;
    }
}
