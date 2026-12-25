using System;
using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// The rest of the forest's life, one step of one chunk at a time: old and crowded trees die, stand, fall and leave a stump; underbrush thickens
    /// and dies back; a fire clears a patch with enough of it (a big one leaves burnt forest); and burnt forest recovers inwards from living forest.
    /// Nothing here touches land claims, bedroll surroundings, POIs, trader areas or ground that is not forest or burnt forest.
    /// </summary>
    public static partial class ForestRecovery
    {
        private class Dead
        {
            public Vector3i Pos;
            public int Due;
        }

        private const string ForestGround = "terrForestGround";
        private const string BurntGround = "terrBurntForestGround";

        private static readonly string[] Brush = { "treeAzalea", "treeJuniper4m", "treeDeadPineLeaf", "treeBrownGrassDiagonal" };

        /// <summary>Brush a chunk can hold, and the fuel (brush counts four, a tuft of grass one) a fire needs there.</summary>
        private const int BrushCap = 36;
        private const int FuelToBurn = 24;

        private static int died;
        private static int fires;
        private static int bigSeen;     // grown trees the last test fire met, and how many it left as burnt trunks
        private static int bigBurnt;

        private class Column
        {
            public Vector3i Pos;      // the cell above the ground
            public BlockValue Block;
            public string Name;
            public string Ground;
        }

        private static Column Read(Chunk chunk, int x, int z)
        {
            var y = chunk.GetTerrainHeight(x, z) + 1;
            if (y < 2 || y > 225)
            {
                return null;
            }

            var bv = chunk.GetBlock(x, y, z);
            return new Column
            {
                Pos = new Vector3i(chunk.X * 16 + x, y, chunk.Z * 16 + z),
                Block = bv,
                Name = bv.isair || bv.ischild ? "" : bv.Block.GetBlockName(),
                Ground = chunk.GetBlock(x, y - 1, z).Block.GetBlockName(),
            };
        }

        private static bool Recovering(Patch patch, int x, int z)
        {
            var heal = patch.Heal == null ? 0 : patch.Heal[x + z * 16];
            return heal > 0 && patch.Step - heal >= ForestMath.SaplingSteps;
        }

        private static bool Protected(World world, Vector3i pos, int margin)
        {
            return world.IsWithinTraderArea(pos)
                || world.ChunkCache.ChunkProvider.GetDynamicPrefabDecorator()?.GetPrefabFromWorldPosInside(pos.x, pos.z) != null
                || Claimed(pos, margin);
        }

        private static bool IsBurntTrunk(string name)
        {
            return name.StartsWith("treePineBurnt", StringComparison.Ordinal) || name.StartsWith("treeBurntMaple", StringComparison.Ordinal);
        }

        private static bool IsGrown(Column c)
        {
            if (c.Name.Length == 0)
            {
                return false;
            }

            var kind = KindOf(c.Block.Block);
            return kind == Kind.Oak || kind == Kind.Pine;
        }

        private static int Height(Block block)
        {
            return block.isMultiBlock ? block.multiBlockPos.dim.y : 1;
        }

        private static void Set(World world, Column c, string name)
        {
            var next = name == null ? BlockValue.Air : Block.GetBlockValue(name);
            if (name != null)
            {
                next.rotation = c.Block.rotation;
            }

            world.SetBlockRPC(c.Pos, next);
            c.Block = next;
            c.Name = name ?? "";
        }

        /// <summary>Puts another trunk in a tree's place when its height is free; returns false otherwise.</summary>
        private static bool Replace(World world, Column c, string name)
        {
            if (!WildTrees.HasRoom(world, c.Pos, c.Block.Block, Block.GetBlockValue(name).Block))
            {
                return false;
            }

            Set(world, c, name);
            return true;
        }

        private static void Cycle(World world, Chunk chunk, Patch patch)
        {
            var forest = world.Biomes.GetBiome("pine_forest");
            var burnt = world.Biomes.GetBiome("burnt_forest");
            if (forest == null || burnt == null)
            {
                return;
            }

            Fall(world, patch);
            var biomesChanged = NaturalFires(world, chunk, patch, forest.m_Id, burnt.m_Id);

            var grown = new List<Vector3i>();
            var brush = new List<Column>();
            var burntColumns = new List<Column>();
            var trees = new List<Column>();
            for (var x = 0; x < 16; x++)
            {
                for (var z = 0; z < 16; z++)
                {
                    var c = Read(chunk, x, z);
                    if (c == null)
                    {
                        continue;
                    }

                    var biome = chunk.GetBiomeId(x, z);
                    if (biome == burnt.m_Id)
                    {
                        burntColumns.Add(c);
                    }
                    else if (biome != forest.m_Id)
                    {
                        continue;
                    }

                    if (IsGrown(c))
                    {
                        grown.Add(c.Pos);
                        if (biome == forest.m_Id)
                        {
                            trees.Add(c);
                        }
                    }
                    else if (Array.IndexOf(Brush, c.Name) >= 0)
                    {
                        brush.Add(c);
                    }
                }
            }

            Age(world, patch, trees);
            biomesChanged |= Heal(world, chunk, patch, burntColumns, grown, forest.m_Id, burnt.m_Id);
            Underbrush(world, chunk, patch, brush, grown, forest.m_Id);
            if (biomesChanged)
            {
                MushroomCleanup.BiomesChanged(world, new List<Chunk> { chunk });
            }
        }

        /// <summary>Dead and burnt trunks come down when their day arrives; some leave a stump, which rots later.</summary>
        private static void Fall(World world, Patch patch)
        {
            for (var i = patch.Dead.Count - 1; i >= 0; i--)
            {
                var d = patch.Dead[i];
                if (d.Due > patch.Step)
                {
                    continue;
                }

                patch.Dead.RemoveAt(i);
                var bv = world.GetBlock(d.Pos);
                var name = bv.isair || bv.ischild ? "" : bv.Block.GetBlockName();
                if (name == "treeStump" || name.StartsWith("emberPileDeco", StringComparison.Ordinal))
                {
                    world.SetBlockRPC(d.Pos, BlockValue.Air);
                }
                else if (IsBurntTrunk(name) || name == "treeDeadTree01" || name == "treeMountainPineDry21m")
                {
                    var stump = ForestMath.Chance(d.Pos.x, d.Pos.z, patch.Step, 82, 0.4);
                    world.SetBlockRPC(d.Pos, stump ? Block.GetBlockValue("treeStump") : BlockValue.Air);
                    if (stump)
                    {
                        patch.Dead.Add(new Dead { Pos = d.Pos, Due = patch.Step + 12 + ForestMath.Pick(d.Pos.x, d.Pos.z, patch.Step, 83, 12) });
                    }
                }
            }
        }

        private static void Stand(Patch patch, Vector3i pos)
        {
            patch.Dead.Add(new Dead { Pos = pos, Due = patch.Step + ForestMath.FallSteps(pos.x, pos.z, patch.Step) });
        }

        /// <summary>Old age takes a grown tree now and then, and crowding (another within three blocks) much sooner.</summary>
        private static void Age(World world, Patch patch, List<Column> trees)
        {
            foreach (var c in trees)
            {
                var p = c.Pos;
                if (!ForestMath.Chance(p.x, p.z, patch.Step, 91, ForestMath.CrowdedDeathChance) || Protected(world, p, 4))
                {
                    continue;
                }

                var crowded = false;
                for (var x = -3; x <= 3 && !crowded; x++)
                {
                    for (var z = -3; z <= 3 && !crowded; z++)
                    {
                        if (x == 0 && z == 0)
                        {
                            continue;
                        }

                        var at = new Vector3i(p.x + x, world.GetTerrainHeight(p.x + x, p.z + z) + 1, p.z + z);
                        var bv = world.GetBlock(at);
                        var kind = bv.isair || bv.ischild ? Kind.None : KindOf(bv.Block);
                        crowded = kind == Kind.Oak || kind == Kind.Pine;
                    }
                }

                // The same roll passes the higher chance above; an uncrowded tree has to pass the lower one as well.
                if (!crowded && !ForestMath.Chance(p.x, p.z, patch.Step, 91, ForestMath.DeathChance))
                {
                    continue;
                }

                var tall = KindOf(c.Block.Block) == Kind.Pine && Height(c.Block.Block) >= 15;
                if ((tall && Replace(world, c, "treeMountainPineDry21m")) || Replace(world, c, "treeDeadTree01"))
                {
                    Stand(patch, p);
                    died++;
                }
            }
        }

        private static bool NaturalFires(World world, Chunk chunk, Patch patch, byte forest, byte burnt)
        {
            var x0 = chunk.X * 16;
            var z0 = chunk.Z * 16;
            var changed = false;
            for (var cx = FloorDiv(x0 - ForestMath.FireReach, ForestMath.FireCell); cx <= FloorDiv(x0 + 15 + ForestMath.FireReach, ForestMath.FireCell); cx++)
            {
                for (var cz = FloorDiv(z0 - ForestMath.FireReach, ForestMath.FireCell); cz <= FloorDiv(z0 + 15 + ForestMath.FireReach, ForestMath.FireCell); cz++)
                {
                    if (ForestMath.FireAt(cx, cz, patch.Step, out var fire) && Fuel(chunk) >= FuelToBurn)
                    {
                        Burn(world, chunk, patch, fire, forest, burnt, ref changed);
                    }
                }
            }

            return changed;
        }

        private static int FloorDiv(int a, int b)
        {
            return a >= 0 ? a / b : -((-a + b - 1) / b);
        }

        private static int Fuel(Chunk chunk)
        {
            var fuel = 0;
            for (var x = 0; x < 16; x++)
            {
                for (var z = 0; z < 16; z++)
                {
                    var name = Read(chunk, x, z)?.Name ?? "";
                    fuel += Array.IndexOf(Brush, name) >= 0 ? 4 : name == "treeTallGrassDiagonal" ? 1 : 0;
                }
            }

            return fuel;
        }

        /// <summary>
        /// What one fire leaves in one chunk. A small one takes brush, saplings, half the young trees and a few big ones, and the ground stays forest.
        /// A big one leaves most trees as burnt trunks and turns its ground and biome to burnt forest.
        /// </summary>
        private static int Burn(World world, Chunk chunk, Patch patch, ForestMath.Fire fire, byte forest, byte burnt, ref bool biomesChanged)
        {
            var columns = 0;
            for (var x = 0; x < 16; x++)
            {
                for (var z = 0; z < 16; z++)
                {
                    if (chunk.GetBiomeId(x, z) != forest || !ForestMath.Burns(fire, chunk.X * 16 + x, chunk.Z * 16 + z))
                    {
                        continue;
                    }

                    var c = Read(chunk, x, z);
                    if (c == null || c.Ground != ForestGround || Protected(world, c.Pos, 16))
                    {
                        continue;
                    }

                    columns++;
                    var p = c.Pos;
                    var grass = c.Name == "treeTallGrassDiagonal" || c.Name == "treeShortGrass";
                    if (grass || Array.IndexOf(Brush, c.Name) >= 0)
                    {
                        if (ForestMath.Chance(p.x, p.z, patch.Step, 92, fire.Big ? 0.9 : grass ? 0.6 : 1.0))
                        {
                            Set(world, c, ForestMath.Chance(p.x, p.z, patch.Step, 93, 0.15) ? "treeBrownGrassDiagonal" : null);
                        }
                    }
                    else if (c.Name.Length > 0 && c.Block.Block is BlockModelTree && !IsBurntTrunk(c.Name) && !c.Name.Contains("Dead") && !c.Name.Contains("Dry"))
                    {
                        var height = Height(c.Block.Block);
                        var kind = KindOf(c.Block.Block);
                        if (kind != Kind.Oak && kind != Kind.Pine)
                        {
                            Set(world, c, null);   // saplings and juniper
                        }
                        else if (++bigSeen > 0 && ForestMath.Chance(p.x, p.z, patch.Step, 94, fire.Big ? 0.75 : height <= 8 ? 0.5 : 0.08))
                        {
                            var trunk = FireMath.BurntTree(c.Name, height);
                            if (trunk != null && Replace(world, c, trunk))
                            {
                                Stand(patch, p);
                                CharredWood(world, patch, p);
                                bigBurnt++;
                            }
                            else
                            {
                                Set(world, c, null);
                            }
                        }
                    }

                    if (fire.Big)
                    {
                        world.SetBlockRPC(p + Vector3i.down, Block.GetBlockValue(BurntGround));
                        chunk.SetBiomeId(x, z, burnt);
                        if (patch.Heal == null)
                        {
                            patch.Heal = new int[256];
                        }

                        patch.Heal[x + z * 16] = -patch.Step;
                        biomesChanged = true;
                    }
                }
            }

            if (columns > 0)
            {
                fires++;
                patch.Saplings.RemoveAll(s => ForestMath.Burns(fire, s.Pos.x, s.Pos.z) && !(world.GetBlock(s.Pos).Block is BlockModelTree));
                dirty = true;
            }

            return columns;
        }

        /// <summary>
        /// Burnt columns start to recover where living forest, ground already recovering or a grown tree is close, then green over, take saplings
        /// and in the end become pine forest again (which ends the hazard there).
        /// </summary>
        private static bool Heal(World world, Chunk chunk, Patch patch, List<Column> columns, List<Vector3i> grown, byte forest, byte burnt)
        {
            var changed = false;
            foreach (var c in columns)
            {
                var x = c.Pos.x - chunk.X * 16;
                var z = c.Pos.z - chunk.Z * 16;
                var i = x + z * 16;
                var heal = patch.Heal == null ? 0 : patch.Heal[i];
                if (c.Ground != BurntGround && c.Ground != ForestGround)
                {
                    continue;
                }

                if (heal <= 0)
                {
                    var rested = heal == 0 || patch.Step >= -heal + ForestMath.BurnRestSteps;
                    if (!rested || Protected(world, c.Pos, 4) || !(grown.Exists(g => Math.Abs(g.x - c.Pos.x) <= 4 && Math.Abs(g.z - c.Pos.z) <= 4) || NextToLiving(world, c.Pos, patch.Step, forest)))
                    {
                        continue;
                    }

                    if (patch.Heal == null)
                    {
                        patch.Heal = new int[256];
                    }

                    patch.Heal[i] = patch.Step;
                    continue;
                }

                var age = patch.Step - heal;
                if (IsBurntTrunk(c.Name) && !patch.Dead.Exists(d => d.Pos == c.Pos))
                {
                    // A trunk the world was made with: it gets its own day to fall, counted from when this spot began to recover.
                    patch.Dead.Add(new Dead { Pos = c.Pos, Due = Math.Max(patch.Step + 1, heal + ForestMath.FallSteps(c.Pos.x, c.Pos.z, heal)) });
                }

                if (age < ForestMath.GreenSteps)
                {
                    continue;
                }

                if (c.Ground == BurntGround)
                {
                    world.SetBlockRPC(c.Pos + Vector3i.down, Block.GetBlockValue(ForestGround));
                    if (c.Name == "treeBrownGrassDiagonal" || (c.Block.isair && ForestMath.Chance(c.Pos.x, c.Pos.z, patch.Step, 96, 0.35)))
                    {
                        Set(world, c, "treeShortGrass");
                    }
                }

                if (age >= ForestMath.ForestSteps)
                {
                    chunk.SetBiomeId(x, z, forest);
                    patch.Heal[i] = 0;
                    changed = true;
                }
            }

            return changed;
        }

        /// <summary>Living pine forest, or ground that started to recover before this step, within the front's reach.</summary>
        private static bool NextToLiving(World world, Vector3i pos, int step, byte forest)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var z = -1; z <= 1; z++)
                {
                    var wx = pos.x + x * ForestMath.FrontReach;
                    var wz = pos.z + z * ForestMath.FrontReach;
                    if ((x == 0 && z == 0) || !(world.GetChunkFromWorldPos(new Vector3i(wx, pos.y, wz)) is Chunk near))
                    {
                        continue;
                    }

                    var lx = World.toBlockXZ(wx);
                    var lz = World.toBlockXZ(wz);
                    if (near.GetBiomeId(lx, lz) == forest)
                    {
                        return true;
                    }

                    if (Patches.TryGetValue(Key(near.X, near.Z), out var patch) && patch.Heal != null && patch.Heal[lx + lz * 16] > 0 && patch.Heal[lx + lz * 16] < step)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Brush dies back (quickly in heavy shade) and new brush seeds into open ground until the chunk holds its fill.</summary>
        private static void Underbrush(World world, Chunk chunk, Patch patch, List<Column> brush, List<Vector3i> grown, byte forest)
        {
            bool Shaded(Vector3i p) => grown.FindAll(g => Math.Abs(g.x - p.x) <= 4 && Math.Abs(g.z - p.z) <= 4).Count >= 3;

            var count = brush.Count;
            foreach (var c in brush)
            {
                if (ForestMath.Chance(c.Pos.x, c.Pos.z, patch.Step, 97, Shaded(c.Pos) ? 0.05 : 1.0 / 60) && !Protected(world, c.Pos, 4))
                {
                    Set(world, c, null);
                    count--;
                }
            }

            for (var i = 0; i < 4 && count < BrushCap; i++)
            {
                ForestMath.Attempt(chunk.X, chunk.Z, patch.Step, 100 + i, out var x, out var z, out _);
                if (chunk.GetBiomeId(x, z) != forest && !Recovering(patch, x, z))
                {
                    continue;
                }

                var c = Read(chunk, x, z);
                if (c == null || !c.Block.isair || c.Ground != ForestGround || Shaded(c.Pos) || Protected(world, c.Pos, 4))
                {
                    continue;
                }

                var roll = ForestMath.Pick(c.Pos.x, c.Pos.z, patch.Step, 98, 100);
                var name = roll < 35 ? "treeTallGrassDiagonal" : roll < 65 ? "treeDeadPineLeaf" : roll < 85 ? "treeAzalea" : "treeJuniper4m";
                if (name == "treeJuniper4m" && (ForestMath.IsClearing(c.Pos.x, c.Pos.z) || !WildTrees.HasRoom(world, c.Pos, c.Block.Block, Block.GetBlockValue(name).Block)))
                {
                    continue;
                }

                Set(world, c, name);
                count++;
            }
        }

        /// <summary>Ground a fire is kept off.</summary>
        internal static bool OffLimits(World world, Vector3i pos)
        {
            return Kept(world, pos, 8);
        }

        /// <summary>With the trader protection setting on, fire keeps off trader areas, land claims and bedroll surroundings; with it off,
        /// nothing is spared. POIs burn either way.</summary>
        internal static bool Kept(World world, Vector3i pos, int margin)
        {
            return World.SandboxUseTraderArea == TraderAreaStates.Default && (world.IsWithinTraderArea(pos) || Claimed(pos, margin));
        }

        /// <summary>What is left of a plant or tree that has burnt out: the burnt tree of its shape, a stump or nothing.</summary>
        internal static void Char(World world, Vector3i pos)
        {
            var bv = world.GetBlock(pos);
            if (bv.isair || bv.ischild)
            {
                return;
            }

            var c = new Column { Pos = pos, Block = bv, Name = bv.Block.GetBlockName() };
            if (FireMath.IsGround(FireMath.FuelOf(c.Name)))
            {
                Set(world, c, null);
                return;
            }

            var height = Height(bv.Block);
            var trunk = FireMath.BurntTree(c.Name, height);
            if (trunk == null || !Replace(world, c, trunk))
            {
                Set(world, c, height >= 5 && ForestMath.Chance(pos.x, pos.z, 0, 82, 0.5) ? "treeStump" : null);
            }

            if (loaded && world.GetChunkFromWorldPos(pos) is Chunk chunk)
            {
                if (!Patches.TryGetValue(Key(chunk.X, chunk.Z), out var patch))
                {
                    Patches[Key(chunk.X, chunk.Z)] = patch = new Patch { Step = Target(chunk, Days(world)) };
                }

                if (!c.Block.isair)
                {
                    Stand(patch, pos);
                }

                dirty = true;
            }
        }

        /// <summary>One heap of burnt wood dropped by a tree that is still burning, on open ground or grass round its foot (taller trees throw it
        /// further). False when no spot tried would take it.</summary>
        internal static bool Pile(World world, Vector3i tree, int height, int number)
        {
            if (!loaded || !(world.GetChunkFromWorldPos(tree) is Chunk chunk))
            {
                return false;
            }

            if (!Patches.TryGetValue(Key(chunk.X, chunk.Z), out var patch))
            {
                Patches[Key(chunk.X, chunk.Z)] = patch = new Patch { Step = Target(chunk, Days(world)) };
            }

            var reach = height >= 30 ? 4 : height >= 15 ? 3 : 2;
            for (var i = 0; i < 8; i++)
            {
                var salt = 200 + number * 16 + i;
                var x = tree.x + ForestMath.Pick(tree.x, tree.z, patch.Step, salt, reach * 2 + 1) - reach;
                var z = tree.z + ForestMath.Pick(tree.z, tree.x, patch.Step, salt, reach * 2 + 1) - reach;
                if ((x != tree.x || z != tree.z) && DropPile(world, patch, x, z))
                {
                    dirty = true;
                    return true;
                }
            }

            return false;
        }

        private static bool DropPile(World world, Patch patch, int x, int z)
        {
            var pos = new Vector3i(x, world.GetTerrainHeight(x, z) + 1, z);
            if (world.GetChunkFromWorldPos(pos) == null)
            {
                return false;
            }

            var there = world.GetBlock(pos);
            var fuel = there.isair || there.ischild ? FireMath.Fuel.None : FireMath.FuelOf(there.Block.GetBlockName());
            var grass = (fuel == FireMath.Fuel.GreenGrass || fuel == FireMath.Fuel.DryGrass) && !TreeFire.IsAlight(pos);
            if (!(there.isair || grass) || Protected(world, pos, 4))
            {
                return false;
            }

            var pile = Block.GetBlockValue("emberPileDeco" + (5 + ForestMath.Pick(x, z, patch.Step, 87, 4)));
            pile.rotation = (byte)ForestMath.Pick(x, z, patch.Step, 88, 4);
            world.SetBlockRPC(pos, pile);
            patch.Dead.Add(new Dead { Pos = pos, Due = patch.Step + 8 + ForestMath.Pick(x, z, patch.Step, 89, 9) });
            return true;
        }

        /// <summary>A pile or two of charred wood beside a burnt tree, to be mined for coal or left to rot away.</summary>
        private static void CharredWood(World world, Patch patch, Vector3i tree)
        {
            var piles = 1 + ForestMath.Pick(tree.x, tree.z, patch.Step, 84, 2);
            for (var i = 0; i < 6 && piles > 0; i++)
            {
                var x = tree.x + ForestMath.Pick(tree.x, tree.z, patch.Step, 85 + i * 3, 5) - 2;
                var z = tree.z + ForestMath.Pick(tree.x, tree.z, patch.Step, 86 + i * 3, 5) - 2;
                if ((x != tree.x || z != tree.z) && DropPile(world, patch, x, z))
                {
                    piles--;
                }
            }
        }

        /// <summary>Test aid: a fire where you stand, now. It burns whether or not there is fuel; protected ground is still left alone.</summary>
        public static string Ignite(World world, Vector3i at, bool big)
        {
            var forest = world.Biomes.GetBiome("pine_forest");
            var burnt = world.Biomes.GetBiome("burnt_forest");
            if (!loaded || forest == null || burnt == null)
            {
                return "The forest record is not loaded.";
            }

            var fire = new ForestMath.Fire { X = at.x, Z = at.z, Radius = big ? 36 : 14, Big = big };
            var columns = 0;
            bigSeen = bigBurnt = 0;
            var changed = new List<Chunk>();
            foreach (var chunk in world.ChunkCache.GetChunkArrayCopySync())
            {
                if (Math.Abs(chunk.X * 16 + 8 - at.x) > ForestMath.FireReach + 8 || Math.Abs(chunk.Z * 16 + 8 - at.z) > ForestMath.FireReach + 8 || !Ready(world, chunk))
                {
                    continue;
                }

                if (!Patches.TryGetValue(Key(chunk.X, chunk.Z), out var patch))
                {
                    Patches[Key(chunk.X, chunk.Z)] = patch = new Patch { Step = Target(chunk, Days(world)) };
                }

                var biomes = false;
                columns += Burn(world, chunk, patch, fire, forest.m_Id, burnt.m_Id, ref biomes);
                if (biomes)
                {
                    changed.Add(chunk);
                }
            }

            if (changed.Count > 0)
            {
                MushroomCleanup.BiomesChanged(world, changed);
            }

            return $"{(big ? "Big" : "Small")} fire: {columns} columns of pine forest burned; {bigBurnt} of {bigSeen} grown trees left as burnt trunks.";
        }
    }
}
