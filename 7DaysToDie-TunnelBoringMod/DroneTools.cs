using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>The tool classes a drone's jobs use. Each has a lowest drone tier that may use it (<see cref="DroneTools.MinTier"/>); add a class and a row there.</summary>
    internal enum ToolClass { None, Axe, Chainsaw, Shovel, Auger }

    /// <summary>What a tool is for: lumberjacks cut, builders dig. A drone picks, repairs and trades only tools of the family its job needs.</summary>
    internal enum ToolFamily { Cutting, Digging }

    /// <summary>
    /// What a drone may work with, and which of its tools it picks. A drone's tier is the quality of the drone item it was placed from (the game gives it 1 to 6 and
    /// more mod slots with each). Rule (agreed with the user 2026-12-21): any drone takes an axe, tier 3 and up a chainsaw; a worn tool is repaired first with a repair
    /// kit from the drone's own stock (up to <see cref="KitsOnHand"/>, topped up at the base); else the best allowed tool with life in it is used, best meaning the higher
    /// class, then the higher quality, then (to use worn ones up first) the one with the least life.
    /// </summary>
    internal static class DroneTools
    {
        public const int KitsOnHand = 3;
        public const float WornBelow = 0.15f;       // a tool with less life than this is repaired (when a kit is at hand)
        public const string Kit = "resourceRepairKit";

        // tuning guesses (nothing in the game to read): a tier 6 drone works 1.75 times as fast and gets 1.5 times the yield of a tier 1
        public const float SpeedPerTier = 0.15f;
        public const float YieldPerTier = 0.10f;

        /// <summary>The drone's tier: the quality of the item it came from (1 when the item says nothing).</summary>
        /// <summary>A test aid (tbm lumber tier n): every drone counts as this tier; 0 reads the drone item.</summary>
        public static int ForceTier;

        public static int Tier(EntityDrone d)
        {
            if (ForceTier > 0)
            {
                return Mathf.Clamp(ForceTier, 1, 6);
            }

            var iv = d != null ? d.OriginalItemValue : null;
            return iv == null || iv.type == 0 ? 1 : Mathf.Clamp((int)iv.Quality, 1, 6);
        }

        public static float SpeedFactor(int tier)
        {
            return 1f + SpeedPerTier * (Mathf.Clamp(tier, 1, 6) - 1);
        }

        public static float YieldFactor(int tier)
        {
            return 1f + YieldPerTier * (Mathf.Clamp(tier, 1, 6) - 1);
        }

        public static ToolClass ClassOf(ItemStack s)
        {
            if (s == null || s.IsEmpty() || s.itemValue.ItemClass == null)
            {
                return ToolClass.None;
            }

            var tags = s.itemValue.ItemClass.ItemTags;
            if (tags.Test_AnySet(FastTags<TagGroup.Global>.Parse("chainsaw")))
            {
                return ToolClass.Chainsaw;
            }

            if (tags.Test_AnySet(FastTags<TagGroup.Global>.Parse("axe")))
            {
                return ToolClass.Axe;
            }

            if (tags.Test_AnySet(FastTags<TagGroup.Global>.Parse("shovel")))
            {
                return ToolClass.Shovel;
            }

            // the auger has no tag of its own (motorTool is shared with the chainsaw): it is the one motor tool item named for it
            return s.itemValue.ItemClass.GetItemName().Contains("Auger") ? ToolClass.Auger : ToolClass.None;
        }

        /// <summary>Tools that burn gas: the chainsaw and the auger (the item's Meta is the fuel, in rounds).</summary>
        public static bool Fuelled(ToolClass c)
        {
            return c == ToolClass.Chainsaw || c == ToolClass.Auger;
        }

        public static ToolFamily FamilyOf(ToolClass c)
        {
            return c == ToolClass.Shovel || c == ToolClass.Auger ? ToolFamily.Digging : ToolFamily.Cutting;
        }

        /// <summary>A tool of the given family (not just any tool).</summary>
        public static bool IsFamily(ItemStack s, ToolFamily f)
        {
            var c = ClassOf(s);
            return c != ToolClass.None && FamilyOf(c) == f;
        }

        public static int MinTier(ToolClass c)
        {
            return c == ToolClass.Chainsaw || c == ToolClass.Auger ? 3 : c == ToolClass.Axe || c == ToolClass.Shovel ? 1 : int.MaxValue;
        }

        public static bool Allowed(EntityDrone d, ItemStack s)
        {
            var c = ClassOf(s);
            return c != ToolClass.None && Tier(d) >= MinTier(c);
        }

        /// <summary>Whether a is a better pick than b: higher class, then higher quality, then less life (worn ones go first).</summary>
        public static bool Better(ItemStack a, ItemStack b)
        {
            if (b == null || b.IsEmpty())
            {
                return true;
            }

            var ca = MinTier(ClassOf(a));
            var cb = MinTier(ClassOf(b));
            if (ca != cb)
            {
                return ca > cb;
            }

            if (a.itemValue.Quality != b.itemValue.Quality)
            {
                return a.itemValue.Quality > b.itemValue.Quality;
            }

            return a.itemValue.PercentUsesLeft < b.itemValue.PercentUsesLeft;
        }

        /// <summary>The best allowed tool in a grid that still has life in it, or -1.</summary>
        public static int Best(ItemStackGrid g, EntityDrone d, ToolFamily family = ToolFamily.Cutting, bool skipDry = false)
        {
            var best = -1;
            for (var i = 0; i < g.Length; i++)
            {
                // skipDry: an auger with no fuel in it is passed over (the job then digs with a shovel, or goes for gas)
                if (skipDry && ClassOf(g[i]) == ToolClass.Auger && g[i].itemValue.Meta <= 0)
                {
                    continue;
                }

                if (IsFamily(g[i], family) && Allowed(d, g[i]) && g[i].itemValue.PercentUsesLeft > 0f && (best < 0 || Better(g[i], g[best])))
                {
                    best = i;
                }
            }

            return best;
        }

        /// <summary>The tool the drone would cut with, for the panel and the job status: name, quality, life (and fuel for a chainsaw); or why it has none.</summary>
        public static string ToolText(EntityDrone d, ToolFamily family = ToolFamily.Cutting)
        {
            var g = d.bag.ItemGrid;
            var at = Best(g, d, family);
            if (at >= 0)
            {
                var iv = g[at].itemValue;
                var fuel = Fuelled(ClassOf(g[at])) ? ", fuel " + iv.Meta : "";
                return Localization.Get(iv.ItemClass.GetItemName()) + " Q" + iv.Quality + " " + Mathf.RoundToInt(iv.PercentUsesLeft * 100f) + "%" + fuel;
            }

            var any = false;
            var high = false;
            for (var i = 0; i < g.Length; i++)
            {
                if (!IsFamily(g[i], family))
                {
                    continue;
                }

                if (Allowed(d, g[i]))
                {
                    any = true;
                }
                else
                {
                    high = true;
                }
            }

            return any ? "tool worn out" : high ? "tool needs a higher tier" : "no tool";
        }

        /// <summary>Gas cans from the drone's storage and then the crate into the fuelled tool in a slot, as the game's reload does (one can a round, up to the magazine). Returns the cans taken.</summary>
        public static int Refuel(EntityDrone d, EntityPlayer owner, int slot, CrateSet storage)
        {
            var tool = slot >= 0 ? d.bag.ItemGrid[slot].itemValue : null;
            var ranged = tool != null && tool.ItemClass != null ? tool.ItemClass.Actions[0] as ItemActionRanged : null;
            if (ranged == null)
            {
                return 0;
            }

            var mag = (int)EffectManager.GetValue(PassiveEffects.MagazineSize, tool, ranged.BulletsPerMagazine, owner);
            var need = mag - tool.Meta;
            if (need <= 0)
            {
                return 0;
            }

            var gas = ItemClass.GetItem("ammoGasCan");
            var took = Lumber.TakeFrom(d.bag.ItemGrid, gas, need);
            if (took < need && storage != null)
            {
                took += storage.Take(gas, need - took);
                storage.Changed();
            }

            if (took > 0)
            {
                tool.Meta += took;
                d.bag.SetSlot(slot, d.bag.ItemGrid[slot]);
                Tbm.Log.Out($"Drone tools: drone {d.entityId} refuelled its {tool.ItemClass.GetItemName()} with {took} gas cans, fuel {tool.Meta} of {mag}");
            }

            return took;
        }

        public static string KitText(EntityDrone d)
        {
            var kit = ItemClass.GetItem(Kit);
            return Count(d.bag.ItemGrid, kit) + (Count(d.bag.ItemGrid, kit) == 1 ? " kit" : " kits");
        }

        public static int Count(ItemStackGrid g, ItemValue item)
        {
            var n = 0;
            for (var i = 0; i < g.Length; i++)
            {
                if (g[i] != null && !g[i].IsEmpty() && g[i].itemValue.type == item.type)
                {
                    n += g[i].count;
                }
            }

            return n;
        }

        /// <summary>Whether the drone holds another allowed tool in good shape (not worn) of the same class and quality or better: a worn spare is then not worth a kit.</summary>
        private static bool HasHealthy(EntityDrone d, ItemStack worn)
        {
            var g = d.bag.ItemGrid;
            for (var i = 0; i < g.Length; i++)
            {
                if (g[i] == worn || !IsFamily(g[i], FamilyOf(ClassOf(worn))) || !Allowed(d, g[i]) || g[i].itemValue.PercentUsesLeft < WornBelow)
                {
                    continue;
                }

                var rankI = MinTier(ClassOf(g[i]));
                var rankW = MinTier(ClassOf(worn));
                if (rankI > rankW || rankI == rankW && g[i].itemValue.Quality >= worn.itemValue.Quality)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Repairs each allowed tool in the drone's bag that is worn (below <see cref="WornBelow"/>) with a repair kit from the bag; returns how many it repaired. One kit repairs 32000 uses (the game's number), far more than any tool holds.</summary>
        public static int RepairWorn(EntityDrone d)
        {
            var kit = ItemClass.GetItem(Kit);
            var amount = kit != null && kit.ItemClass != null && kit.ItemClass.RepairAmount != null ? kit.ItemClass.RepairAmount.Value : 0;
            if (kit == null || amount <= 0)
            {
                return 0;
            }

            var g = d.bag.ItemGrid;
            var done = 0;
            for (var i = 0; i < g.Length; i++)
            {
                if (!Allowed(d, g[i]) || g[i].itemValue.PercentUsesLeft >= WornBelow || g[i].itemValue.UseTimes <= 0f || HasHealthy(d, g[i]))
                {
                    continue;
                }

                var need = Mathf.Max(1, Mathf.CeilToInt(g[i].itemValue.UseTimes / amount));
                if (Lumber.TakeFrom(g, kit, need) < need)
                {
                    break; // none at hand (what was taken is lost: a kit is never taken in part for a tool)
                }

                g[i].itemValue.UseTimes = Mathf.Max(0f, g[i].itemValue.UseTimes - need * amount);
                d.bag.SetSlot(i, g[i]);
                done++;
                Tbm.Log.Out($"Drone tools: drone {d.entityId} repaired its {g[i].itemValue.ItemClass.GetItemName()} with {need} repair kit(s)");
            }

            return done;
        }

        /// <summary>
        /// At the base: tops the drone's repair kits up to <see cref="KitsOnHand"/> from the crate, and trades tools. The best allowed tool with life in the crate replaces the drone's
        /// own when it is a better pick (or the drone has none with life); the tool put back goes into the crate. Returns a short note for the log, or null when nothing changed.
        /// </summary>
        public static string Restock(EntityDrone d, CrateSet crates, ToolFamily family = ToolFamily.Cutting)
        {
            var note = "";
            var kit = ItemClass.GetItem(Kit);
            if (kit != null && kit.type != 0)
            {
                var want = KitsOnHand - Count(d.bag.ItemGrid, kit);
                if (want > 0)
                {
                    var took = crates.Take(kit, want);
                    if (took > 0)
                    {
                        d.bag.AddItem(new ItemStack(kit, took));
                        note += " took " + took + " repair kit(s);";
                    }
                }
            }

            var mine = Best(d.bag.ItemGrid, d, family);
            ItemStackGrid crate = null;
            var theirs = -1;
            foreach (var g in crates.Grids)
            {
                var found = Best(g, d, family);
                if (found >= 0 && (theirs < 0 || ClassRank(g[found]) > ClassRank(crate[theirs]) || ClassRank(g[found]) == ClassRank(crate[theirs]) && g[found].itemValue.Quality > crate[theirs].itemValue.Quality))
                {
                    crate = g;
                    theirs = found;
                }
            }

            var theirsWins = theirs >= 0 && (mine < 0 || ClassRank(crate[theirs]) > ClassRank(d.bag.ItemGrid[mine]) || ClassRank(crate[theirs]) == ClassRank(d.bag.ItemGrid[mine]) && crate[theirs].itemValue.Quality > d.bag.ItemGrid[mine].itemValue.Quality);
            if (theirsWins)
            {
                var take = crate[theirs].Clone();
                // the drone's own tool (worn out ones too) goes into the crate first, so the swap needs a free slot there
                var back = -1;
                for (var i = 0; i < d.bag.ItemGrid.Length; i++)
                {
                    if (IsFamily(d.bag.ItemGrid[i], family) && (back < 0 || i == mine || d.bag.ItemGrid[i].itemValue.PercentUsesLeft <= 0f))
                    {
                        back = i;
                        if (d.bag.ItemGrid[i].itemValue.PercentUsesLeft <= 0f)
                        {
                            break;
                        }
                    }
                }

                if (back >= 0)
                {
                    var old = d.bag.ItemGrid[back].Clone();
                    crate[theirs] = ItemStack.Empty.Clone();
                    if (crates.Put(old))
                    {
                        d.bag.SetSlot(back, take);
                        note += " traded its " + old.itemValue.ItemClass.GetItemName() + " for a " + take.itemValue.ItemClass.GetItemName() + ";";
                    }
                    else
                    {
                        crate[theirs] = take; // no room in the crate: keep things as they were
                    }
                }
                else
                {
                    crate[theirs] = ItemStack.Empty.Clone();
                    d.bag.AddItem(take);
                    note += " took a " + take.itemValue.ItemClass.GetItemName() + ";";
                }
            }

            return note.Length == 0 ? null : note.TrimEnd(';');
        }

        private static int ClassRank(ItemStack s)
        {
            return MinTier(ClassOf(s));
        }
    }
}
