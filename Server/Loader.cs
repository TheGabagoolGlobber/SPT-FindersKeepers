using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;

namespace FindersKeepers;

/// <summary>Server start: read config.json, set up the service, turn on the patches.</summary>
[Injectable(TypePriority = OnLoadOrder.PostLoad + 5)]
public class FindersKeepersLoader(
    ISptLogger<FindersKeepersLoader> logger,
    ModHelper modHelper,
    FindersKeepersService service
) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var modFolder = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        ModConfig config;
        try
        {
            config = modHelper.GetJsonDataFromFile<ModConfig>(modFolder, "config.json") ?? new ModConfig();
        }
        catch (Exception ex)
        {
            logger.Error($"[FindersKeepers] config.json could not be read ({ex.Message}); using built-in defaults.");
            config = new ModConfig();
        }

        service.Initialise(config, modFolder);

        if (!config.Enabled)
        {
            logger.Info("[FindersKeepers] Disabled in config.json - SPT's normal insurance rolls apply.");
            return Task.CompletedTask;
        }

        var ok = Enable(new RaidEndPatch()) & Enable(new RegularItemsPatch()) & Enable(new AttachmentsPatch()) & Enable(new ForgetDecisionsPatch());
        if (ok)
        {
            logger.Success(
                $"[FindersKeepers] Loaded. Insurance now depends on who killed you, what they can carry and where your gear is "
                    + $"(on body min {config.MinLossPercentOnBody}% loss, hidden min {config.MinLossPercentHidden}%, cap {config.MaxLossPercent}%). "
                    + "Trader return-chance % (SPT/SVM) is no longer used."
            );
        }

        return Task.CompletedTask;
    }

    private bool Enable(SPTarkov.Reflection.Patching.AbstractPatch patch)
    {
        try
        {
            patch.Enable();
            return true;
        }
        catch (Exception ex)
        {
            logger.Error(
                $"[FindersKeepers] Could not enable {patch.GetType().Name} - this SPT version may have changed it. "
                    + $"That part falls back to SPT's normal insurance. Details: {ex.Message}"
            );
            return false;
        }
    }
}
