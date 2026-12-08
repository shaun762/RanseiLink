using CsvPlugin.Csv;
using FluentAssertions;
using RanseiLink.Core.Enums;
using RanseiLink.Core.Models;
using Xunit;

namespace RanseiLink.CsvPluginTests;

public class CsvCategoryTests
{
    private static CsvCategoryData DataOf(params object[] models)
        => new(models.Select((m, i) => new CsvRecord(null, i, $"#{i}", m)).ToList(), () => { });

    private static List<List<string>> Sheet(CsvCategory category, CsvCategoryData data)
        => CsvFile.ReadFromString(CsvFile.WriteToString(CsvExporter.BuildRows(category, data.Records)));

    [Fact]
    public void EveryCategoryHasUniqueHeadersAndAtLeastOneEditableColumn()
    {
        foreach (var category in CsvCategories.All)
        {
            category.Columns.Select(c => c.Header).Should().OnlyHaveUniqueItems(category.Name);
            category.Columns.Should().Contain(c => !c.IsReadOnly, category.Name);
            category.Columns.Select(c => c.Header).Should().NotContain(["Id", "Label"], category.Name);
            if (category.IsPerScenario)
            {
                category.Columns.Select(c => c.Header).Should().NotContain("Scenario", category.Name);
            }
        }
        CsvCategories.All.Select(c => c.SuggestedFileName).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void EveryCategoryRoundTripsBlankSyntheticData()
    {
        foreach (var category in CsvCategories.All)
        {
            int? scenario = category.IsPerScenario ? 0 : null;
            var data = new CsvCategoryData(
                [new CsvRecord(scenario, 0, "a", CreateBlankFor(category)), new CsvRecord(scenario, 1, "b", CreateBlankFor(category))],
                () => { });
            var plan = CsvImporter.Plan(category, data, Sheet(category, data));
            plan.Errors.Should().BeEmpty(category.Name);
            plan.Changes.Should().BeEmpty(category.Name);
        }
    }

    private static object CreateBlankFor(CsvCategory category)
    {
        Type t = category.Name switch
        {
            "Moves" => typeof(Move),
            "Move Ranges" or "Gimmick Ranges" => typeof(MoveRange),
            "Abilities" => typeof(Ability),
            "Warrior Skills" => typeof(WarriorSkill),
            "Pokemon" => typeof(Pokemon),
            "Warriors" => typeof(BaseWarrior),
            "Max Links" => typeof(MaxLink),
            "Items" => typeof(Item),
            "Buildings" => typeof(Building),
            "Kingdoms" => typeof(Kingdom),
            "Episodes" => typeof(Episode),
            "Scenario Pokemon" => typeof(ScenarioPokemon),
            "Scenario Warriors" => typeof(ScenarioWarrior),
            "Battle Configs" => typeof(BattleConfig),
            "Event Speakers" => typeof(EventSpeaker),
            "Gimmicks" => typeof(Gimmick),
            "Gimmick Objects" => typeof(GimmickObject),
            "Map Points" => typeof(MapPoint),
            "Move Animations" => typeof(MoveAnimation),
            _ => throw new InvalidOperationException($"Add {category.Name} to this test"),
        };
        // Some models' layout depends on the game release; use a non-Japanese one like most ROMs.
        var cultureCtor = t.GetConstructor([typeof(ConquestGameCode)]);
        return cultureCtor != null ? cultureCtor.Invoke([ConquestGameCode.VPYT]) : Activator.CreateInstance(t)!;
    }

    [Fact]
    public void CultureDependentModelsCanBeEdited()
    {
        foreach (var culture in new[] { ConquestGameCode.VPYT, ConquestGameCode.VPYJ })
        {
            var skill = new WarriorSkill(culture) { Name = "Synth", Duration = 1 };
            var data = DataOf(skill);
            var plan = CsvImporter.Plan(CsvCategories.WarriorSkill, data, [["Id", "Duration", "Target"], ["0", "3", "SelfAndAllAllies"]]);
            plan.Errors.Should().BeEmpty(culture.ToString());
            CsvImporter.Apply(plan);
            skill.Duration.Should().Be(3);
        }
    }

    [Fact]
    public void MoveRangeRowsUseTheEditorGrid()
    {
        var range = new MoveRange();
        range.SetInRange(2, 2, true); // tile directly in front of the attacker
        var data = DataOf(range);
        var category = CsvCategories.MoveRange;
        var sheet = Sheet(category, data);
        sheet[0].Should().Contain(["Row1", "Row6"]);
        sheet[1][sheet[0].IndexOf("Row3")].Should().Be("..X..");

        sheet[1][sheet[0].IndexOf("Row1")] = "XX.XX";
        var plan = CsvImporter.Plan(category, data, sheet);
        plan.Errors.Should().BeEmpty();
        CsvImporter.Apply(plan);
        range.GetInRange(0, 0).Should().BeTrue();
        range.GetInRange(0, 2).Should().BeFalse();
        range.GetInRange(0, 4).Should().BeTrue();

        CsvImporter.Plan(category, data, [["Id", "Row2"], ["0", "XX"]]).Errors.Should().ContainSingle();
    }

    [Fact]
    public void PokemonHabitatsEvolutionsAndTypes()
    {
        var p = new Pokemon { Name = "Synthmon", Type1 = TypeId.Electric };
        var data = DataOf(p);
        var category = CsvCategories.Pokemon;
        var sheet = Sheet(category, data);
        sheet[1][sheet[0].IndexOf("Type1")].Should().Be("Electric");
        sheet[1][sheet[0].IndexOf("Habitat_Ignis")].Should().Be("FALSE");

        sheet[1][sheet[0].IndexOf("Habitat_Ignis")] = "TRUE";
        sheet[1][sheet[0].IndexOf("Habitat_Aurora_Lv2")] = "true";
        sheet[1][sheet[0].IndexOf("Evolutions")] = "Pikachu|Raichu";
        sheet[1][sheet[0].IndexOf("MinEvolutionTableEntry")] = "7"; // read-only, ignored
        var plan = CsvImporter.Plan(category, data, sheet);
        plan.Errors.Should().BeEmpty();
        plan.Changes.Should().HaveCount(3);
        CsvImporter.Apply(plan);
        p.GetEncounterable(KingdomId.Ignis, false).Should().BeTrue();
        p.GetEncounterable(KingdomId.Aurora, true).Should().BeTrue();
        p.GetEncounterable(KingdomId.Aurora, false).Should().BeFalse();
        p.Evolutions.Should().Equal(PokemonId.Pikachu, PokemonId.Raichu);
    }

    [Fact]
    public void MaxLinkOutOfRangeIsAnError()
    {
        var data = DataOf(new MaxLink());
        var category = CsvCategories.MaxLink;
        var plan = CsvImporter.Plan(category, data, [["Id", "Pikachu", "Eevee"], ["0", "100", "300"]]);
        plan.Errors.Should().ContainSingle().Which.Should().Contain("Eevee");
    }

    [Fact]
    public void ScenarioCategoriesAreKeyedByScenarioAndId()
    {
        var a = new ScenarioPokemon { HpIv = 1 };
        var b = new ScenarioPokemon { HpIv = 2 };
        var data = new CsvCategoryData([new CsvRecord(0, 5, "a", a), new CsvRecord(3, 5, "b", b)], () => { });
        var category = CsvCategories.ScenarioPokemon;
        var sheet = Sheet(category, data);
        sheet[0].Take(2).Should().Equal("Scenario", "Id");

        var plan = CsvImporter.Plan(category, data, [["Scenario", "Id", "HpIv"], ["3", "5", "15"]]);
        plan.Errors.Should().BeEmpty();
        CsvImporter.Apply(plan);
        a.HpIv.Should().Be(1);
        b.HpIv.Should().Be(15);

        CsvImporter.Plan(category, data, [["Id", "HpIv"], ["5", "15"]]).Errors.Should().ContainSingle();
    }
}
