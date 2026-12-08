using RanseiLink.Core.Services;

namespace CsvPlugin.Csv;

/// <summary>One record in a category: a move, a Pokémon, a scenario warrior, ...</summary>
public sealed record CsvRecord(int? Scenario, int Id, string Label, object Model);

/// <summary>The loaded records of a category, plus how to save them back into the mod.</summary>
public sealed class CsvCategoryData(IReadOnlyList<CsvRecord> records, Action save)
{
    public IReadOnlyList<CsvRecord> Records { get; } = records;
    public void Save() => save();
}

/// <summary>
/// A kind of data that can be exported to and imported from one CSV file.
/// </summary>
public sealed class CsvCategory
{
    public const string ScenarioHeader = "Scenario";
    public const string IdHeader = "Id";
    public const string LabelHeader = "Label";

    public CsvCategory(string name, bool isPerScenario, IReadOnlyList<CsvColumn> columns, Func<IServiceGetter, CsvCategoryData> load)
    {
        Name = name;
        IsPerScenario = isPerScenario;
        Columns = columns;
        _load = load;
    }

    private readonly Func<IServiceGetter, CsvCategoryData> _load;

    public string Name { get; }

    /// <summary>
    /// Scenario data (scenario Pokémon, scenario warriors) has one set of records per scenario,
    /// so its rows are keyed by Scenario + Id rather than just Id.
    /// </summary>
    public bool IsPerScenario { get; }

    public IReadOnlyList<CsvColumn> Columns { get; }

    public CsvCategoryData Load(IServiceGetter services) => _load(services);

    public string SuggestedFileName => Name.Replace(" ", "") + ".csv";
}
