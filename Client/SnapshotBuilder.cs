using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using CommonAssets.Scripts.Game;
using JsonType;
using UnityEngine;

namespace FindersKeepers.Client
{
    /// <summary>
    /// Reads the raid at the moment it ends: the killer (type, health, what they wear, free bag space), and every
    /// place your insured gear is left in (your body, other bodies, the ground, raid containers), with how
    /// exposed that place is. Reports facts only; the server mod decides what they mean.
    /// </summary>
    internal static class SnapshotBuilder
    {
        private const float NearbyRadius = 30f;
        private static readonly EquipmentSlot[] KillerSlots =
        {
            EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster, EquipmentSlot.Backpack,
            EquipmentSlot.TacticalVest, EquipmentSlot.ArmorVest, EquipmentSlot.Headwear, EquipmentSlot.Eyewear,
            EquipmentSlot.FaceCover, EquipmentSlot.Earpiece, EquipmentSlot.ArmBand,
        };
        private static readonly EquipmentSlot[] BagSlots = { EquipmentSlot.Backpack, EquipmentSlot.TacticalVest, EquipmentSlot.Pockets };

        public static SnapshotDto Build(BaseLocalGame<EftGamePlayerOwner> game, ExitStatus exitStatus)
        {
            var world = Singleton<GameWorld>.Instance;
            var me = world?.MainPlayer;
            if (world == null || me == null || game?.Profile == null)
            {
                return null;
            }

            var insuredIds = new HashSet<string>((game.Profile.InsuredItems ?? Array.Empty<InsuredProfileItems>()).Select(i => i.ItemId));
            if (insuredIds.Count == 0)
            {
                return null;
            }

            var snap = new SnapshotDto
            {
                LogReasoning = Plugin.ShowReasoning.Value,
                Map = world.LocationId,
                ExitStatus = exitStatus.ToString(),
                RaidSecondsLeft = RaidSecondsLeft(game),
            };

            foreach (var p in world.AllAlivePlayersList)
            {
                if (p == null || p == me || p.HealthController == null || !p.HealthController.IsAlive)
                {
                    continue;
                }

                if (p.Side == EPlayerSide.Savage)
                {
                    snap.AliveScavs++;
                }
                else
                {
                    snap.AlivePmcs++;
                }
            }

            // My body (only if I died).
            Corpse myCorpse = world.LootList.OfType<Corpse>().FirstOrDefault(c => c != null && c.PlayerProfileID == me.ProfileId);
            Vector3? bodyPos = myCorpse != null ? myCorpse.transform.position : (Vector3?)null;

            // Killer.
            Player killer = null;
            var killerId = me.KillerId;
            if (!string.IsNullOrEmpty(killerId) && killerId != me.ProfileId)
            {
                killer = world.GetEverExistedPlayerByID(killerId);
            }

            List<Grid> killerGrids = null;
            if (killer != null)
            {
                snap.Killer = DescribeKiller(killer, bodyPos ?? me.Position, out killerGrids);
            }

            // Map every loot root in the world to the place it lies in.
            var holders = new Dictionary<Item, HolderDto>();
            var holderPositions = new Dictionary<HolderDto, Vector3>();
            var containers = new List<Vector3>();
            var loose = new List<Vector3>();
            foreach (var killable in world.LootList)
            {
                if (killable is LootableContainer lc && lc != null)
                {
                    containers.Add(lc.transform.position);
                }
                else if (killable is LootItem li && li != null && !(li is Corpse))
                {
                    loose.Add(li.transform.position);
                }
            }

            foreach (var killable in world.LootList)
            {
                Item root;
                string kind;
                string containerTpl = null;
                Vector3 pos;

                if (killable is Corpse corpse && corpse != null)
                {
                    root = corpse.ItemOwner?.RootItem;
                    kind = corpse == myCorpse ? "OwnBody" : "Corpse";
                    pos = corpse.transform.position;
                }
                else if (killable is LootableContainer lc && lc != null)
                {
                    root = lc.ItemOwner?.RootItem;
                    kind = "Container";
                    containerTpl = root?.StringTemplateId;
                    pos = lc.transform.position;
                }
                else if (killable is LootItem li && li != null)
                {
                    root = li.ItemOwner?.RootItem;
                    kind = "Ground";
                    pos = li.transform.position;
                }
                else
                {
                    continue;
                }

                if (root == null || holders.ContainsKey(root))
                {
                    continue;
                }

                // Only places that actually hold one of my insured items.
                var all = root.GetAllItems().ToList();
                if (!all.Any(i => insuredIds.Contains(i.Id)))
                {
                    continue;
                }

                var holder = new HolderDto { Index = snap.Holders.Count, Kind = kind, ContainerTpl = containerTpl };
                snap.Holders.Add(holder);
                holders[root] = holder;
                holderPositions[holder] = pos;

                AddItems(snap, holder, root, all, insuredIds, killerGrids, kind == "Container");
            }

            if (snap.Items.Count == 0)
            {
                return null;
            }

            // Exposure of each place.
            var extracts = ExtractPositions();
            var sightLines = Plugin.SightLines.Value;
            foreach (var kv in holderPositions)
            {
                var h = kv.Key;
                var pos = kv.Value;
                if (h.Kind != "Container")
                {
                    h.Visibility = Exposure.Visibility(pos, sightLines);
                    h.InFoliage = Exposure.InFoliage(pos);
                }

                h.Indoors = Exposure.Indoors(pos);
                h.NearbyContainers = containers.Count(c => (c - pos).sqrMagnitude <= NearbyRadius * NearbyRadius);
                h.NearbyLooseLoot = loose.Count(c => (c - pos).sqrMagnitude <= NearbyRadius * NearbyRadius);
                h.DistToExtract = extracts.Count > 0 ? extracts.Min(e => Vector3.Distance(e, pos)) : 9999;
                h.PlayersWithin50 = world.AllAlivePlayersList.Count(p => p != null && p != me && p.HealthController != null && p.HealthController.IsAlive && Vector3.Distance(p.Position, pos) <= 50f);
                h.DistToBody = bodyPos.HasValue ? Vector3.Distance(bodyPos.Value, pos) : 9999;
            }

            return snap;
        }

        private static void AddItems(SnapshotDto snap, HolderDto holder, Item root, List<Item> all, HashSet<string> insuredIds, List<Grid> killerGrids, bool rootIsContainer)
        {
            // Insured items plus every container on the way to them (an uninsured backpack still carries them away).
            var wanted = new HashSet<Item>();
            foreach (var item in all.Where(i => insuredIds.Contains(i.Id)))
            {
                for (var cur = item; cur != null; cur = ParentOf(cur))
                {
                    if (cur == root && (rootIsContainer || root is InventoryEquipment))
                    {
                        break;
                    }

                    if (cur is InventoryEquipment || !wanted.Add(cur))
                    {
                        break;
                    }
                }
            }

            foreach (var item in wanted)
            {
                // Attachments of an insured gun travel with the gun; they are handled by the server's attachment step.
                if (IsAttachment(item) && wanted.Contains(ParentOf(item)))
                {
                    continue;
                }

                var parent = ParentOf(item);
                var size = item.CalculateCellSize();
                var dto = new ItemDto
                {
                    Id = item.Id,
                    Tpl = item.StringTemplateId,
                    ParentId = parent != null && wanted.Contains(parent) ? parent.Id : null,
                    Holder = holder.Index,
                    EquipSlot = EquipSlotOf(item),
                    Width = Math.Max(1, size.X),
                    Height = Math.Max(1, size.Y),
                    Insured = insuredIds.Contains(item.Id),
                    KillerFits = killerGrids != null && killerGrids.Any(g => Fits(g, item)),
                };
                AddSlotContents(item, dto.ContentTpls);
                snap.Items.Add(dto);
            }
        }

        private static KillerDto DescribeKiller(Player killer, Vector3 body, out List<Grid> grids)
        {
            grids = new List<Grid>();
            var dto = new KillerDto
            {
                ProfileId = killer.ProfileId,
                Role = killer.Profile?.Info?.Settings?.Role.ToString(),
                Side = killer.Side.ToString(),
                Name = killer.Profile?.Nickname,
                Alive = killer.HealthController != null && killer.HealthController.IsAlive,
                DistanceToBody = Vector3.Distance(killer.Position, body),
            };

            try
            {
                var hp = killer.HealthController?.GetBodyPartHealth(EBodyPart.Common);
                if (hp.HasValue && hp.Value.Maximum > 0)
                {
                    dto.HealthFraction = Mathf.Clamp01(hp.Value.Current / hp.Value.Maximum);
                }
            }
            catch
            {
                // Some AI health controllers don't track Common; keep full health.
            }

            var equipment = killer.Equipment;
            if (equipment == null)
            {
                return dto;
            }

            foreach (var slot in KillerSlots)
            {
                var item = equipment.GetSlot(slot)?.ContainedItem;
                if (item == null)
                {
                    continue;
                }

                dto.Slots[slot.ToString()] = item.StringTemplateId;
                var contents = new List<string>();
                AddSlotContents(item, contents);
                dto.SlotContents[slot.ToString()] = contents;
            }

            foreach (var slot in BagSlots)
            {
                if (equipment.GetSlot(slot)?.ContainedItem is CompoundItem bag && bag.Grids != null)
                {
                    grids.AddRange(bag.Grids);
                }
            }

            dto.FreeCells = grids.Sum(FreeCells);
            return dto;
        }

        private static int FreeCells(Grid grid)
        {
            var used = 0;
            foreach (var item in grid.Items)
            {
                var s = item.CalculateCellSize();
                used += Math.Max(1, s.X) * Math.Max(1, s.Y);
            }

            return Math.Max(0, grid.GridWidth * grid.GridHeight - used);
        }

        private static bool Fits(Grid grid, Item item)
        {
            try
            {
                return grid.FindFreeSpace(item) != null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Templates of everything mounted in an item's slots (gun attachments, armor plates), not bag contents.</summary>
        private static void AddSlotContents(Item item, List<string> into)
        {
            if (!(item is CompoundItem compound) || compound.Slots == null)
            {
                return;
            }

            foreach (var slot in compound.Slots)
            {
                var child = slot?.ContainedItem;
                if (child == null)
                {
                    continue;
                }

                into.Add(child.StringTemplateId);
                AddSlotContents(child, into);
            }
        }

        private static Item ParentOf(Item item)
        {
            return item.CurrentAddress?.Container?.ParentItem;
        }

        private static bool IsAttachment(Item item)
        {
            return item.CurrentAddress?.Container is Slot slot && !(slot.ParentItem is InventoryEquipment);
        }

        private static string EquipSlotOf(Item item)
        {
            return item.CurrentAddress?.Container is Slot slot && slot.ParentItem is InventoryEquipment ? slot.ID : null;
        }

        private static double RaidSecondsLeft(BaseLocalGame<EftGamePlayerOwner> game)
        {
            try
            {
                var timer = game.GameTimer;
                if (timer?.SessionTime == null)
                {
                    return 0;
                }

                return Math.Max(0, (timer.SessionTime.Value - timer.PastTime).TotalSeconds);
            }
            catch
            {
                return 0;
            }
        }

        private static List<Vector3> ExtractPositions()
        {
            var result = new List<Vector3>();
            try
            {
                var points = ExfiltrationController.Instance?.ExfiltrationPoints;
                if (points != null)
                {
                    result.AddRange(points.Where(p => p != null).Select(p => p.transform.position));
                }
            }
            catch
            {
                // No extract data: treat as far from extracts.
            }

            return result;
        }
    }

    /// <summary>Cheap physics checks for how easy a spot is to notice, using the same layers bot vision uses.</summary>
    internal static class Exposure
    {
        private static readonly float[] Rings = { 8f, 15f, 25f };

        /// <summary>Share of viewpoints (eye height, 8-25 m away) with a clear line of sight. Grass and bushes block it.</summary>
        public static double Visibility(Vector3 pos, int samples)
        {
            var target = pos + Vector3.up * 0.3f;
            var mask = LayersMaskController.HighPolyWithTerrainMaskAI;
            var ground = LayersMaskController.HighPolyWithTerrainMask;
            int valid = 0, visible = 0;

            for (var i = 0; i < samples; i++)
            {
                var angle = (i * 137.5f) * Mathf.Deg2Rad; // golden-angle spread
                var radius = Rings[i % Rings.Length];
                var flat = pos + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;

                if (!Physics.Raycast(flat + Vector3.up * 20f, Vector3.down, out var hit, 40f, ground))
                {
                    continue;
                }

                var eye = hit.point + Vector3.up * 1.6f;
                valid++;
                if (!Physics.Linecast(eye, target, mask))
                {
                    visible++;
                }
            }

            return valid == 0 ? 1.0 : visible / (double)valid;
        }

        public static bool InFoliage(Vector3 pos)
        {
            return Physics.CheckSphere(pos + Vector3.up * 0.4f, 0.5f, LayersMaskController.Foliage);
        }

        public static bool Indoors(Vector3 pos)
        {
            return Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.up, 25f, LayersMaskController.HighPolyCollider);
        }
    }
}
