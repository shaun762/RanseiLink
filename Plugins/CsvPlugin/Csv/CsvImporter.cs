using RanseiLink.Core.Enums;
using RanseiLink.Core.Models;
using System.Reflection;

namespace CsvPlugin.Csv;

public sealed record CsvChange(CsvRecord Record, CsvColumn Column, string OldValue, string NewValue)
{
    public override string ToString()
    {
        var where = Record.Scenario.HasValue ? $"[scenario {Record.Scenario}] " : string.Empty;
        return $"{where}#{Record.Id} {Record.Label}: {Column.Header} {OldValue} -> {NewValue}";
    }
}

public sealed class CsvImportPlan
{
    public List<CsvChange> Changes { get; } = [];

    /// <summary>Problems that stop the import. Nothing is changed if there are any.</summary>
    public List<string> Errors { get; } = [];

    /// <summary>Things worth knowing that don't stop the import (e.g. an unknown column that was ignored).</summary>
    public List<string> Warnings { get; } = [];

    public int ChangedRecordCount => Changes.Select(c => c.Record).Distinct().Count();

    public bool CanApply => Errors.Count == 0;
}

/// <summary>
/// Imports a CSV in two steps so a bad sheet can never half-apply:
/// <see cref="Plan"/> checks every cell against a scratch copy of each record and lists the changes;
/// <see cref="Apply"/> then writes only those changes to the real records.
///
/// Rules:
///  - Rows are matched by Id (and Scenario for scenario data). Row order doesn't matter.
///  - Rows and columns that are missing from the sheet are left alone, so a trimmed sheet
///    (e.g. just Id, Power and Accuracy for the Electric moves) is fine.
///  - Blank cells mean "leave unchanged".
///  - Label and read-only columns are ignored.
///  - A value that doesn't fit the game's data (e.g. Power 300 when the field holds 0-255) is an error,
///    rather than being silently cut down.
/// </summary>
public static class CsvImporter
{
    public static CsvImportPlan Plan(CsvCategory category, CsvCategoryData data, List<List<string>> rows)
    {
        var plan = new CsvImportPlan();

        // Drop fully blank lines (spreadsheets often leave a trailing one).
        var nonBlank = rows
            .Select((cells, index) => (cells, line: index + 1))
            .Where(r => r.cells.Any(c => !string.IsNullOrWhiteSpace(c)))
            .ToList();

        if (nonBlank.Count == 0)
        {
            plan.Errors.Add("The file is empty.");
            return plan;
        }

        var header = nonBlank[0].cells.Select(h => h.Trim()).ToList();
        int idIndex = header.FindIndex(h => h.Equals(CsvCategory.IdHeader, StringComparison.OrdinalIgnoreCase));
        if (idIndex < 0)
        {
            plan.Errors.Add($"The first row must be the header row and must include an '{CsvCategory.IdHeader}' column.");
            return plan;
        }
        // Only scenario data is keyed by Scenario; elsewhere (e.g. Episodes) "Scenario" is an ordinary field.
        int scenarioIndex = category.IsPerScenario
            ? header.FindIndex(h => h.Equals(CsvCategory.ScenarioHeader, StringComparison.OrdinalIgnoreCase))
            : -1;
        if (category.IsPerScenario && scenarioIndex < 0)
        {
            plan.Errors.Add($"{category.Name} data needs a '{CsvCategory.ScenarioHeader}' column as well as '{CsvCategory.IdHeader}'.");
            return plan;
        }

        // Map header -> column
        var columnsByIndex = new Dictionary<int, CsvColumn>();
        var seenHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Count; i++)
        {
            var h = header[i];
            if (i == idIndex || i == scenarioIndex || h.Equals(CsvCategory.LabelHeader, StringComparison.OrdinalIgnoreCase) || h.Length == 0)
            {
                continue;
            }
            if (!seenHeaders.Add(h))
            {
                plan.Errors.Add($"Column '{h}' appears more than once.");
                continue;
            }
            var column = category.Columns.FirstOrDefault(c => c.Header.Equals(h, StringComparison.OrdinalIgnoreCase));
            if (column == null)
            {
                plan.Warnings.Add($"Column '{h}' isn't a {category.Name} field, so it was ignored.");
                continue;
            }
            if (column.IsReadOnly)
            {
                continue;
            }
            columnsByIndex[i] = column;
        }

        var recordsByKey = data.Records.ToDictionary(r => (r.Scenario ?? -1, r.Id));
        var seenKeys = new HashSet<(int, int)>();

        foreach (var (cells, line) in nonBlank.Skip(1))
        {
            string Cell(int index) => index < cells.Count ? cells[index] : string.Empty;

            if (!int.TryParse(Cell(idIndex).Trim(), out int id))
            {
                plan.Errors.Add($"Line {line}: Id '{Cell(idIndex).Trim()}' is not a whole number.");
                continue;
            }
            int scenario = -1;
            if (category.IsPerScenario && !int.TryParse(Cell(scenarioIndex).Trim(), out scenario))
            {
                plan.Errors.Add($"Line {line}: Scenario '{Cell(scenarioIndex).Trim()}' is not a whole number.");
                continue;
            }
            var key = (scenario, id);
            if (!recordsByKey.TryGetValue(key, out var record))
            {
                plan.Errors.Add(category.IsPerScenario
                    ? $"Line {line}: there is no {category.Name} with Scenario {scenario}, Id {id}."
                    : $"Line {line}: there is no {category.Name} with Id {id}.");
                continue;
            }
            if (!seenKeys.Add(key))
            {
                plan.Errors.Add($"Line {line}: Id {id} appears more than once.");
                continue;
            }

            object? scratch = null;
            foreach (var (index, column) in columnsByIndex)
            {
                var text = Cell(index);
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue; // blank = leave unchanged
                }
                string normalized;
                try
                {
                    normalized = column.Normalize(text);
                }
                catch (CsvValueException ex)
                {
                    plan.Errors.Add($"Line {line} (Id {id}), {column.Header}: {ex.Message}.");
                    continue;
                }
                var current = column.Read(record.Model);
                if (normalized == current)
                {
                    continue;
                }

                // Try it on a scratch copy first and read it back: the game data stores most fields in a
                // fixed number of bits, and the model would otherwise silently wrap an out-of-range value.
                scratch ??= Clone(record.Model);
                try
                {
                    column.Write(scratch, text);
                }
                catch (Exception ex) when (ex is CsvValueException or ArgumentException or InvalidCastException or OverflowException)
                {
                    plan.Errors.Add($"Line {line} (Id {id}), {column.Header}: '{text.Trim()}' can't be stored ({ex.Message}).");
                    continue;
                }
                var stored = column.Read(scratch);
                if (stored != normalized)
                {
                    plan.Errors.Add($"Line {line} (Id {id}), {column.Header}: '{text.Trim()}' doesn't fit this field (it would be saved as '{stored}').");
                    continue;
                }
                plan.Changes.Add(new CsvChange(record, column, current, normalized));
            }
        }

        if (plan.Errors.Count > 0)
        {
            plan.Changes.Clear();
        }
        return plan;
    }

    public static void Apply(CsvImportPlan plan)
    {
        if (!plan.CanApply)
        {
            throw new InvalidOperationException("Cannot apply an import plan that has errors");
        }
        foreach (var change in plan.Changes)
        {
            change.Column.Write(change.Record.Model, change.NewValue);
        }
    }

    /// <summary>
    /// Make an independent copy of a record to try edits on. Uses the model's own constructor
    /// (so no editor event handlers are copied), passing the game culture for the models whose
    /// layout depends on it (Japanese vs. other releases).
    /// </summary>
    internal static object Clone(object model)
    {
        if (model is BaseDataWindow window)
        {
            var type = model.GetType();
            var data = (byte[])window.Data.Clone();
            var plain = type.GetConstructor([typeof(byte[])]);
            if (plain != null)
            {
                return plain.Invoke([data]);
            }
            var withCulture = type.GetConstructor([typeof(byte[]), typeof(ConquestGameCode)]);
            var cultureField = type.GetField("_culture", BindingFlags.NonPublic | BindingFlags.Instance);
            if (withCulture != null && cultureField?.GetValue(model) is ConquestGameCode culture)
            {
                return withCulture.Invoke([data, culture]);
            }
        }
        throw new NotSupportedException($"Can't make a scratch copy of {model.GetType().Name}");
    }
}
