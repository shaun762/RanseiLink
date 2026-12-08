using CsvPlugin.Csv;
using RanseiLink.PluginModule.Api;

namespace CsvPlugin;

public static class CsvConst
{
    public const string Export = "Export to CSV";
    public const string Import = "Import from CSV";
    public const string AllCategories = "All categories (one file each, in a folder)";
}

public class CsvOptionForm : IPluginForm
{
    public string Title => "CSV Export / Import";
    public string ProceedButtonText => "Next";
    public string CancelButtonText => "Cancel";

    [Text]
    public string Help => "Export a category to a .csv file, edit it in Excel or Google Sheets, then import it back. "
        + "On import, rows are matched by Id; missing rows/columns and blank cells are left unchanged. "
        + "You'll see a summary of every change before anything is saved.";

    [CollectionOption("Action", new[] { CsvConst.Export, CsvConst.Import })]
    public string Action { get; set; } = CsvConst.Export;

    public List<string> CategoryOptions { get; } = CsvCategories.All.Select(c => c.Name).Append(CsvConst.AllCategories).ToList();

    [CollectionOption("Category", nameof(CategoryOptions))]
    public string Category { get; set; } = CsvCategories.Move.Name;
}
