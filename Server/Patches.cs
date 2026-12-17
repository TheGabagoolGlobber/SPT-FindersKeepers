using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Services.InRaid;
using Insurance = SPTarkov.Server.Core.Models.Eft.Profile.Insurance;

namespace FindersKeepers;

// Every patch body is wrapped in try/catch. If something goes wrong, SPT's own insurance logic runs instead
// of breaking the raid end or the trader mail.

internal static class Targets
{
    public const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
}

/// <summary>
/// Raid end: SPT is about to store your lost insured items. Decide each item's fate now, using the death snapshot.
/// Runs for deaths and survivals (items you dropped or stashed count too).
/// </summary>
public class RaidEndPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return typeof(LocationLifecycleService).GetMethod("HandleInsuredItemLostEvent", Targets.Any);
    }

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, PmcData preRaidPmcProfile, EndLocalRaidRequestData request, string locationName)
    {
        try
        {
            FindersKeepersService.Instance?.OnRaidEnded(sessionId.ToString(), request, locationName);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FindersKeepers] Raid-end evaluation failed, the fallback chance will be used: {ex}");
        }
    }
}

/// <summary>Trader processes the package: replace the flat "return chance" roll for whole items.</summary>
public class RegularItemsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return typeof(InsuranceController).GetMethod("ProcessRegularItems", Targets.Any);
    }

    [PatchPrefix]
    public static bool Prefix(Insurance insured, HashSet<MongoId> toDelete, Dictionary<MongoId, List<Item>> parentAttachmentsMap)
    {
        try
        {
            var handled = FindersKeepersService.Instance?.ApplyRegularItems(insured, toDelete, parentAttachmentsMap) ?? false;
            return !handled;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FindersKeepers] Item roll failed, using SPT's roll: {ex.Message}");
            toDelete.Clear();
            return true;
        }
    }
}

/// <summary>Trader processes the package: replace the price-weighted attachment stripping.</summary>
public class AttachmentsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return typeof(InsuranceController).GetMethod("ProcessAttachments", Targets.Any);
    }

    [PatchPrefix]
    public static bool Prefix(
        Dictionary<MongoId, List<Item>> mainParentToAttachmentsMap,
        Dictionary<MongoId, Item> itemsMap,
        HashSet<MongoId> toDelete
    )
    {
        try
        {
            var handled = FindersKeepersService.Instance?.ApplyAttachments(mainParentToAttachmentsMap, itemsMap, toDelete) ?? false;
            return !handled;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FindersKeepers] Attachment roll failed, using SPT's roll: {ex.Message}");
            return true;
        }
    }
}

/// <summary>After a package is processed, drop its stored decisions.</summary>
public class ForgetDecisionsPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod()
    {
        return typeof(InsuranceController).GetMethod("FindItemsToDelete", Targets.Any);
    }

    [PatchPostfix]
    public static void Postfix(Insurance insured)
    {
        try
        {
            if (insured.Items is not null)
            {
                FindersKeepersService.Instance?.Forget(insured.Items);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FindersKeepers] Could not clear used decisions: {ex.Message}");
        }
    }
}
