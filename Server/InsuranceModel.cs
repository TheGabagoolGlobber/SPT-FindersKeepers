namespace FindersKeepers;

/// <summary>Item lookups the model needs from the server database. Kept as an interface so the model can be tested on its own.</summary>
public interface IItemFacts
{
    double Price(string tpl);
    string Name(string tpl);
    bool IsBackpack(string tpl);
    bool IsArmorOrRig(string tpl);
    bool IsHeadwear(string tpl);
    bool IsWeapon(string tpl);
}

/// <summary>One item in the snapshot, linked into its tree, with the numbers the model uses.</summary>
public sealed class ItemNode
{
    public required SnapshotItem Raw { get; init; }
    public required HolderInfo Holder { get; init; }
    public string Id => Raw.Id;
    public string Name { get; set; } = "";
    public ItemNode? Parent { get; set; }
    public List<ItemNode> Children { get; } = [];
    public double Value { get; set; }
    public int Cells => Math.Max(1, Raw.Width * Raw.Height);
    public bool IsBackpack { get; set; }
    public bool IsArmorOrRig { get; set; }
    public bool IsHeadwear { get; set; }
    public bool IsWeapon { get; set; }
    public double Desire { get; set; }

    /// <summary>Gear people wear rather than stow: anything in an equipment slot, any backpack, or loose armor/helmets/guns.</summary>
    public bool IsSlotLike => Raw.EquipSlot != null || IsBackpack || (Parent == null && (IsArmorOrRig || IsHeadwear || IsWeapon));

    public IEnumerable<ItemNode> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
        foreach (var d in child.SelfAndDescendants())
        {
            yield return d;
        }
    }

    public bool IsInside(HashSet<string> ids)
    {
        for (var n = this; n != null; n = n.Parent)
        {
            if (ids.Contains(n.Id))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Final verdict for one insured item.</summary>
public sealed class ItemVerdict
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public double LossChance { get; set; }
    public double StripChance { get; set; }
    public bool Lost { get; set; }
    public bool Strip { get; set; }
    public List<string> Reasons { get; } = [];
}

/// <summary>
/// Plays out "the rest of the raid" for your lost gear, many times over:
///  1. Your killer may walk over and loot you. They swap into gear that beats theirs, stow what fits their
///     free space (best value per cell first), and may strip a gun they leave. Then they must survive to extract.
///  2. Every spot holding your items (body, ground, container) may be found later by someone else, depending on
///     traffic around it, how visible it is and how long the raid still runs. They loot the same way, with a
///     typical looter's free space, and must also extract.
/// Outcomes are correlated (a taken backpack takes its contents; a killer who dies loses everything they took).
/// Averaging the runs gives each item's loss chance; floors/caps from config keep insurance a real risk.
/// </summary>
public sealed class InsuranceModel
{
    private readonly ModConfig _cfg;
    private readonly DeathSnapshot _snap;
    private readonly List<ItemNode> _nodes = [];
    private readonly Dictionary<string, ItemNode> _byId = [];
    private readonly Dictionary<int, HolderInfo> _holders = [];
    private readonly Dictionary<int, double> _foundChance = [];
    private readonly Dictionary<string, double> _killerSlotValue = [];

    private readonly string _killerGroup = "none";
    private readonly double _killerLootChance;
    private readonly double _killerExtractChance;

    public InsuranceModel(ModConfig cfg, DeathSnapshot snap, IItemFacts facts)
    {
        _cfg = cfg;
        _snap = snap;

        foreach (var h in snap.Holders)
        {
            _holders[h.Index] = h;
        }

        foreach (var raw in snap.Items)
        {
            if (_byId.ContainsKey(raw.Id) || !_holders.TryGetValue(raw.Holder, out var holder))
            {
                continue;
            }

            var value = facts.Price(raw.Tpl) + raw.ContentTpls.Sum(facts.Price);
            var node = new ItemNode
            {
                Raw = raw,
                Holder = holder,
                Name = facts.Name(raw.Tpl),
                Value = value,
                IsBackpack = facts.IsBackpack(raw.Tpl),
                IsArmorOrRig = facts.IsArmorOrRig(raw.Tpl),
                IsHeadwear = facts.IsHeadwear(raw.Tpl),
                IsWeapon = facts.IsWeapon(raw.Tpl),
            };
            node.Desire = Desire(node.Value, node.Cells);
            _nodes.Add(node);
            _byId[raw.Id] = node;
        }

        foreach (var node in _nodes)
        {
            if (node.Raw.ParentId != null && _byId.TryGetValue(node.Raw.ParentId, out var parent) && parent != node)
            {
                node.Parent = parent;
                parent.Children.Add(node);
            }
        }

        foreach (var h in _holders.Values)
        {
            _foundChance[h.Index] = FoundLaterChance(h);
        }

        var killer = snap.Killer;
        if (killer is not null)
        {
            _killerGroup = KillerGroup(killer.Role, killer.Side);
            var role = cfg.Killer.Roles.TryGetValue(_killerGroup, out var r) ? r : cfg.Killer.Roles.GetValueOrDefault("other") ?? new RoleConfig();
            _killerLootChance = killer.Alive ? role.LootChance : 0;
            if (killer.DistanceToBody > cfg.Killer.FarDistance)
            {
                _killerLootChance *= cfg.Killer.FarLootMultiplier;
            }

            var health = Math.Clamp(killer.HealthFraction, 0, 1);
            var zero = cfg.Killer.ExtractAtZeroHealthFactor;
            _killerExtractChance = role.ExtractChance * (zero + (1 - zero) * health);

            foreach (var (slot, tpl) in killer.Slots)
            {
                var contents = killer.SlotContents.TryGetValue(slot, out var c) ? c : [];
                _killerSlotValue[slot] = facts.Price(tpl) + contents.Sum(facts.Price);
            }
        }
    }

    public string KillerGroupName => _killerGroup;
    public double KillerLootChance => _killerLootChance;
    public double KillerExtractChance => _killerExtractChance;
    public IReadOnlyDictionary<int, double> FoundLaterChances => _foundChance;
    public bool HasItem(string id) => _byId.ContainsKey(id);

    /// <summary>Runs the simulation, then decides each requested item once (with floors/caps) and explains why.</summary>
    public Dictionary<string, ItemVerdict> Decide(IEnumerable<string> insuredIds, Random rng)
    {
        var ids = insuredIds.Where(_byId.ContainsKey).Distinct().ToList();
        var lostCount = ids.ToDictionary(id => id, _ => 0);
        var stripCount = ids.ToDictionary(id => id, _ => 0);
        var runs = Math.Max(50, _cfg.SimulationRuns);

        for (var i = 0; i < runs; i++)
        {
            var (lost, stripped) = RunOnce(rng);
            foreach (var id in ids)
            {
                if (lost.Contains(id))
                {
                    lostCount[id]++;
                }
                else if (stripped.Contains(id))
                {
                    stripCount[id]++;
                }
            }
        }

        // The real outcome is one more run, so items stay correlated (a bag and its contents go together).
        var (finalLost, finalStripped) = RunOnce(rng);

        var result = new Dictionary<string, ItemVerdict>();
        foreach (var id in ids)
        {
            var node = _byId[id];
            var p = lostCount[id] / (double)runs;
            var keptRuns = runs - lostCount[id];
            var verdict = new ItemVerdict
            {
                Id = id,
                Name = node.Name,
                StripChance = keptRuns > 0 ? stripCount[id] / (double)keptRuns : 0,
                Lost = finalLost.Contains(id),
                Strip = finalStripped.Contains(id),
            };

            var onBody = node.Holder.Kind is "OwnBody" or "Corpse";
            var floor = (onBody ? _cfg.MinLossPercentOnBody : _cfg.MinLossPercentHidden) / 100.0;
            var cap = _cfg.MaxLossPercent / 100.0;
            var final = Math.Clamp(p, floor, Math.Max(floor, cap));

            // Nudge the correlated outcome so its odds match the clamped chance exactly.
            if (final > p && !verdict.Lost && rng.NextDouble() < (final - p) / (1 - p))
            {
                verdict.Lost = true;
            }
            else if (final < p && verdict.Lost && rng.NextDouble() < (p - final) / p)
            {
                verdict.Lost = false;
            }

            verdict.LossChance = final;
            Explain(node, verdict, p, floor, cap);
            result[id] = verdict;
        }

        return result;
    }

    private (HashSet<string> lost, HashSet<string> stripped) RunOnce(Random rng)
    {
        var gone = new HashSet<string>();
        var lost = new HashSet<string>();
        var stripped = new HashSet<string>();

        // 1. The killer.
        var killer = _snap.Killer;
        if (killer is not null && rng.NextDouble() < _killerLootChance)
        {
            var taken = new List<ItemNode>();
            var free = killer.FreeCells;
            var reachable = _nodes.Where(KillerCanReach).ToList();

            foreach (var node in reachable.Where(n => n.IsSlotLike).OrderByDescending(n => n.Value))
            {
                if (node.IsInside(gone))
                {
                    continue;
                }

                var (chance, usesBagSpace) = KillerSlotChance(node, free);
                if (rng.NextDouble() < chance)
                {
                    Take(node, gone, taken);
                    if (usesBagSpace)
                    {
                        free -= node.Cells;
                    }
                }
            }

            foreach (var node in reachable.Where(n => !n.IsSlotLike).OrderByDescending(n => n.Value / n.Cells))
            {
                if (node.IsInside(gone) || !node.Raw.KillerFits || node.Cells > free)
                {
                    continue;
                }

                if (rng.NextDouble() < Math.Min(1, node.Desire * _cfg.Killer.Greed))
                {
                    Take(node, gone, taken);
                    free -= node.Cells;
                }
            }

            foreach (var gun in reachable.Where(n => n.IsWeapon && !n.IsInside(gone)))
            {
                if (rng.NextDouble() < _cfg.Killer.StripLeftWeaponChance)
                {
                    stripped.Add(gun.Id);
                }
            }

            if (rng.NextDouble() < _killerExtractChance)
            {
                lost.UnionWith(taken.Select(t => t.Id));
            }
        }

        // 2. Someone else finds each spot later in the raid.
        var later = _cfg.LaterLooters;
        foreach (var holder in _holders.Values)
        {
            if (rng.NextDouble() >= _foundChance[holder.Index])
            {
                continue;
            }

            var taken = new List<ItemNode>();
            var free = later.FreeCells;
            var here = _nodes.Where(n => n.Holder.Index == holder.Index && !n.IsInside(gone)).ToList();

            foreach (var node in here.Where(n => n.IsSlotLike).OrderByDescending(n => n.Value))
            {
                if (node.IsInside(gone))
                {
                    continue;
                }

                double chance;
                var usesBagSpace = false;
                if (node.IsBackpack)
                {
                    chance = later.SwapBackpackChance * (0.4 + 0.6 * node.Desire);
                }
                else if (node.IsWeapon)
                {
                    chance = later.TakeWeaponChance * node.Desire;
                }
                else if (node.Cells <= free)
                {
                    chance = node.Desire;
                    usesBagSpace = true;
                }
                else
                {
                    chance = later.SwapArmorOrRigChance * node.Desire;
                }

                if (rng.NextDouble() < chance)
                {
                    Take(node, gone, taken);
                    if (usesBagSpace)
                    {
                        free -= node.Cells;
                    }
                }
                else if (node.IsWeapon && rng.NextDouble() < later.StripLeftWeaponChance)
                {
                    stripped.Add(node.Id);
                }
            }

            foreach (var node in here.Where(n => !n.IsSlotLike).OrderByDescending(n => n.Value / n.Cells))
            {
                if (node.IsInside(gone) || node.Cells > free)
                {
                    continue;
                }

                if (rng.NextDouble() < node.Desire)
                {
                    Take(node, gone, taken);
                    free -= node.Cells;
                }
            }

            if (rng.NextDouble() < later.ExtractChance)
            {
                lost.UnionWith(taken.Select(t => t.Id));
            }
        }

        // Anything inside a lost container is lost with it.
        foreach (var id in lost.ToList())
        {
            lost.UnionWith(_byId[id].SelfAndDescendants().Select(d => d.Id));
        }

        return (lost, stripped);
    }

    private static void Take(ItemNode node, HashSet<string> gone, List<ItemNode> taken)
    {
        taken.Add(node);
        foreach (var d in node.SelfAndDescendants())
        {
            gone.Add(d.Id);
        }
    }

    private bool KillerCanReach(ItemNode node)
    {
        return node.Holder.Kind switch
        {
            "OwnBody" => true,
            "Corpse" or "Ground" => node.Holder.DistToBody <= _cfg.Killer.ReachAroundBody && node.Holder.Visibility >= 0.2,
            _ => false,
        };
    }

    /// <summary>Chance the killer takes a piece of gear, and whether it goes into their bags (uses space).</summary>
    private (double chance, bool usesBagSpace) KillerSlotChance(ItemNode node, int free)
    {
        var k = _cfg.Killer;
        var slot = ComparableSlot(node);
        double theirs;
        bool slotEmpty;

        if (slot is "FirstPrimaryWeapon" or "SecondPrimaryWeapon")
        {
            var first = _killerSlotValue.GetValueOrDefault("FirstPrimaryWeapon");
            var second = _killerSlotValue.GetValueOrDefault("SecondPrimaryWeapon");
            slotEmpty = !_killerSlotValue.ContainsKey("FirstPrimaryWeapon") || !_killerSlotValue.ContainsKey("SecondPrimaryWeapon");
            theirs = Math.Max(first, second);
        }
        else if (slot != null)
        {
            slotEmpty = !_killerSlotValue.TryGetValue(slot, out theirs);
        }
        else
        {
            slotEmpty = false;
            theirs = double.MaxValue;
        }

        if (slotEmpty)
        {
            return (k.SwapIntoEmptySlot * (0.4 + 0.6 * node.Desire), false);
        }

        if (theirs > 0 && node.Value >= theirs * k.UpgradeValueRatio)
        {
            return (k.SwapWhenUpgrade, false);
        }

        if (!node.IsBackpack && node.Raw.KillerFits && node.Cells <= free)
        {
            return (Math.Min(1, node.Desire * k.Greed), true);
        }

        return (k.SwapWhenNotUpgrade, false);
    }

    private static string? ComparableSlot(ItemNode node)
    {
        if (node.Raw.EquipSlot != null)
        {
            return node.Raw.EquipSlot;
        }

        if (node.IsBackpack)
        {
            return "Backpack";
        }

        if (node.IsHeadwear)
        {
            return "Headwear";
        }

        if (node.IsWeapon)
        {
            return "FirstPrimaryWeapon";
        }

        return node.IsArmorOrRig ? "ArmorVest" : null;
    }

    private double Desire(double value, int cells)
    {
        var d = _cfg.Desire;
        var perCell = value / Math.Max(1, cells);
        var byCell = Scale(perCell, d.MinValuePerCell, d.MaxValuePerCell);
        var byTotal = Scale(value, d.MinTotalValue, d.MaxTotalValue);
        var desire = Math.Max(byCell, 0.9 * byTotal);
        return d.MinDesire + (1 - d.MinDesire) * desire;
    }

    private static double Scale(double v, double min, double max)
    {
        if (v <= min || min <= 0)
        {
            return v <= min ? 0 : 1;
        }

        return Math.Clamp(Math.Log(v / min) / Math.Log(max / min), 0, 1);
    }

    private double FoundLaterChance(HolderInfo h)
    {
        var l = _cfg.LaterLooters;
        var minutes = Math.Clamp(_snap.RaidSecondsLeft / 60.0, 0, l.MaxMinutesConsidered);
        if (minutes <= 0)
        {
            return 0;
        }

        var map = _cfg.MapTraffic.TryGetValue(_snap.Map ?? "", out var m) ? m : 1.0;
        var traffic =
            map
            * (
                1
                + l.PerNearbyContainer * Math.Min(h.NearbyContainers, 15)
                + l.PerNearbyLooseLoot * Math.Min(h.NearbyLooseLoot, 30)
                + l.ExtractBonus * Math.Exp(-h.DistToExtract / Math.Max(1, l.ExtractFadeMetres))
                + l.PerNearbyPlayer * Math.Min(h.PlayersWithin50, 6)
            );
        var alive = Math.Clamp((_snap.AlivePmcs + 0.5 * _snap.AliveScavs) / Math.Max(1, l.ReferenceAlivePlayers), 0.2, 1.5);

        double exposure;
        if (h.Kind == "Container")
        {
            exposure = ContainerRate(h.ContainerTpl);
        }
        else
        {
            var vis = l.MinVisibility + (1 - l.MinVisibility) * Math.Clamp(h.Visibility, 0, 1);
            if (h.InFoliage)
            {
                vis *= l.FoliageMultiplier;
            }

            if (h.Indoors)
            {
                vis = Math.Min(1, vis * l.IndoorsMultiplier);
            }

            exposure = (h.Kind is "OwnBody" or "Corpse" ? l.BodyExposure : l.GroundExposure) * vis;
        }

        var rate = l.BaseDiscoveryPerMinute * traffic * alive * exposure;
        return 1 - Math.Exp(-rate * minutes);
    }

    /// <summary>Container search rate; the loader fills ContainerNames (template id -> English name).</summary>
    public static Dictionary<string, string> ContainerNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private double ContainerRate(string? tpl)
    {
        var rates = _cfg.ContainerSearchRates;
        if (tpl != null && ContainerNames.TryGetValue(tpl, out var name) && rates.TryGetValue(name, out var rate))
        {
            return rate;
        }

        return rates.GetValueOrDefault("default", 0.8);
    }

    public static string KillerGroup(string? role, string? side)
    {
        role ??= "";
        if (role.Equals("pmcBot", StringComparison.OrdinalIgnoreCase))
        {
            return "raider";
        }

        if (role.StartsWith("pmc", StringComparison.OrdinalIgnoreCase))
        {
            return "pmc";
        }

        if (role.Equals("exUsec", StringComparison.OrdinalIgnoreCase))
        {
            return "rogue";
        }

        if (role.StartsWith("boss", StringComparison.OrdinalIgnoreCase))
        {
            return "boss";
        }

        if (role.StartsWith("follower", StringComparison.OrdinalIgnoreCase))
        {
            return "follower";
        }

        if (role.StartsWith("sectant", StringComparison.OrdinalIgnoreCase))
        {
            return "cultist";
        }

        if (role is "assault" or "marksman" or "cursedAssault" or "crazyAssaultEvent" or "assaultGroup")
        {
            return "scav";
        }

        // A non-bot killer (Fika player) or unknown role: judge by side.
        if (side is "Usec" or "Bear")
        {
            return "pmc";
        }

        return side == "Savage" ? "scav" : "other";
    }

    private void Explain(ItemNode node, ItemVerdict v, double simulated, double floor, double cap)
    {
        var h = node.Holder;
        switch (h.Kind)
        {
            case "OwnBody":
                v.Reasons.Add(node.Raw.EquipSlot != null ? $"worn ({node.Raw.EquipSlot})" : "on your body");
                break;
            case "Corpse":
                v.Reasons.Add("on another body");
                break;
            case "Container":
                var cname = h.ContainerTpl != null && ContainerNames.TryGetValue(h.ContainerTpl, out var n) ? n : "container";
                v.Reasons.Add($"stashed in {cname} (search rate {ContainerRate(h.ContainerTpl):P0})");
                break;
            default:
                v.Reasons.Add($"on the ground {h.DistToBody:0}m from body, visible {h.Visibility:P0}{(h.InFoliage ? ", in a bush" : "")}");
                break;
        }

        if (_snap.Killer is not null && KillerCanReach(node))
        {
            var fit = node.IsSlotLike ? SlotVerdict(node) : node.Raw.KillerFits ? "fits killer's bags" : "doesn't fit killer's bags";
            v.Reasons.Add($"killer {_killerGroup} (loots {_killerLootChance:P0}, gets out {_killerExtractChance:P0}), {fit}");
        }
        else if (_snap.Killer is null && h.Kind == "OwnBody")
        {
            v.Reasons.Add("no killer to loot you");
        }

        v.Reasons.Add($"value {node.Value / 1000:0}k / {node.Cells} cells (want {node.Desire:P0})");
        v.Reasons.Add($"found later {_foundChance.GetValueOrDefault(h.Index):P0}");
        if (simulated < floor)
        {
            v.Reasons.Add($"min risk {floor:P0} applied");
        }
        else if (simulated > cap)
        {
            v.Reasons.Add($"capped at {cap:P0}");
        }
    }

    private string SlotVerdict(ItemNode node)
    {
        var slot = ComparableSlot(node);
        if (slot == null)
        {
            return "gear";
        }

        if (slot is "FirstPrimaryWeapon" or "SecondPrimaryWeapon")
        {
            if (!_killerSlotValue.ContainsKey("FirstPrimaryWeapon") || !_killerSlotValue.ContainsKey("SecondPrimaryWeapon"))
            {
                return "killer has a free weapon slot";
            }

            var best = Math.Max(_killerSlotValue["FirstPrimaryWeapon"], _killerSlotValue["SecondPrimaryWeapon"]);
            return node.Value >= best * _cfg.Killer.UpgradeValueRatio ? "better than killer's guns" : "killer's guns are as good";
        }

        if (!_killerSlotValue.TryGetValue(slot, out var theirs))
        {
            return $"killer has no {slot}";
        }

        if (node.Value >= theirs * _cfg.Killer.UpgradeValueRatio)
        {
            return $"upgrade over killer's {slot}";
        }

        return node.IsBackpack ? "killer keeps own backpack, can't stow another" : node.Raw.KillerFits ? "killer has as good, could stow it" : "killer has as good, no room";
    }
}
