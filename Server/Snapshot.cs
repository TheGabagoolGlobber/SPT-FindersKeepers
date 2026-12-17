using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Utils;

namespace FindersKeepers;

/// <summary>
/// What the client plugin saw when the raid ended: who killed you, where your body and your
/// dropped/hidden insured items are, and how exposed each of those spots is.
/// The client only reports facts; every judgement is made on the server from config.json.
/// </summary>
public record DeathSnapshot : IRequestData
{
    [JsonPropertyName("version")] public int Version { get; set; }
    [JsonPropertyName("logReasoning")] public bool LogReasoning { get; set; }
    [JsonPropertyName("map")] public string? Map { get; set; }
    [JsonPropertyName("exitStatus")] public string? ExitStatus { get; set; }
    [JsonPropertyName("raidSecondsLeft")] public double RaidSecondsLeft { get; set; }
    [JsonPropertyName("alivePmcs")] public int AlivePmcs { get; set; }
    [JsonPropertyName("aliveScavs")] public int AliveScavs { get; set; }
    [JsonPropertyName("killer")] public KillerInfo? Killer { get; set; }
    [JsonPropertyName("holders")] public List<HolderInfo> Holders { get; set; } = [];
    [JsonPropertyName("items")] public List<SnapshotItem> Items { get; set; } = [];
}

public record KillerInfo
{
    [JsonPropertyName("profileId")] public string? ProfileId { get; set; }
    /// <summary>WildSpawnType as text, e.g. pmcUSEC, assault, bossKilla.</summary>
    [JsonPropertyName("role")] public string? Role { get; set; }
    [JsonPropertyName("side")] public string? Side { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("alive")] public bool Alive { get; set; }
    [JsonPropertyName("healthFraction")] public double HealthFraction { get; set; } = 1;
    /// <summary>Free cells in the killer's backpack, rig and pockets.</summary>
    [JsonPropertyName("freeCells")] public int FreeCells { get; set; }
    [JsonPropertyName("distanceToBody")] public double DistanceToBody { get; set; }
    /// <summary>Equipment slot name -> template id the killer wears (missing = empty slot).</summary>
    [JsonPropertyName("slots")] public Dictionary<string, string> Slots { get; set; } = [];
    /// <summary>Equipment slot name -> template ids of everything in that slot's item (weapon attachments etc.), for value.</summary>
    [JsonPropertyName("slotContents")] public Dictionary<string, List<string>> SlotContents { get; set; } = [];
}

/// <summary>A place items sit in: your body, another body, the ground, or a raid container.</summary>
public record HolderInfo
{
    [JsonPropertyName("index")] public int Index { get; set; }
    /// <summary>OwnBody, Corpse, Ground or Container.</summary>
    [JsonPropertyName("kind")] public string Kind { get; set; } = "Ground";
    [JsonPropertyName("containerTpl")] public string? ContainerTpl { get; set; }
    /// <summary>0..1, share of nearby viewpoints with a clear line of sight (AI vision layers, so grass and bushes block it).</summary>
    [JsonPropertyName("visibility")] public double Visibility { get; set; } = 1;
    [JsonPropertyName("inFoliage")] public bool InFoliage { get; set; }
    [JsonPropertyName("indoors")] public bool Indoors { get; set; }
    [JsonPropertyName("nearbyContainers")] public int NearbyContainers { get; set; }
    [JsonPropertyName("nearbyLooseLoot")] public int NearbyLooseLoot { get; set; }
    [JsonPropertyName("distToExtract")] public double DistToExtract { get; set; } = 9999;
    [JsonPropertyName("playersWithin50")] public int PlayersWithin50 { get; set; }
    [JsonPropertyName("distToBody")] public double DistToBody { get; set; } = 9999;
}

/// <summary>One of your lost insured items, or a container on the way to one (an uninsured backpack, a rig).</summary>
public record SnapshotItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("tpl")] public string Tpl { get; set; } = "";
    [JsonPropertyName("parentId")] public string? ParentId { get; set; }
    [JsonPropertyName("holder")] public int Holder { get; set; }
    /// <summary>Set when the item sits directly in a body's equipment slot (Backpack, ArmorVest, FirstPrimaryWeapon...).</summary>
    [JsonPropertyName("equipSlot")] public string? EquipSlot { get; set; }
    [JsonPropertyName("width")] public int Width { get; set; } = 1;
    [JsonPropertyName("height")] public int Height { get; set; } = 1;
    /// <summary>The killer has a free spot in their backpack, rig or pockets this item fits in (container filters included).</summary>
    [JsonPropertyName("killerFits")] public bool KillerFits { get; set; }
    [JsonPropertyName("insured")] public bool Insured { get; set; }
    /// <summary>Template ids of everything inside/attached, for the item's full value.</summary>
    [JsonPropertyName("contentTpls")] public List<string> ContentTpls { get; set; } = [];
}
