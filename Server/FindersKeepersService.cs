using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Ragfair;
using Insurance = SPTarkov.Server.Core.Models.Eft.Profile.Insurance;

namespace FindersKeepers;

/// <summary>A decision made at raid end, applied when the trader processes the insurance package.</summary>
public record StoredDecision
{
    [JsonPropertyName("lost")] public bool Lost { get; set; }
    [JsonPropertyName("strip")] public bool Strip { get; set; }
    [JsonPropertyName("lossChance")] public double LossChance { get; set; }
    [JsonPropertyName("createdUtc")] public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Holds the client's death snapshot until the raid-end request arrives, decides every lost insured item
/// right then (so the reasoning can be shown after the raid), stores the decisions on disk, and applies them
/// when the insurance package is processed. Replaces SPT's (and SVM's) flat trader return percentages.
/// </summary>
[Injectable(InjectionType.Singleton)]
public class FindersKeepersService(
    ISptLogger<FindersKeepersService> logger,
    ItemHelper itemHelper,
    RagfairPriceService ragfairPriceService,
    LocaleTable localeTable,
    InsuranceConfig insuranceConfig
) : IItemFacts
{
    public static FindersKeepersService? Instance { get; private set; }

    private const string Tag = "[FindersKeepers]";
    private readonly ConcurrentDictionary<string, (DeathSnapshot snap, DateTime at)> _pending = new();
    private readonly Dictionary<string, StoredDecision> _decisions = [];
    private readonly object _lock = new();
    private readonly Random _rng = new();
    private Dictionary<string, string>? _english;

    public ModConfig Config { get; private set; } = new();
    private string _decisionsPath = "";

    public void Initialise(ModConfig config, string modFolder)
    {
        Config = config;
        var dataDir = System.IO.Path.Combine(modFolder, "data");
        Directory.CreateDirectory(dataDir);
        _decisionsPath = System.IO.Path.Combine(dataDir, "decisions.json");
        LoadDecisions();
        ForceSimulation();
        BuildContainerNames();
        Instance = this;
    }

    /// <summary>SPT only runs the "items get taken" step when this is on; SVM can switch it off.</summary>
    public void ForceSimulation()
    {
        insuranceConfig.SimulateItemsBeingTaken = true;
    }

    // ---------- raid end ----------

    public void StoreSnapshot(string sessionId, DeathSnapshot snapshot)
    {
        _pending[sessionId] = (snapshot, DateTime.UtcNow);
        logger.Debug($"{Tag} Snapshot received: {snapshot.Items.Count} items in {snapshot.Holders.Count} places, killer {snapshot.Killer?.Role ?? "none"}");
    }

    public void OnRaidEnded(string sessionId, EndLocalRaidRequestData request, string locationName)
    {
        ForceSimulation();
        var lostItems = request.LostInsuredItems?.ToList() ?? [];
        _pending.TryRemove(sessionId, out var pending);

        if (lostItems.Count == 0)
        {
            return;
        }

        var fresh = pending.snap is not null && (DateTime.UtcNow - pending.at).TotalSeconds <= Config.SnapshotMaxAgeSeconds;
        if (!fresh)
        {
            logger.Warning(
                $"{Tag} No death snapshot from the game for this raid ({lostItems.Count} insured items lost). "
                    + $"Using the fallback {Config.FallbackLossPercent}% loss chance. Is FindersKeepers.Client.dll in BepInEx/plugins?"
            );
            return;
        }

        var snap = pending.snap!;
        snap.Map ??= locationName;
        snap.ExitStatus ??= request.Results?.Result?.ToString();
        var model = new InsuranceModel(Config, snap, this);
        var ids = lostItems.Select(i => i.Id.ToString()).ToList();
        var verdicts = model.Decide(ids, _rng);

        lock (_lock)
        {
            foreach (var v in verdicts.Values)
            {
                _decisions[v.Id] = new StoredDecision
                {
                    Lost = v.Lost,
                    Strip = v.Strip,
                    LossChance = v.LossChance,
                    CreatedUtc = DateTime.UtcNow,
                };
            }

            SaveDecisions();
        }

        var unknown = ids.Count(id => !verdicts.ContainsKey(id));
        if (snap.LogReasoning || Config.AlwaysLogReasoning)
        {
            LogReasoning(snap, model, verdicts.Values, unknown, locationName);
        }
        else
        {
            logger.Info($"{Tag} Insurance outcome decided for {verdicts.Count} items. Turn on 'Show reasoning' in F12 to see why.");
        }
    }

    private void LogReasoning(DeathSnapshot snap, InsuranceModel model, IEnumerable<ItemVerdict> verdicts, int unknown, string location)
    {
        var killer = snap.Killer is null
            ? "no killer"
            : $"killer {snap.Killer.Name} ({snap.Killer.Role} -> {model.KillerGroupName}, {(snap.Killer.Alive ? "alive" : "dead")}, "
                + $"{snap.Killer.HealthFraction:P0} hp, {snap.Killer.FreeCells} free cells, {snap.Killer.DistanceToBody:0}m away)";
        logger.Info(
            $"{Tag} ===== {location} | {snap.ExitStatus} | {snap.RaidSecondsLeft / 60:0} min left | {snap.AlivePmcs} PMCs / {snap.AliveScavs} scavs alive | {killer}"
        );

        foreach (var v in verdicts.OrderByDescending(v => v.LossChance))
        {
            var outcome = v.Lost ? "LOST" : v.Strip ? "returns, stripped" : "returns";
            var line = $"{Tag} {v.Name}: {v.LossChance:P0} loss -> {outcome} | {string.Join("; ", v.Reasons)}";
            if (v.Lost)
            {
                logger.Warning(line);
            }
            else
            {
                logger.Success(line);
            }
        }

        if (unknown > 0)
        {
            logger.Info($"{Tag} {unknown} item(s) were not in the snapshot and use the fallback {Config.FallbackLossPercent}%.");
        }
    }

    // ---------- insurance processing (trader return time) ----------

    /// <summary>Replaces SPT's per-item trader roll. Returns false if the mod is disabled (vanilla runs instead).</summary>
    public bool ApplyRegularItems(Insurance insured, HashSet<MongoId> toDelete, Dictionary<MongoId, List<Item>> parentAttachmentsMap)
    {
        if (!Config.Enabled || insured.Items is null)
        {
            return false;
        }

        foreach (var item in insured.Items)
        {
            if (itemHelper.IsAttachmentAttached(item) || toDelete.Contains(item.Id))
            {
                continue;
            }

            if (!IsLost(item.Id.ToString()))
            {
                continue;
            }

            if (parentAttachmentsMap.ContainsKey(item.Id))
            {
                foreach (var part in insured.Items.GetItemWithChildren(item.Id, true))
                {
                    toDelete.Add(part.Id);
                }

                parentAttachmentsMap.Remove(item.Id);
            }
            else
            {
                toDelete.Add(item.Id);
            }
        }

        return true;
    }

    /// <summary>Replaces SPT's attachment stripping: only guns someone actually got their hands on get stripped.</summary>
    public bool ApplyAttachments(
        Dictionary<MongoId, List<Item>> mainParentToAttachmentsMap,
        Dictionary<MongoId, Item> itemsMap,
        HashSet<MongoId> toDelete
    )
    {
        if (!Config.Enabled)
        {
            return false;
        }

        var cfg = Config.Attachments;
        foreach (var (parentId, attachments) in mainParentToAttachmentsMap)
        {
            if (toDelete.Contains(parentId) || !ShouldStrip(parentId.ToString()))
            {
                continue;
            }

            var valuable = attachments
                .Select(a => (item: a, price: Price(a.Template.ToString())))
                .Where(a => a.price >= cfg.MinRoublePriceToBeTaken)
                .OrderByDescending(a => a.price);

            foreach (var (attachment, _) in valuable)
            {
                if (toDelete.Contains(attachment.Id) || _rng.NextDouble() >= cfg.StripChance)
                {
                    continue;
                }

                // Taking a mount takes what's on it.
                foreach (var part in itemsMap.Values.GetItemWithChildren(attachment.Id))
                {
                    toDelete.Add(part.Id);
                }
            }
        }

        return true;
    }

    /// <summary>Call after a package is processed so used decisions don't pile up.</summary>
    public void Forget(IEnumerable<Item> items)
    {
        lock (_lock)
        {
            var changed = false;
            foreach (var item in items)
            {
                changed |= _decisions.Remove(item.Id.ToString());
            }

            if (changed)
            {
                SaveDecisions();
            }
        }
    }

    private bool IsLost(string id)
    {
        lock (_lock)
        {
            if (_decisions.TryGetValue(id, out var d))
            {
                return d.Lost;
            }
        }

        return _rng.NextDouble() * 100 < Config.FallbackLossPercent;
    }

    private bool ShouldStrip(string id)
    {
        lock (_lock)
        {
            if (_decisions.TryGetValue(id, out var d))
            {
                return d.Strip;
            }
        }

        // No snapshot: someone stripped it about half as often as items get lost.
        return _rng.NextDouble() * 100 < Config.FallbackLossPercent / 2;
    }

    // ---------- persistence ----------

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private void LoadDecisions()
    {
        try
        {
            if (!File.Exists(_decisionsPath))
            {
                return;
            }

            var loaded = JsonSerializer.Deserialize<Dictionary<string, StoredDecision>>(File.ReadAllText(_decisionsPath));
            if (loaded is null)
            {
                return;
            }

            var cutoff = DateTime.UtcNow.AddDays(-Config.DecisionMaxAgeDays);
            foreach (var (id, d) in loaded.Where(kv => kv.Value.CreatedUtc >= cutoff))
            {
                _decisions[id] = d;
            }
        }
        catch (Exception ex)
        {
            logger.Warning($"{Tag} Could not read data/decisions.json ({ex.Message}); pending insurance will use the fallback chance.");
        }
    }

    private void SaveDecisions()
    {
        try
        {
            File.WriteAllText(_decisionsPath, JsonSerializer.Serialize(_decisions, JsonOptions));
        }
        catch (Exception ex)
        {
            logger.Warning($"{Tag} Could not save data/decisions.json: {ex.Message}");
        }
    }

    // ---------- item facts ----------

    private void BuildContainerNames()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (tpl, name) in English())
        {
            if (tpl.EndsWith(" Name", StringComparison.Ordinal))
            {
                names[tpl[..^5]] = name;
            }
        }

        InsuranceModel.ContainerNames = names;
    }

    private Dictionary<string, string> English()
    {
        if (_english is not null)
        {
            return _english;
        }

        try
        {
            _english = localeTable.Global.TryGetValue("en", out var lazy) && lazy.Value is { } dict
                ? new Dictionary<string, string>(dict, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>();
        }
        catch
        {
            _english = new Dictionary<string, string>();
        }

        return _english;
    }

    public double Price(string tpl)
    {
        try
        {
            var id = new MongoId(tpl);
            return ragfairPriceService.GetDynamicItemPrice(id, Money.ROUBLES) ?? itemHelper.GetItemPrice(id) ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    public string Name(string tpl)
    {
        return English().TryGetValue($"{tpl} Name", out var n) && n.Length > 0 ? n : tpl;
    }

    public bool IsBackpack(string tpl) => Is(tpl, BaseClasses.BACKPACK);

    public bool IsArmorOrRig(string tpl) => Is(tpl, BaseClasses.ARMOR) || Is(tpl, BaseClasses.VEST);

    public bool IsHeadwear(string tpl) => Is(tpl, BaseClasses.HEADWEAR);

    public bool IsWeapon(string tpl) => Is(tpl, BaseClasses.WEAPON);

    private bool Is(string tpl, MongoId baseClass)
    {
        try
        {
            return itemHelper.IsOfBaseclass(new MongoId(tpl), baseClass);
        }
        catch
        {
            return false;
        }
    }
}
