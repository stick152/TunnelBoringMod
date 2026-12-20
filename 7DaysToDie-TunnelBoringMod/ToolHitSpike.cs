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
        /// <summary>What a hit inside a stake box does: log only, block (skip the game's hit), credit (count it, then block) or pass (count it, let it through).</summary>
        public static string Mode = "log";

        public static string Command(List<string> p)
        {
            var arg = p.Count > 1 ? p[1].ToLowerInvariant() : "";
            if (arg == "on" || arg == "off")
            {
                On = arg == "on";
                Count = 0;
            }

            if (arg == "mode" && p.Count > 2)
            {
                var m = p[2].ToLowerInvariant();
                if (m == "log" || m == "block" || m == "credit" || m == "pass")
                {
                    Mode = m;
                    On = true;
                }

                return "Inside-box mode: " + Mode + ". Credits: " + string.Join(", ", System.Linq.Enumerable.Select(StakeBoxes.Credit, kv => "box " + kv.Key + "=" + kv.Value));
            }

            var cm = SingletonMonoBehaviour<ConnectionManager>.Instance;
            if (arg == "frame" || arg == "check")
            {
                return arg == "frame" ? Frame() : Check();
            }

            if (arg == "saw")
            {
                return Saw(p.Count > 2 ? p[2] : "meleeToolAxeT3Chainsaw", p.Count > 3 ? int.Parse(p[3]) : 4);
            }

            if (arg == "fell")
            {
                return Fell();
            }

            if (arg == "give")
            {
                return Give();
            }

            if (arg == "aim")
            {
                return Aim(p.Count > 2 ? p[2] : "tree");
            }

            if (arg == "near")
            {
                return Near();
            }

            if (arg == "place")
            {
                return Place();
            }

            if (arg == "find")
            {
                return FindTrees();
            }

            return "Tool-hit log is " + (On ? "ON" : "off") + " (this game is " + (cm.IsServer ? "the server" : "a client") + "). tbm hit on|off. Swing a tool at ground, a tree, a rock and a block; read the [TunnelBoringMod] 'hit' lines in the log. Hits logged: " + Count;
        }

        /// <summary>Lists the nearest standing trees (ModelTree blocks) within 80 m of the player in loaded ground, to walk or teleport up to.</summary>
        private static Vector3i _felled;

        /// <summary>Teleports the player 12 m from the nearest tree, looking at its middle, so a felling can be watched.</summary>
        private static string Frame()
        {
            FindTrees();
            if (_nearest == Vector3i.zero)
            {
                return "No tree.";
            }

            var me = (EntityPlayerLocal)GameManager.Instance.World.GetPrimaryPlayer();
            var t = _nearest.ToVector3() + new Vector3(0.5f, 0f, 0.5f);
            var pos = t + new Vector3(-12f, 0f, 0f);
            pos.y = GameManager.Instance.World.GetHeightAt(pos.x, pos.z) + 1f;
            var yaw = Mathf.Atan2(t.x - pos.x, t.z - pos.z) * Mathf.Rad2Deg;
            me.TeleportToPosition(pos, false, new Vector3(-12f, yaw, 0f));
            return "Framed tree at " + _nearest + " from " + pos;
        }

        private static Vector3i _cube;

        /// <summary>Turns the player (in place) to face the middle of the nearest tree trunk ("tree") or of the last placed cube ("cube") and reports eye, target and angles.</summary>
        private static string Aim(string what)
        {
            var me = (EntityPlayerLocal)GameManager.Instance.World.GetPrimaryPlayer();
            Vector3 target;
            if (what == "cube")
            {
                target = _cube.ToVector3() + new Vector3(0.5f, 0.5f, 0.5f);
            }
            else
            {
                if (_nearest == Vector3i.zero)
                {
                    return "No tree (run tbm hit near).";
                }

                target = _nearest.ToVector3() + new Vector3(0.5f, 1.5f, 0.5f);
            }

            var eye = me.getHeadPosition();
            var d = target - eye;
            var yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            var pitch = Mathf.Asin(d.y / d.magnitude) * Mathf.Rad2Deg;
            me.TeleportToPosition(me.position, false, new Vector3(pitch, yaw, 0f));
            return "Aim " + what + ": eye " + eye + " target " + target + " distance " + d.magnitude.ToString("0.00") + " yaw " + yaw.ToString("0.0") + " pitch " + pitch.ToString("0.0") + " (negative = down)";
        }

        /// <summary>Puts a pickaxe, shovel and hammer in hotbar slots 4, 5 and 6 (keys 4, 5, 6).</summary>
        private static string Give()
        {
            var me = (EntityPlayerLocal)GameManager.Instance.World.GetPrimaryPlayer();
            var names = new[] { "meleeToolPickT2SteelPickaxe", "meleeToolShovelT2SteelShovel", "meleeToolRepairT1ClawHammer" };
            for (var i = 0; i < names.Length; i++)
            {
                var ic = ItemClass.GetItemClass(names[i], true);
                if (ic == null)
                {
                    return "No item " + names[i];
                }

                me.inventory.SetItem(3 + i, new ItemValue(ic.Id, 4, 4, true), 1);
            }

            return "Gave pick (key 4), shovel (key 5), hammer (key 6); axe is key 2.";
        }

        /// <summary>Stands the player 2.5 m from the nearest tree, facing it, with a 20 x 20 m box staked around the tree.</summary>
        private static string Near()
        {
            FindTrees();
            if (_nearest == Vector3i.zero)
            {
                return "No tree.";
            }

            var world = GameManager.Instance.World;
            var me = (EntityPlayerLocal)world.GetPrimaryPlayer();
            var t = _nearest.ToVector3() + new Vector3(0.5f, 0f, 0.5f);
            var pos = t + new Vector3(-1.8f, 0f, 0f);
            pos.y = world.GetHeightAt(pos.x, pos.z) + 1f;
            me.TeleportToPosition(pos, false, new Vector3(0f, 90f, 0f));
            var gy = Mathf.FloorToInt(world.GetHeightAt(pos.x, pos.z)) + 2;
            var cleared = 0;
            for (var dx = 0; dx <= 2; dx++)
            {
                for (var dy = -1; dy <= 2; dy++)
                {
                    var c = new Vector3i(Mathf.FloorToInt(pos.x) + dx, gy + dy, Mathf.FloorToInt(pos.z));
                    var cb = world.GetBlock(c);
                    if (!cb.isair && !cb.isTerrain && !DroneAvoid.IsStandingTree(cb) && (cb.Block.GetBlockName().StartsWith("tree") || cb.Block.GetBlockName() == "woodShapes:cube"))
                    {
                        world.SetBlockRPC(c, BlockValue.Air);
                        cleared++;
                    }
                }
            }

            StakeBoxes.AddAt(t, 90f, 20f, 20f);
            return "Standing 2.5 m from the tree at " + _nearest + ", box 20 x 20 m around the tree.";
        }

        /// <summary>Sets a wood cube on the ground 1.6 m ahead of the player, for placed-block hits.</summary>
        private static string Place()
        {
            var world = GameManager.Instance.World;
            var me = world.GetPrimaryPlayer();
            var f = me.transform.forward;
            f.y = 0f;
            var at = me.position + f.normalized * 1.6f;
            var bp = new Vector3i(Mathf.FloorToInt(at.x), 0, Mathf.FloorToInt(at.z));
            for (var y = Mathf.FloorToInt(world.GetHeightAt(at.x, at.z)) + 6; y > 0; y--)
            {
                if (world.GetBlock(bp.x, y, bp.z).isTerrain)
                {
                    bp.y = y + 1;
                    break;
                }
            }
            _cube = bp;
            var bv = Block.GetBlockValue("woodShapes:cube");
            GameManager.Instance.World.SetBlockRPC(bp, bv);
            return "Placed woodShapes:cube at " + bp + " (player at " + me.position + ")";
        }

        /// <summary>After a fell: what the block is now and which entities are near.</summary>
        private static string Check()
        {
            var world = GameManager.Instance.World;
            var msg = "block at " + _felled + " is now " + world.GetBlock(_felled).Block.GetBlockName() + " (air=" + world.GetBlock(_felled).isair + "); entities within 15 m:";
            foreach (var e in world.Entities.list)
            {
                if ((e.position - _felled.ToVector3()).magnitude < 15f && !(e is EntityPlayer))
                {
                    msg += " " + e.GetType().Name + "/" + EntityClass.GetEntityClassName(e.entityClass);
                }
            }

            Tbm.Log.Out(msg);
            return msg;
        }

        /// <summary>
        /// Chainsaw-cut spike: what would a drone armed with this item, owned by this player, get from the nearest tree by the game's own harvest rules? Reads the tree's Harvest drop list,
        /// the item's tool bonuses, the HarvestCount passive effect with the owner's perks, and logs the expected wood plus the swing damage and rate. Then plays the saw sound (noise and heat
        /// ride on the sound definition) and fells the tree. The game's own harvest hand-out is tied to the local player's UI, so a drone has to compute the yield itself.
        /// </summary>
        private static string Saw(string itemName, int quality)
        {
            var world = GameManager.Instance.World;
            var me = world.GetPrimaryPlayer();
            if (_nearest == Vector3i.zero)
            {
                FindTrees();
            }

            if (_nearest == Vector3i.zero)
            {
                return "No tree.";
            }

            var bv = world.GetBlock(_nearest);
            var block = bv.Block;
            var iv = ItemClass.GetItem(itemName);
            if (iv == null || iv.type == 0 || iv.ItemClass == null)
            {
                return "No item " + itemName;
            }

            iv.Quality = (ushort)quality;
            var act = iv.ItemClass.Actions[0] as ItemActionAttack;
            var log = "saw " + itemName + " Q" + quality + " on " + block.GetBlockName() + " (hp " + block.MaxDamage + ", hardness " + block.GetHardness() + ") for owner " + me.EntityName + ":";
            if (act == null)
            {
                return log + " item has no attack action";
            }

            var dmg = act.GetDamageBlock(iv, bv, me, 0);
            var rpm = EffectManager.GetValue(PassiveEffects.RoundsPerMinute, iv, 0f, me);
            log += " block damage " + dmg.ToString("0.0") + ", rpm " + rpm.ToString("0");
            var total = new Dictionary<string, float>();
            List<Block.SItemDropProb> drops;
            if (block.itemsToDrop.TryGetValue(EnumDropEvent.Harvest, out drops))
            {
                foreach (var d in drops)
                {
                    var o = 1f;
                    var bonusDmg = 1f;
                    if (d.toolCategory != null)
                    {
                        o = 0f;
                        if (act.ToolBonuses != null && act.ToolBonuses.ContainsKey(d.toolCategory))
                        {
                            o = act.ToolBonuses[d.toolCategory].Tool;
                            bonusDmg = act.ToolBonuses[d.toolCategory].Damage;
                        }
                    }

                    var withPerks = EffectManager.GetValue(PassiveEffects.HarvestCount, iv, o, me, null, FastTags<TagGroup.Global>.Parse(d.tag));
                    var noPerks = EffectManager.GetValue(PassiveEffects.HarvestCount, iv, o, null, null, FastTags<TagGroup.Global>.Parse(d.tag));
                    var avg = (d.minCount + d.maxCount) / 2f * withPerks * XUiM_Recipes.HarvestingOutputModifier * d.prob;
                    log += "\n  drop " + d.name + " " + d.minCount + ".." + d.maxCount + " prob " + d.prob + " cat " + d.toolCategory + " tag " + d.tag + ": tool bonus " + o + ", count mult with owner perks " + withPerks.ToString("0.00") + " (no owner " + noPerks.ToString("0.00") + "), harvest damage mult " + bonusDmg + ", expected " + avg.ToString("0.0");
                    total[d.name] = (total.ContainsKey(d.name) ? total[d.name] : 0f) + avg;
                    if (d.toolCategory != null)
                    {
                        var perHit = dmg * bonusDmg;
                        log += "; swings to kill about " + (block.MaxDamage / Mathf.Max(1f, perHit)).ToString("0.0") + ", seconds about " + (block.MaxDamage / Mathf.Max(1f, perHit) / Mathf.Max(0.1f, rpm / 60f)).ToString("0.0");
                    }
                }
            }
            else
            {
                log += "\n  tree has no Harvest drops";
            }

            Audio.Manager.BroadcastPlay(me, "chainsaw_fire_start");
            Tbm.Log.Out(log);
            Fell();
            return log;
        }

        /// <summary>Spike a: fells the nearest standing tree through the block's own destroy path (what a tool kill does) and logs what spawns.</summary>
        private static string Fell()
        {
            var report = _nearest == Vector3i.zero ? FindTrees() : "";
            var world = GameManager.Instance.World;
            if (_nearest == Vector3i.zero)
            {
                return report;
            }

            _felled = _nearest;
            var bv = world.GetBlock(_nearest);
            var before = world.Entities.list.Count;
            var res = bv.Block.OnBlockDestroyedBy(world, _nearest, bv, -1, false);
            var msg = "fell " + bv.Block.GetBlockName() + " at " + _nearest + ": result " + res + ", entities " + before + " -> " + world.Entities.list.Count;
            Tbm.Log.Out(msg);
            return msg + ". Look at the tree; log has the rest.";
        }

        private static Vector3i _nearest;

        private static string FindTrees()
        {
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            if (me == null)
            {
                return "No player.";
            }

            var found = new List<KeyValuePair<float, string>>();
            var bestD = float.MaxValue;
            _nearest = Vector3i.zero;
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
                        if (!bv.isair && bv.Block is BlockModelTree && bv.Block.MaxDamage >= 400)
                        {
                            var d = new Vector2(x - me.position.x, z - me.position.z).magnitude;
                            if (d < bestD)
                            {
                                bestD = d;
                                _nearest = new Vector3i(x, y, z);
                            }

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
        private static bool Prefix(WorldRayHitInfo hitInfo, int _attackerEntityId, float _blockDamage, ref string __state)
        {
            __state = null;
            if (!ToolHitSpike.On || hitInfo == null || hitInfo.tag == null || !GameUtils.IsBlockOrTerrain(hitInfo.tag))
            {
                return true;
            }

            var pos = hitInfo.hit.blockPos;
            var box = StakeBoxes.Inside(new Vector3(pos.x + 0.5f, pos.y + 0.5f, pos.z + 0.5f));
            var text = ToolHitSpike.Describe(hitInfo, _attackerEntityId) + ", damage asked " + _blockDamage.ToString("0.0") + (box >= 0 ? ", INSIDE box " + box + " mode " + ToolHitSpike.Mode : ", outside boxes");
            if (box >= 0 && (ToolHitSpike.Mode == "block" || ToolHitSpike.Mode == "credit" || ToolHitSpike.Mode == "pass"))
            {
                int n;
                StakeBoxes.Credit.TryGetValue(box, out n);
                if (ToolHitSpike.Mode != "block")
                {
                    StakeBoxes.Credit[box] = n + 1;
                }

                if (ToolHitSpike.Mode != "pass")
                {
                    ToolHitSpike.Count++;
                    Tbm.Log.Out("hit: " + text + " -> BLOCKED by patch");
                    return false;
                }
            }

            __state = text;
            return true;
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
