using System.Collections.Generic;
using Newtonsoft.Json;

namespace FindersKeepers.Client
{
    // Field names must match the server's DeathSnapshot (Snapshot.cs in the server mod).

    public class SnapshotDto
    {
        [JsonProperty("version")] public int Version = 1;
        [JsonProperty("logReasoning")] public bool LogReasoning;
        [JsonProperty("map")] public string Map;
        [JsonProperty("exitStatus")] public string ExitStatus;
        [JsonProperty("raidSecondsLeft")] public double RaidSecondsLeft;
        [JsonProperty("alivePmcs")] public int AlivePmcs;
        [JsonProperty("aliveScavs")] public int AliveScavs;
        [JsonProperty("killer")] public KillerDto Killer;
        [JsonProperty("holders")] public List<HolderDto> Holders = new List<HolderDto>();
        [JsonProperty("items")] public List<ItemDto> Items = new List<ItemDto>();
    }

    public class KillerDto
    {
        [JsonProperty("profileId")] public string ProfileId;
        [JsonProperty("role")] public string Role;
        [JsonProperty("side")] public string Side;
        [JsonProperty("name")] public string Name;
        [JsonProperty("alive")] public bool Alive;
        [JsonProperty("healthFraction")] public double HealthFraction = 1;
        [JsonProperty("freeCells")] public int FreeCells;
        [JsonProperty("distanceToBody")] public double DistanceToBody;
        [JsonProperty("slots")] public Dictionary<string, string> Slots = new Dictionary<string, string>();
        [JsonProperty("slotContents")] public Dictionary<string, List<string>> SlotContents = new Dictionary<string, List<string>>();
    }

    public class HolderDto
    {
        [JsonProperty("index")] public int Index;
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("containerTpl")] public string ContainerTpl;
        [JsonProperty("visibility")] public double Visibility = 1;
        [JsonProperty("inFoliage")] public bool InFoliage;
        [JsonProperty("indoors")] public bool Indoors;
        [JsonProperty("nearbyContainers")] public int NearbyContainers;
        [JsonProperty("nearbyLooseLoot")] public int NearbyLooseLoot;
        [JsonProperty("distToExtract")] public double DistToExtract = 9999;
        [JsonProperty("playersWithin50")] public int PlayersWithin50;
        [JsonProperty("distToBody")] public double DistToBody = 9999;
    }

    public class ItemDto
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("tpl")] public string Tpl;
        [JsonProperty("parentId")] public string ParentId;
        [JsonProperty("holder")] public int Holder;
        [JsonProperty("equipSlot")] public string EquipSlot;
        [JsonProperty("width")] public int Width = 1;
        [JsonProperty("height")] public int Height = 1;
        [JsonProperty("killerFits")] public bool KillerFits;
        [JsonProperty("insured")] public bool Insured;
        [JsonProperty("contentTpls")] public List<string> ContentTpls = new List<string>();
    }
}
