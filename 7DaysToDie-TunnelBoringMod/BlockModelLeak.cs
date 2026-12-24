using System;
using HarmonyLib;

namespace TunnelBoringMod
{
    /// <summary>
    /// The game forgets a removed block's model when its chunk is taken off the screen before being redrawn: the model stays on the chunk's
    /// drawing object, which is reused elsewhere, and shows up floating there (bushes in the sky after the forest had changed things while
    /// you flew away). Removals still waiting are carried out before the chunk lets go of its drawing object.
    /// </summary>
    [HarmonyPatch(typeof(Chunk), nameof(Chunk.RemoveBlockEntityTransforms))]
    public static class BlockModelLeak
    {
        private static readonly Action<Chunk> RemoveMarked =
            AccessTools.MethodDelegate<Action<Chunk>>(AccessTools.Method(typeof(Chunk), "removeBlockEntitesMarkedForRemoval"));

        private static void Prefix(Chunk __instance)
        {
            RemoveMarked(__instance);
        }
    }
}
