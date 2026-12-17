using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Utils;

namespace FindersKeepers;

/// <summary>The client plugin posts its death snapshot here right before the game sends the raid-end request.</summary>
[Injectable(TypePriority = OnLoadOrder.Routers)]
public class FindersKeepersRouter(JsonUtil jsonUtil, HttpResponseUtil httpResponseUtil)
    : StaticRouter(
        jsonUtil,
        [
            new RouteAction<DeathSnapshot>(
                "/finderskeepers/snapshot",
                async (url, info, sessionID, output, cancellationToken) =>
                {
                    FindersKeepersService.Instance?.StoreSnapshot(sessionID.ToString(), info);
                    return await new ValueTask<string>(httpResponseUtil.NullResponse());
                }
            ),
        ]
    ) { }
