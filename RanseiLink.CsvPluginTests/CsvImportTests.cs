using CsvPlugin.Csv;
using FluentAssertions;
using RanseiLink.Core.Enums;
using RanseiLink.Core.Models;
using Xunit;

namespace RanseiLink.CsvPluginTests;

/// <summary>
/// All data here is synthetic: models are built from blank byte arrays, never from a ROM.
/// </summary>
public class CsvImportTests
{
    private static (CsvCategory, CsvCategoryData, List<Move>, Func<int>) MakeMoves()
    {
        var moves = new List<Move>();
        for (int i = 0; i < 4; i++)
        {
            var m = new Move { Name = $"Move{i}", Power = 40 + i, Accuracy = 90, Type = TypeId.Normal };
            moves.Add(m);
        }
        moves[2].Name = "Thunder";
        moves[2].Type = TypeId.Electric;
        int saves = 0;
        var data = new CsvCategoryData(
            moves.Select((m, i) => new CsvRecord(null, i, m.Name, (object)m)).ToList(),
            () => saves++);
        return (CsvCategories.Move, data, moves, () => saves);
    }

    private static List<List<string>> Sheet(CsvCategory category, CsvCategoryData data)
    {
        return CsvFile.ReadFromString(CsvFile.WriteToString(CsvExporter.BuildRows(category, data.Records)));
    }

    [Fact]
    public void ExportIsReadableAndHasExpectedColumns()
    {
        var (category, data, _, _) = MakeMoves();
        var sheet = Sheet(category, data);
        sheet[0].Take(3).Should().Equal("Id", "Label", "Name");
        sheet[0].Should().Contain(["Power", "Accuracy", "Type", "Range", "Effect1", "Effect1_Quantity"]);
        sheet[0].Should().NotContain("Name_MaxLength");
        var typeCol = sheet[0].IndexOf("Type");
        sheet[3][typeCol].Should().Be("Electric");
    }

    [Fact]
    public void UnchangedExportImportsWithNoChanges()
    {
        var (category, data, _, _) = MakeMoves();
        var plan = CsvImporter.Plan(category, data, Sheet(category, data));
        plan.Errors.Should().BeEmpty();
        plan.Changes.Should().BeEmpty();
    }

    [Fact]
    public void EditedCellsBecomeChanges_AndApplyWritesThem()
    {
        var (category, data, moves, saves) = MakeMoves();
        var sheet = Sheet(category, data);
        int power = sheet[0].IndexOf("Power"), acc = sheet[0].IndexOf("Accuracy"), eff = sheet[0].IndexOf("Effect1"), q = sheet[0].IndexOf("Effect1_Quantity");
        // Thunder: Id 2 is sheet row 3
        sheet[3][power] = "90";
        sheet[3][acc] = "70";
        sheet[3][eff] = "chancetoparalyzetarget"; // any case accepted
        sheet[3][q] = "30";

        var plan = CsvImporter.Plan(category, data, sheet);
        plan.Errors.Should().BeEmpty();
        plan.Changes.Should().HaveCount(4);
        plan.ChangedRecordCount.Should().Be(1);
        moves[2].Power.Should().Be(42, "planning must not change anything");

        CsvImporter.Apply(plan);
        data.Save();
        moves[2].Power.Should().Be(90);
        moves[2].Accuracy.Should().Be(70);
        moves[2].Effect1.Should().Be(MoveEffectId.ChanceToParalyzeTarget);
        moves[2].Effect1_Quantity.Should().Be(30);
        moves[1].Power.Should().Be(41);
        saves().Should().Be(1);
    }

    [Fact]
    public void TrimmedSheetWithOnlySomeRowsAndColumnsWorks()
    {
        var (category, data, moves, _) = MakeMoves();
        var sheet = new List<List<string>>
        {
            new() { "Power", "Id" },
            new() { "100", "2" },
            new() { "", "1" }, // blank = unchanged
        };
        var plan = CsvImporter.Plan(category, data, sheet);
        plan.Errors.Should().BeEmpty();
        plan.Changes.Should().ContainSingle();
        CsvImporter.Apply(plan);
        moves[2].Power.Should().Be(100);
        moves[1].Power.Should().Be(41);
    }

    [Fact]
    public void ValueTooBigForTheFieldIsAnError_AndNothingIsApplied()
    {
        var (category, data, moves, _) = MakeMoves();
        var sheet = new List<List<string>>
        {
            new() { "Id", "Power", "Accuracy" },
            new() { "1", "60", "80" },
            new() { "2", "300", "80" }, // Power is 8 bits: 300 would wrap to 44
        };
        var plan = CsvImporter.Plan(category, data, sheet);
        plan.CanApply.Should().BeFalse();
        plan.Errors.Should().ContainSingle().Which.Should().Contain("Power").And.Contain("300");
        plan.Changes.Should().BeEmpty();
        moves[1].Power.Should().Be(41);
    }

    [Fact]
    public void BadValuesUnknownIdsAndDuplicatesAreReported()
    {
        var (category, data, _, _) = MakeMoves();
        var sheet = new List<List<string>>
        {
            new() { "Id", "Type", "Power", "MadeUpColumn" },
            new() { "1", "NotAType", "50", "x" },
            new() { "99", "Fire", "50", "x" },
            new() { "abc", "Fire", "50", "x" },
            new() { "0", "Fire", "fifty", "x" },
            new() { "0", "Fire", "50", "x" },
        };
        var plan = CsvImporter.Plan(category, data, sheet);
        plan.Errors.Should().HaveCount(5);
        plan.Warnings.Should().ContainSingle().Which.Should().Contain("MadeUpColumn");
    }

    [Fact]
    public void MissingIdColumnIsAnError()
    {
        var (category, data, _, _) = MakeMoves();
        var plan = CsvImporter.Plan(category, data, [["Name", "Power"], ["Thunder", "1"]]);
        plan.Errors.Should().ContainSingle().Which.Should().Contain("Id");
    }

    [Fact]
    public void EnumsAcceptNumbers()
    {
        var (category, data, moves, _) = MakeMoves();
        var plan = CsvImporter.Plan(category, data, [["Id", "Type"], ["0", ((int)TypeId.Water).ToString()]]);
        plan.Errors.Should().BeEmpty();
        CsvImporter.Apply(plan);
        moves[0].Type.Should().Be(TypeId.Water);
    }

    [Fact]
    public void LabelAndReadOnlyColumnsAreIgnored()
    {
        var (category, data, _, _) = MakeMoves();
        var plan = CsvImporter.Plan(category, data, [["Id", "Label"], ["0", "Renamed in label column"]]);
        plan.Errors.Should().BeEmpty();
        plan.Changes.Should().BeEmpty();
    }

    [Fact]
    public void NameTooLongIsAnError()
    {
        var (category, data, _, _) = MakeMoves();
        var plan = CsvImporter.Plan(category, data, [["Id", "Name"], ["0", "ThisNameIsWayTooLongForAMove"]]);
        plan.Errors.Should().ContainSingle().Which.Should().Contain("Name");
    }
}
