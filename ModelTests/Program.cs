using System.Text.Json;
using System.Text.Encodings.Web;
using FindersKeepers;

if (args.Length > 0 && args[0] == "config")
{
    var opts = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    Console.WriteLine(JsonSerializer.Serialize(new ModConfig(), opts));
    return;
}

var cfg = new ModConfig();
var facts = new Facts();
InsuranceModel.ContainerNames = new(StringComparer.OrdinalIgnoreCase) { ["jacketTpl"] = "Jacket" };

KillerInfo Pmc(double hp = 1, int free = 16) => new()
{
    Role = "pmcUSEC", Side = "Usec", Name = "pmc", Alive = true, HealthFraction = hp, FreeCells = free, DistanceToBody = 30,
    Slots = new() { ["FirstPrimaryWeapon"] = "m4", ["SecondPrimaryWeapon"] = "akm", ["ArmorVest"] = "cheapArmor", ["Headwear"] = "goodHelmet",
                    ["Backpack"] = "pilgrim", ["TacticalVest"] = "rig", ["Holster"] = "pistol" },
};
KillerInfo Scav(int free = 8) => new()
{
    Role = "assault", Side = "Savage", Name = "scav", Alive = true, HealthFraction = 0.8, FreeCells = free, DistanceToBody = 20,
    Slots = new() { ["FirstPrimaryWeapon"] = "sks", ["Backpack"] = "cheapBag" },
};
HolderInfo Body(double vis = 0.8, bool foliage = false, int containers = 5, int loose = 10, double extract = 300, int players = 0) =>
    new() { Index = 0, Kind = "OwnBody", Visibility = vis, InFoliage = foliage, NearbyContainers = containers, NearbyLooseLoot = loose, DistToExtract = extract, PlayersWithin50 = players, DistToBody = 0 };

// Typical PMC loadout on the body (items marked insured).
List<SnapshotItem> Loadout() =>
[
    new() { Id = "armor", Tpl = "goodArmor", Holder = 0, EquipSlot = "ArmorVest", Width = 3, Height = 3, Insured = true },
    new() { Id = "helmet", Tpl = "okHelmet", Holder = 0, EquipSlot = "Headwear", Width = 2, Height = 2, Insured = true },
    new() { Id = "takedown", Tpl = "takedown", Holder = 0, EquipSlot = "Backpack", Width = 2, Height = 7, Insured = true },
    new() { Id = "gun", Tpl = "m4custom", Holder = 0, EquipSlot = "FirstPrimaryWeapon", Width = 5, Height = 2, Insured = true, ContentTpls = ["scope", "supp"] },
    new() { Id = "rig", Tpl = "rig", Holder = 0, EquipSlot = "TacticalVest", Width = 3, Height = 3, Insured = true },
    new() { Id = "ledx", Tpl = "ledx", Holder = 0, ParentId = "takedown", Width = 1, Height = 1, Insured = true, KillerFits = true },
    new() { Id = "food", Tpl = "tushonka", Holder = 0, ParentId = "rig", Width = 1, Height = 1, Insured = true, KillerFits = true },
];

var scenarios = new List<(string name, DeathSnapshot snap)>
{
    ("PMC killer, healthy, body in the open, 25 min left", new() { Map = "bigmap", RaidSecondsLeft = 1500, AlivePmcs = 8, AliveScavs = 10, Killer = Pmc(), Holders = [Body()], Items = Loadout() }),
    ("PMC killer at 15% hp", new() { Map = "bigmap", RaidSecondsLeft = 1500, AlivePmcs = 8, AliveScavs = 10, Killer = Pmc(0.15), Holders = [Body()], Items = Loadout() }),
    ("Scav killer, body in the open", new() { Map = "bigmap", RaidSecondsLeft = 1500, AlivePmcs = 8, AliveScavs = 10, Killer = Scav(), Holders = [Body()], Items = Loadout() }),
    ("No killer (mine), quiet woods spot, 30 min", new() { Map = "woods", RaidSecondsLeft = 1800, AlivePmcs = 6, AliveScavs = 8, Holders = [Body(0.5, false, 0, 2, 600)], Items = Loadout() }),
    ("No killer, busy Customs dorms, 30 min", new() { Map = "bigmap", RaidSecondsLeft = 1800, AlivePmcs = 8, AliveScavs = 10, Holders = [Body(0.9, false, 12, 25, 150, 2)], Items = Loadout() }),
    ("MIA (raid timer ran out)", new() { Map = "bigmap", RaidSecondsLeft = 0, AlivePmcs = 8, AliveScavs = 10, Holders = [Body()], Items = Loadout() }),
    ("Survived; gun hidden in a woods bush, 30 min left", new() { Map = "woods", RaidSecondsLeft = 1800, AlivePmcs = 6, AliveScavs = 8,
        Holders = [new() { Index = 0, Kind = "Ground", Visibility = 0.1, InFoliage = true, NearbyContainers = 0, NearbyLooseLoot = 1, DistToExtract = 500, DistToBody = 9999 }],
        Items = [new() { Id = "gun", Tpl = "m4custom", Holder = 0, Width = 5, Height = 2, Insured = true, ContentTpls = ["scope", "supp"] }] }),
    ("Survived; GPU-worthy item in a Jacket, busy area", new() { Map = "bigmap", RaidSecondsLeft = 1800, AlivePmcs = 8, AliveScavs = 10,
        Holders = [new() { Index = 0, Kind = "Container", ContainerTpl = "jacketTpl", NearbyContainers = 8, NearbyLooseLoot = 10, DistToExtract = 400, DistToBody = 9999 }],
        Items = [new() { Id = "armor", Tpl = "goodArmor", Holder = 0, Width = 3, Height = 3, Insured = true }] }),
};

var rng = new Random(1);
foreach (var (name, snap) in scenarios)
{
    var model = new InsuranceModel(cfg, snap, facts);
    var ids = snap.Items.Where(i => i.Insured).Select(i => i.Id).ToList();
    // Average many full decisions for an empirical return rate as well.
    var lostTally = ids.ToDictionary(i => i, _ => 0);
    Dictionary<string, ItemVerdict> last = [];
    const int trials = 300;
    for (var t = 0; t < trials; t++)
    {
        last = model.Decide(ids, rng);
        foreach (var v in last.Values) if (v.Lost) lostTally[v.Id]++;
    }
    Console.WriteLine($"\n== {name}  (killer group {model.KillerGroupName}, loots {model.KillerLootChance:P0}, extracts {model.KillerExtractChance:P0}, found later {model.FoundLaterChances.Values.First():P0})");
    foreach (var v in last.Values.OrderByDescending(v => v.LossChance))
        Console.WriteLine($"   {v.Name,-22} return {1 - v.LossChance,5:P0}  (observed {1 - lostTally[v.Id] / (double)trials,5:P0})  strip {v.StripChance:P0} | {string.Join("; ", v.Reasons)}");
}

class Facts : IItemFacts
{
    static readonly Dictionary<string, double> P = new()
    {
        ["goodArmor"] = 250000, ["cheapArmor"] = 60000, ["okHelmet"] = 40000, ["goodHelmet"] = 60000, ["takedown"] = 25000,
        ["pilgrim"] = 45000, ["cheapBag"] = 8000, ["m4custom"] = 60000, ["scope"] = 45000, ["supp"] = 40000, ["m4"] = 70000,
        ["akm"] = 35000, ["sks"] = 20000, ["rig"] = 20000, ["ledx"] = 900000, ["tushonka"] = 9000, ["pistol"] = 15000,
    };
    public double Price(string tpl) => P.GetValueOrDefault(tpl, 10000);
    public string Name(string tpl) => tpl;
    public bool IsBackpack(string tpl) => tpl is "takedown" or "pilgrim" or "cheapBag";
    public bool IsArmorOrRig(string tpl) => tpl.Contains("Armor") || tpl == "rig";
    public bool IsHeadwear(string tpl) => tpl.Contains("Helmet");
    public bool IsWeapon(string tpl) => tpl is "m4custom" or "m4" or "akm" or "sks" or "pistol";
}
