namespace CsvPlugin.Csv;

public static class CsvExporter
{
    public static List<IReadOnlyList<string>> BuildRows(CsvCategory category, IEnumerable<CsvRecord> records)
    {
        var rows = new List<IReadOnlyList<string>>();
        var header = new List<string>();
        if (category.IsPerScenario)
        {
            header.Add(CsvCategory.ScenarioHeader);
        }
        header.Add(CsvCategory.IdHeader);
        header.Add(CsvCategory.LabelHeader);
        header.AddRange(category.Columns.Select(c => c.Header));
        rows.Add(header);

        foreach (var record in records)
        {
            var row = new List<string>();
            if (category.IsPerScenario)
            {
                row.Add(record.Scenario?.ToString() ?? string.Empty);
            }
            row.Add(record.Id.ToString());
            row.Add(record.Label);
            foreach (var column in category.Columns)
            {
                row.Add(column.Read(record.Model));
            }
            rows.Add(row);
        }
        return rows;
    }

    public static void Export(CsvCategory category, CsvCategoryData data, string path)
    {
        CsvFile.Write(path, BuildRows(category, data.Records));
    }
}
