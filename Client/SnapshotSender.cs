using System;
using Newtonsoft.Json;
using SPT.Common.Http;

namespace FindersKeepers.Client
{
    internal static class SnapshotSender
    {
        /// <summary>
        /// Synchronous on purpose: the raid-end request must not reach the server before the snapshot does.
        /// It's a small local request made behind the post-raid black screen.
        /// </summary>
        public static void Send(SnapshotDto snap)
        {
            try
            {
                RequestHandler.PostJson("/finderskeepers/snapshot", JsonConvert.SerializeObject(snap));
                Plugin.Log.LogInfo($"Insurance snapshot sent: {snap.Items.Count} items in {snap.Holders.Count} places, killer {snap.Killer?.Role ?? "none"}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Could not send the insurance snapshot ({ex.Message}). The server will use its fallback chance.");
            }
        }
    }
}
