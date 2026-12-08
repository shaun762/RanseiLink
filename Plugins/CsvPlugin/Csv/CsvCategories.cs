using RanseiLink.Core;
using RanseiLink.Core.Enums;
using RanseiLink.Core.Models;
using RanseiLink.Core.Services;
using RanseiLink.Core.Services.ModelServices;

namespace CsvPlugin.Csv;

/// <summary>
/// Every category that can be exported/imported. Most columns come straight from the model's
/// properties (the same fields the editor shows); the extras below cover fields the editor
/// edits through methods rather than properties (habitats, shop availability, range grids, ...).
/// </summary>
public static class CsvCategories
{
    private static readonly KingdomId[] Kingdoms = EnumUtil.GetValuesExceptDefaults<KingdomId>().ToArray();
    private static readonly PokemonId[] PokemonIds = EnumUtil.GetValuesExceptDefaults<PokemonId>().ToArray();

    public static readonly CsvCategory Move = Simple<IMoveService, Move>("Moves", CsvColumn.FromProperties(typeof(Move)));

    public static readonly CsvCategory MoveRange = Simple<IMoveRangeService, MoveRange>("Move Ranges", RangeColumns());

    public static readonly CsvCategory Ability = Simple<IAbilityService, Ability>("Abilities", CsvColumn.FromProperties(typeof(Ability)));

    public static readonly CsvCategory WarriorSkill = Simple<IWarriorSkillService, WarriorSkill>("Warrior Skills", CsvColumn.FromProperties(typeof(WarriorSkill)));

    public static readonly CsvCategory Pokemon = Simple<IPokemonService, Pokemon>("Pokemon", PokemonColumns());

    public static readonly CsvCategory BaseWarrior = Simple<IBaseWarriorService, BaseWarrior>("Warriors", CsvColumn.FromProperties(typeof(BaseWarrior)));

    public static readonly CsvCategory MaxLink = Simple<IMaxLinkService, MaxLink>("Max Links", MaxLinkColumns());

    public static readonly CsvCategory Item = Simple<IItemService, Item>("Items", ItemColumns());

    public static readonly CsvCategory Building = Simple<IBuildingService, Building>("Buildings", CsvColumn.FromProperties(typeof(Building)));

    public static readonly CsvCategory Kingdom = Simple<IKingdomService, Kingdom>("Kingdoms", CsvColumn.FromProperties(typeof(Kingdom)));

    public static readonly CsvCategory Episode = Simple<IEpisodeService, Episode>("Episodes", EpisodeColumns());

    public static readonly CsvCategory BattleConfig = Simple<IBattleConfigService, BattleConfig>("Battle Configs", CsvColumn.FromProperties(typeof(BattleConfig)));

    public static readonly CsvCategory EventSpeaker = Simple<IEventSpeakerService, EventSpeaker>("Event Speakers", CsvColumn.FromProperties(typeof(EventSpeaker)));

    public static readonly CsvCategory Gimmick = Simple<IGimmickService, Gimmick>("Gimmicks", CsvColumn.FromProperties(typeof(Gimmick)));

    public static readonly CsvCategory GimmickRange = Simple<IGimmickRangeService, MoveRange>("Gimmick Ranges", RangeColumns());

    public static readonly CsvCategory GimmickObject = Simple<IGimmickObjectService, GimmickObject>("Gimmick Objects", CsvColumn.FromProperties(typeof(GimmickObject)));

    public static readonly CsvCategory MapPoint = Simple<IMapPointService, MapPoint>("Map Points", CsvColumn.FromProperties(typeof(MapPoint)));

    public static readonly CsvCategory MoveAnimation = Simple<IMoveAnimationService, MoveAnimation>("Move Animations", CsvColumn.FromProperties(typeof(MoveAnimation)));

    public static readonly CsvCategory ScenarioPokemon = PerScenario<IScenarioPokemonService, IChildScenarioPokemonService, ScenarioPokemon>(
        "Scenario Pokemon", CsvColumn.FromProperties(typeof(ScenarioPokemon)));

    public static readonly CsvCategory ScenarioWarrior = PerScenario<IScenarioWarriorService, IChildScenarioWarriorService, ScenarioWarrior>(
        "Scenario Warriors", ScenarioWarriorColumns());

    public static readonly IReadOnlyList<CsvCategory> All =
    [
        Move, MoveRange, Ability, WarriorSkill, Pokemon, BaseWarrior, MaxLink, Item, Building, Kingdom,
        Episode, ScenarioPokemon, ScenarioWarrior, BattleConfig, EventSpeaker, Gimmick, GimmickRange,
        GimmickObject, MapPoint, MoveAnimation,
    ];

    public static CsvCategory? Find(string name) => All.FirstOrDefault(c => c.Name == name);

    // ---- loaders ----

    private static string SafeName(IModelService service, int id)
    {
        try
        {
            return service.IdToName(id);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static CsvCategory Simple<TService, TModel>(string name, IReadOnlyList<CsvColumn> columns)
        where TService : IModelService<TModel>
        where TModel : notnull
    {
        return new CsvCategory(name, false, columns, services =>
        {
            var service = services.Get<TService>();
            var records = service.ValidIds()
                .Select(id => new CsvRecord(null, id, SafeName(service, id), service.Retrieve(id)))
                .ToList();
            return new CsvCategoryData(records, service.Save);
        });
    }

    private static CsvCategory PerScenario<TService, TChildService, TModel>(string name, IReadOnlyList<CsvColumn> columns)
        where TService : IModelService<TChildService>
        where TChildService : IModelService<TModel>
        where TModel : notnull
    {
        return new CsvCategory(name, true, columns, services =>
        {
            var service = services.Get<TService>();
            var records = new List<CsvRecord>();
            foreach (var scenario in service.ValidIds())
            {
                var child = service.Retrieve(scenario);
                foreach (var id in child.ValidIds())
                {
                    records.Add(new CsvRecord(scenario, id, SafeName(child, id), child.Retrieve(id)));
                }
            }
            return new CsvCategoryData(records, service.Save);
        });
    }

    // ---- extra columns ----

    internal static List<CsvColumn> RangeColumns()
    {
        var columns = new List<CsvColumn>();
        for (int row = 0; row < 6; row++)
        {
            int r = row;
            columns.Add(CsvColumn.Create<MoveRange, bool[]>(
                $"Row{r + 1}",
                MoveRangeRowCodec.Instance,
                m => Enumerable.Range(0, MoveRangeRowCodec.Width).Select(c => m.GetInRange(r, c)).ToArray(),
                (m, cells) =>
                {
                    for (int c = 0; c < MoveRangeRowCodec.Width; c++)
                    {
                        m.SetInRange(r, c, cells[c]);
                    }
                }));
        }
        return columns;
    }

    internal static List<CsvColumn> PokemonColumns()
    {
        // The editor rebuilds the evolution table on save, so these two are for reference only.
        var columns = CsvColumn.FromProperties(typeof(Pokemon),
            readOnly: new HashSet<string> { nameof(RanseiLink.Core.Models.Pokemon.MinEvolutionTableEntry), nameof(RanseiLink.Core.Models.Pokemon.MaxEvolutionTableEntry) });

        columns.Add(CsvColumn.Create<Pokemon, List<PokemonId>>(
            "Evolutions",
            new EnumListCodec<PokemonId>(),
            p => p.Evolutions,
            (p, v) => p.Evolutions = v));

        foreach (var kingdom in Kingdoms)
        {
            var k = kingdom;
            columns.Add(CsvColumn.Create<Pokemon, bool>($"Habitat_{k}", BoolCodec.Instance,
                p => p.GetEncounterable(k, false), (p, v) => p.SetEncounterable(k, false, v)));
            columns.Add(CsvColumn.Create<Pokemon, bool>($"Habitat_{k}_Lv2", BoolCodec.Instance,
                p => p.GetEncounterable(k, true), (p, v) => p.SetEncounterable(k, true, v)));
        }
        return columns;
    }

    internal static List<CsvColumn> ItemColumns()
    {
        var columns = CsvColumn.FromProperties(typeof(Item));
        foreach (var kingdom in Kingdoms)
        {
            var k = kingdom;
            columns.Add(CsvColumn.Create<Item, bool>($"Purchasable_{k}", BoolCodec.Instance,
                i => i.GetPurchasable(k), (i, v) => i.SetPurchasable(k, v)));
        }
        return columns;
    }

    internal static List<CsvColumn> EpisodeColumns()
    {
        var columns = CsvColumn.FromProperties(typeof(Episode));
        foreach (var kingdom in Kingdoms)
        {
            var k = kingdom;
            columns.Add(CsvColumn.Create<Episode, bool>($"StartKingdom_{k}", BoolCodec.Instance,
                e => e.GetIsStartKingdom(k), (e, v) => e.SetIsStartKingdom(k, v)));
        }
        foreach (var kingdom in Kingdoms)
        {
            var k = kingdom;
            columns.Add(CsvColumn.Create<Episode, bool>($"UnlockedKingdom_{k}", BoolCodec.Instance,
                e => e.GetIsUnlockedKingdom(k), (e, v) => e.SetIsUnlockedKingdom(k, v)));
        }
        return columns;
    }

    internal static List<CsvColumn> ScenarioWarriorColumns()
    {
        var columns = CsvColumn.FromProperties(typeof(ScenarioWarrior));
        for (int slot = 0; slot < 8; slot++)
        {
            int s = slot;
            // Index into this scenario's Scenario Pokemon list; 1100 means the slot is empty.
            columns.Add(CsvColumn.Create<ScenarioWarrior, int>($"ScenarioPokemon{s + 1}", IntCodec.Instance,
                w => w.GetScenarioPokemon(s), (w, v) => w.SetScenarioPokemon(s, v)));
        }
        return columns;
    }

    internal static List<CsvColumn> MaxLinkColumns()
    {
        var columns = new List<CsvColumn>();
        foreach (var pokemon in PokemonIds)
        {
            var p = pokemon;
            columns.Add(CsvColumn.Create<MaxLink, int>(p.ToString(), IntCodec.Instance,
                m => m.GetMaxLink(p), (m, v) => m.SetMaxLink(p, v)));
        }
        return columns;
    }
}
