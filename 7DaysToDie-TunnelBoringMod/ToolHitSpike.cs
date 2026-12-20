using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Spike for the worksite plan (Documentation/Worksites.md, spike b): does a tool swing on terrain, a tree or a block reach a place we can read, on which side
    /// (client or server), with what held item and what result? <c>tbm hit on|off</c> logs every melee hit on a block or terrain (static <c>ItemActionAttack.Hit</c> is the one entry
    /// every melee swing goes through) with its position, target, the held item, the damage asked and the result. Reads only; nothing is changed.
    /// </summary>
    internal static class ToolHitSpike
    {
        public static bool On;
        public static int Count;

        public static string Command(List<string> p)
        {
            var arg = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (arg == "on" || arg == "off")
            {
                On = arg == "on";
                Count = 0;
            }

            var cm = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (arg == "find")
            {
                return FindTrees();
            }

            return "Tool-hit log is " + (On ? "ON" : "off") + " (this game is " + (cm.IsServer ? "the server" : "a client") + "). tbm hit on|off. Swing a tool at ground, a tree, a rock and a block; read the [TunnelBoringMod] 'hit' lines in the log. Hits logged: " + Count;
        }

        /// <summary>Lists the nearest standing trees (ModelTree blocks) within 80 m of the player in loaded ground, to walk or teleport up to.</summary>
        private static string FindTrees()
        {
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return "No player.";
            }

            var found = new List<KeyValuePair<float, string>>();
            int px = (int)me.position.x, pz = (int)me.position.z;
            for (var x = px - 80; x <= px + 80; x++)
            {
                for (var z = pz - 80; z <= pz + 80; z++)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 64, z)) == null)
                    {
                        continue;
                    }

                    var h = world.GetHeightAt(x, z);
                    for (var y = (int)h - 2; y <= (int)h + 3; y++)
                    {
                        var bv = world.GetBlock(x, y, z);
                        if (!bv.isair && bv.Block is BlockModelTree)
                        {
                            var d = new Vector2(x - me.position.x, z - me.position.z).magnitude;
                            found.Add(new KeyValuePair<float, string>(d, bv.Block.GetBlockName() + " at " + x + " " + y + " " + z + ", " + d.ToString("0") + " m"));
                            break;
                        }
                    }
                }
            }

            found.Sort((a, b) => a.Key.CompareTo(b.Key));
            var text = "";
            for (var i = 0; i < found.Count && i < 6; i++)
            {
                text += "\n  " + found[i].Value;
            }

            return found.Count + " tree blocks within 80 m." + text;
        }

        internal static string Describe(WorldRayHitInfo hitInfo, int attacker)
        {
            try
            {
                var world = GameManager.Instance.World;
                var who = world != null ? world.GetEntity(attacker) as EntityAlive : null;
                var held = who != null && who.inventory != null ? who.inventory.holdingItemItemValue : null;
                var item = held != null && held.ItemClass != null ? held.ItemClass.GetItemName() : "none";
                var action = held != null && held.ItemClass != null && held.ItemClass.Actions != null && held.ItemClass.Actions.Length > 0 && held.ItemClass.Actions[0] != null ? held.ItemClass.Actions[0].GetType().Name : "?";
                var cache = world != null ? world.ChunkCache : null;
                var name = "?";
                var terrain = false;
                var mat = "?";
                if (cache != null)
                {
                    var bv = cache.GetBlock(BlockValueRef.Create(hitInfo));
                    if (bv.Block != null)
                    {
                        name = bv.Block.GetBlockName();
                        terrain = bv.isTerrain;
                        mat = bv.Block.blockMaterial != null ? bv.Block.blockMaterial.id : "?";
                    }
                }

                var cm = SingletonMonoBehaviour<ConnectionManager>.Instance;
                return (cm.IsServer ? "server" : "client") + " attacker " + attacker + (who is EntityPlayer ? " (player)" : "") + " holds " + item + " [" + action + "] hit " + name + (terrain ? " (terrain)" : "") + " material " + mat + " tag " + hitInfo.tag + " at " + hitInfo.hit.blockPos;
            }
            catch (System.Exception e)
            {
                return "describe failed: " + e.Message;
            }
        }
    }

    [HarmonyPatch(typeof(ItemActionAttack), "Hit")]
    internal static class ToolHitPatch
    {
        private static void Prefix(WorldRayHitInfo hitInfo, int _attackerEntityId, float _blockDamage, ref string __state)
        {
            __state = null;
            if (!ToolHitSpike.On || hitInfo == null || hitInfo.tag == null || !GameUtils.IsBlockOrTerrain(hitInfo.tag))
            {
                return;
            }

            __state = ToolHitSpike.Describe(hitInfo, _attackerEntityId) + ", damage asked " + _blockDamage.ToString("0.0");
        }

        private static void Postfix(string __state, ItemActionAttack.AttackHitInfo _attackDetails)
        {
            if (__state == null)
            {
                return;
            }

            ToolHitSpike.Count++;
            var result = _attackDetails != null ? "given " + _attackDetails.damageGiven + " of " + _attackDetails.damageMax + (_attackDetails.bKilled ? ", DESTROYED" : "") + (_attackDetails.bBlockHit ? "" : ", no block damage") : "no details";
            Tbm.Log.Out("hit: " + __state + " -> " + result);
        }
    }
}
