using System.Text.Json.Serialization;

namespace FindersKeepers;

/// <summary>
/// Everything in config.json. Each value has a default here, so a key missing from the file
/// keeps working. Percent values are 0-100, chances written as "...Chance" are 0-1.
/// </summary>
public class ModConfig
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>Loss chance (0-100) used for an item when the client plugin sent no death snapshot.</summary>
    [JsonPropertyName("fallbackLossPercent")]
    public double FallbackLossPercent { get; set; } = 55;

    /// <summary>Every item left on your body (or another body) has at least this loss chance. Keeps insurance a risk.</summary>
    [JsonPropertyName("minLossPercentOnBody")]
    public double MinLossPercentOnBody { get; set; } = 25;

    /// <summary>Items you dropped or hid have at least this loss chance ("a player stumbles on it").</summary>
    [JsonPropertyName("minLossPercentHidden")]
    public double MinLossPercentHidden { get; set; } = 8;

    /// <summary>No item is lost with more than this chance.</summary>
    [JsonPropertyName("maxLossPercent")]
    public double MaxLossPercent { get; set; } = 95;

    /// <summary>How many simulated "rest of the raid" outcomes are averaged to get each item's loss chance.</summary>
    [JsonPropertyName("simulationRuns")]
    public int SimulationRuns { get; set; } = 400;

    /// <summary>Snapshots older than this are ignored (the raid end did not follow).</summary>
    [JsonPropertyName("snapshotMaxAgeSeconds")]
    public int SnapshotMaxAgeSeconds { get; set; } = 900;

    /// <summary>Decisions for insurance that never got processed are dropped after this many days.</summary>
    [JsonPropertyName("decisionMaxAgeDays")]
    public int DecisionMaxAgeDays { get; set; } = 30;

    /// <summary>Also print the reasoning when the client's F12 toggle is off (server-side override).</summary>
    [JsonPropertyName("alwaysLogReasoning")]
    public bool AlwaysLogReasoning { get; set; } = false;

    [JsonPropertyName("killer")]
    public KillerConfig Killer { get; set; } = new();

    [JsonPropertyName("laterLooters")]
    public LaterLooterConfig LaterLooters { get; set; } = new();

    [JsonPropertyName("desire")]
    public DesireConfig Desire { get; set; } = new();

    [JsonPropertyName("attachments")]
    public AttachmentConfig Attachments { get; set; } = new();

    /// <summary>How busy each map is overall (1.0 = average). Keys are location ids.</summary>
    [JsonPropertyName("mapTraffic")]
    public Dictionary<string, double> MapTraffic { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["factory4_day"] = 1.6,
        ["factory4_night"] = 1.5,
        ["laboratory"] = 1.4,
        ["labyrinth"] = 1.3,
        ["sandbox"] = 1.4,
        ["sandbox_high"] = 1.4,
        ["rezervbase"] = 1.2,
        ["interchange"] = 1.2,
        ["tarkovstreets"] = 1.2,
        ["bigmap"] = 1.0,
        ["lighthouse"] = 0.9,
        ["shoreline"] = 0.9,
        ["woods"] = 0.7,
    };

    /// <summary>
    /// How thoroughly players search each raid container type (0-1), by English container name.
    /// Unlisted containers use "default".
    /// </summary>
    [JsonPropertyName("containerSearchRates")]
    public Dictionary<string, double> ContainerSearchRates { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["default"] = 0.8,
        ["Weapon box"] = 1.0,
        ["Jacket"] = 0.95,
        ["Safe"] = 1.0,
        ["Bank safe"] = 1.0,
        ["PC block"] = 0.9,
        ["Duffle bag"] = 0.9,
        ["Plastic suitcase"] = 0.95,
        ["Toolbox"] = 0.85,
        ["Drawer"] = 0.85,
        ["Medcase"] = 0.85,
        ["Medbag SMU06"] = 0.85,
        ["Cash register"] = 0.75,
        ["Grenade box"] = 0.8,
        ["Wooden ammo box"] = 0.8,
        ["Wooden crate"] = 0.75,
        ["Box full of junk"] = 0.5,
        ["Dead Scav"] = 0.9,
        ["Scav body"] = 0.9,
        ["PMC body"] = 0.95,
        ["Buried barrel cache"] = 0.45,
        ["Ground cache"] = 0.4,
        ["Common fund stash"] = 0.6,
    };
}

public class KillerConfig
{
    /// <summary>Per killer type: chance they go loot your body, and chance they survive and extract with it.</summary>
    [JsonPropertyName("roles")]
    public Dictionary<string, RoleConfig> Roles { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pmc"] = new() { LootChance = 0.95, ExtractChance = 0.75 },
        ["scav"] = new() { LootChance = 0.7, ExtractChance = 0.6 },
        ["raider"] = new() { LootChance = 0.5, ExtractChance = 0.5 },
        ["rogue"] = new() { LootChance = 0.4, ExtractChance = 0.4 },
        ["boss"] = new() { LootChance = 0.1, ExtractChance = 0.25 },
        ["follower"] = new() { LootChance = 0.2, ExtractChance = 0.3 },
        ["cultist"] = new() { LootChance = 0.3, ExtractChance = 0.3 },
        ["other"] = new() { LootChance = 0.3, ExtractChance = 0.4 },
    };

    /// <summary>A killer on 0% health extracts with this fraction of their normal chance (scales up to 1 at full health).</summary>
    [JsonPropertyName("extractAtZeroHealthFactor")]
    public double ExtractAtZeroHealthFactor { get; set; } = 0.55;

    /// <summary>Killer further than this (metres) from your body is less likely to walk over.</summary>
    [JsonPropertyName("farDistance")]
    public double FarDistance { get; set; } = 120;

    [JsonPropertyName("farLootMultiplier")]
    public double FarLootMultiplier { get; set; } = 0.6;

    /// <summary>Your items lying on the ground within this many metres of your body count as "on the body" for the killer.</summary>
    [JsonPropertyName("reachAroundBody")]
    public double ReachAroundBody { get; set; } = 10;

    /// <summary>Killer's slot is empty: chance to take your item for it (scaled by how much they want it).</summary>
    [JsonPropertyName("swapIntoEmptySlot")]
    public double SwapIntoEmptySlot { get; set; } = 0.85;

    /// <summary>Your item is worth this many times the killer's own: they swap.</summary>
    [JsonPropertyName("upgradeValueRatio")]
    public double UpgradeValueRatio { get; set; } = 1.3;

    [JsonPropertyName("swapWhenUpgrade")]
    public double SwapWhenUpgrade { get; set; } = 0.7;

    /// <summary>Not an upgrade and doesn't fit their bags: they leave it.</summary>
    [JsonPropertyName("swapWhenNotUpgrade")]
    public double SwapWhenNotUpgrade { get; set; } = 0.08;

    /// <summary>Overall greed multiplier for stowing loose items that fit.</summary>
    [JsonPropertyName("greed")]
    public double Greed { get; set; } = 1.0;

    /// <summary>Chance a killer strips attachments from a gun they leave behind.</summary>
    [JsonPropertyName("stripLeftWeaponChance")]
    public double StripLeftWeaponChance { get; set; } = 0.6;
}

public class RoleConfig
{
    [JsonPropertyName("lootChance")]
    public double LootChance { get; set; }

    [JsonPropertyName("extractChance")]
    public double ExtractChance { get; set; }
}

public class LaterLooterConfig
{
    /// <summary>Base chance per raid minute that a spot of average traffic is visited by someone who searches it.</summary>
    [JsonPropertyName("baseDiscoveryPerMinute")]
    public double BaseDiscoveryPerMinute { get; set; } = 0.035;

    /// <summary>Remaining raid time beyond this doesn't add more risk.</summary>
    [JsonPropertyName("maxMinutesConsidered")]
    public double MaxMinutesConsidered { get; set; } = 45;

    [JsonPropertyName("perNearbyContainer")]
    public double PerNearbyContainer { get; set; } = 0.06;

    [JsonPropertyName("perNearbyLooseLoot")]
    public double PerNearbyLooseLoot { get; set; } = 0.02;

    /// <summary>Extra traffic right next to an extract, fading with distance.</summary>
    [JsonPropertyName("extractBonus")]
    public double ExtractBonus { get; set; } = 0.8;

    [JsonPropertyName("extractFadeMetres")]
    public double ExtractFadeMetres { get; set; } = 80;

    /// <summary>Extra traffic per living player within 50 m when the raid ended for you.</summary>
    [JsonPropertyName("perNearbyPlayer")]
    public double PerNearbyPlayer { get; set; } = 0.25;

    /// <summary>Number of living PMCs (+ half the scavs) that counts as a "full" raid.</summary>
    [JsonPropertyName("referenceAlivePlayers")]
    public double ReferenceAlivePlayers { get; set; } = 12;

    [JsonPropertyName("bodyExposure")]
    public double BodyExposure { get; set; } = 1.0;

    [JsonPropertyName("groundExposure")]
    public double GroundExposure { get; set; } = 0.6;

    /// <summary>Fully hidden (no sight lines) still has this much of normal visibility.</summary>
    [JsonPropertyName("minVisibility")]
    public double MinVisibility { get; set; } = 0.15;

    /// <summary>Visibility multiplier for something inside a bush or foliage.</summary>
    [JsonPropertyName("foliageMultiplier")]
    public double FoliageMultiplier { get; set; } = 0.35;

    /// <summary>Indoors bodies get walked past more (rooms get cleared).</summary>
    [JsonPropertyName("indoorsMultiplier")]
    public double IndoorsMultiplier { get; set; } = 1.15;

    [JsonPropertyName("extractChance")]
    public double ExtractChance { get; set; } = 0.6;

    /// <summary>Free bag space (cells) of a typical looter.</summary>
    [JsonPropertyName("freeCells")]
    public int FreeCells { get; set; } = 14;

    [JsonPropertyName("swapBackpackChance")]
    public double SwapBackpackChance { get; set; } = 0.4;

    [JsonPropertyName("swapArmorOrRigChance")]
    public double SwapArmorOrRigChance { get; set; } = 0.45;

    [JsonPropertyName("takeWeaponChance")]
    public double TakeWeaponChance { get; set; } = 0.6;

    [JsonPropertyName("stripLeftWeaponChance")]
    public double StripLeftWeaponChance { get; set; } = 0.5;
}

public class DesireConfig
{
    [JsonPropertyName("minValuePerCell")]
    public double MinValuePerCell { get; set; } = 1500;

    [JsonPropertyName("maxValuePerCell")]
    public double MaxValuePerCell { get; set; } = 40000;

    [JsonPropertyName("minTotalValue")]
    public double MinTotalValue { get; set; } = 10000;

    [JsonPropertyName("maxTotalValue")]
    public double MaxTotalValue { get; set; } = 400000;

    /// <summary>Even junk gets picked up this often by someone who can carry it.</summary>
    [JsonPropertyName("minDesire")]
    public double MinDesire { get; set; } = 0.05;
}

public class AttachmentConfig
{
    /// <summary>When a gun is stripped, each attachment worth at least this much is taken with stripChance.</summary>
    [JsonPropertyName("minRoublePriceToBeTaken")]
    public double MinRoublePriceToBeTaken { get; set; } = 15000;

    [JsonPropertyName("stripChance")]
    public double StripChance { get; set; } = 0.6;
}
