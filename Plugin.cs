using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace FindersKeepers.Client
{
    // Keep the GUID stable: BepInEx stores settings in BepInEx/config/com.thegabagoolglobber.finderskeepers.cfg (Forge rule: same GUID as the server mod)
    [BepInPlugin("com.thegabagoolglobber.finderskeepers", "TheGabagoolGlobber-FindersKeepers", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> ShowReasoning;
        internal static ConfigEntry<int> SightLines;

        private void Awake()
        {
            Log = Logger;
            ShowReasoning = Config.Bind(
                "General",
                "Show reasoning in server console",
                true,
                "After each raid, the SPT server window lists every lost insured item with its loss chance, whether it comes back, and why. Turn off to keep insurance a surprise."
            );
            SightLines = Config.Bind(
                "Advanced",
                "Sight lines per spot",
                16,
                new ConfigDescription(
                    "How many viewpoints around your body / hidden items are checked for line of sight when the raid ends. More is more accurate, slightly slower.",
                    new AcceptableValueRange<int>(4, 48)
                )
            );

            try
            {
                new GameEndPatch().Enable();
                new LostInsuredItemsPatch().Enable();
                Logger.LogInfo("Finders Keepers client loaded");
            }
            catch (Exception ex)
            {
                Logger.LogError($"Could not hook raid end ({ex.Message}). Insurance will use the server's fallback chance.");
            }
        }
    }

    /// <summary>
    /// Step 1: the raid is ending (death, extract, MIA). Players and bots still exist here - the game deletes
    /// them a moment later, before it collects your lost items - so read the killer and the world now.
    /// </summary>
    public class GameEndPatch : ModulePatch
    {
        internal static SnapshotDto Pending;

        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BaseLocalGame<EftGamePlayerOwner>), nameof(BaseLocalGame<EftGamePlayerOwner>.GameEnd));
        }

        [PatchPrefix]
        private static void Prefix(BaseLocalGame<EftGamePlayerOwner> __instance, ExitStatus exitStatus)
        {
            Pending = null;
            try
            {
                Pending = SnapshotBuilder.Build(__instance, exitStatus);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not read the raid for insurance: {ex}");
            }
        }
    }

    /// <summary>
    /// Step 2: the game has collected every insured item left in the world and is about to tell the server the
    /// raid ended. Send the snapshot first, so the server has it when the raid-end request arrives.
    /// </summary>
    public class LostInsuredItemsPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod()
        {
            return AccessTools.Method(typeof(BaseLocalGame<EftGamePlayerOwner>), nameof(BaseLocalGame<EftGamePlayerOwner>.GetLostInsuredItems));
        }

        [PatchPostfix]
        private static void Postfix()
        {
            var snap = GameEndPatch.Pending;
            GameEndPatch.Pending = null;
            if (snap != null)
            {
                SnapshotSender.Send(snap);
            }
        }
    }
}
