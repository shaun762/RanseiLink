using CsvPlugin.Csv;
using FluentAssertions;
using RanseiLink.Core.Enums;
using RanseiLink.Core.Services;
using RanseiLink.Core.Services.ModelServices;
using Xunit;

namespace RanseiLink.CsvPluginTests;

/// <summary>
/// Full file round trip through the real MoveService, using a synthetic all-zero data file in a temp folder
/// (no ROM or extracted game data involved).
/// </summary>
public class EndToEndTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("csvplugin-test-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class Services(object service) : IServiceGetter
    {
        public T Get<T>() => (T)service;
        public void Dispose() { }
    }

    [Fact]
    public void ExportEditInSpreadsheetImportSaveReload()
    {
        var dataFile = Path.Combine(_dir, "move.dat");
        File.WriteAllBytes(dataFile, new byte[143 * 0x24]);
        var service = MoveService.Load(dataFile);
        service.Retrieve(MoveId.Thunderbolt).Name = "Thunder";
        service.Retrieve(MoveId.Thunderbolt).Type = TypeId.Electric;
        service.Save();
        var services = new Services(service);

        // Export
        var csvPath = Path.Combine(_dir, "Moves.csv");
        var category = CsvCategories.Move;
        CsvExporter.Export(category, category.Load(services), csvPath);
        File.ReadAllBytes(csvPath).Take(3).Should().Equal(0xEF, 0xBB, 0xBF);

        // "Edit in Excel": change Thunder's power/accuracy/range/effect chance, save as semicolon CSV without BOM
        var rows = CsvFile.Read(csvPath);
        var h = rows[0];
        var thunder = rows.Single(r => r[h.IndexOf("Name")] == "Thunder");
        thunder[h.IndexOf("Power")] = "95";
        thunder[h.IndexOf("Accuracy")] = "75";
        thunder[h.IndexOf("Range")] = "5";
        thunder[h.IndexOf("Effect1")] = nameof(MoveEffectId.ChanceToParalyzeTarget);
        thunder[h.IndexOf("Effect1_Quantity")] = "30";
        File.WriteAllText(csvPath, string.Join("\r\n", rows.Select(r => string.Join(";", r))));

        // Import into a freshly loaded service, as the plugin does
        var fresh = MoveService.Load(dataFile);
        var data = category.Load(new Services(fresh));
        var plan = CsvImporter.Plan(category, data, CsvFile.Read(csvPath));
        plan.Errors.Should().BeEmpty();
        plan.Changes.Should().HaveCount(5);
        plan.Warnings.Should().BeEmpty();
        CsvImporter.Apply(plan);
        data.Save();

        var reloaded = MoveService.Load(dataFile).Retrieve(MoveId.Thunderbolt);
        reloaded.Name.Should().Be("Thunder");
        reloaded.Power.Should().Be(95);
        reloaded.Accuracy.Should().Be(75);
        reloaded.Effect1.Should().Be(MoveEffectId.ChanceToParalyzeTarget);
        reloaded.Effect1_Quantity.Should().Be(30);
        ((int)reloaded.Range).Should().Be(5);
        MoveService.Load(dataFile).Retrieve(MoveId.Tackle).Power.Should().Be(0, "other moves untouched");
    }
}
