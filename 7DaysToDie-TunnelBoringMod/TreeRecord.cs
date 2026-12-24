using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using HarmonyLib;

namespace TunnelBoringMod
{
    /// <summary>
    /// The whole-map record of trees is the game's own distant tree list (saved with the game in decoration.7dt), not a copy of ours: the game keeps it
    /// up to date as blocks change and holds it by 16 x 16 chunk, loaded or not. It has only the blocks marked as distant decorations: trees (our sown
    /// ones too), cactus and some brush such as juniper, but not grass or the smaller bushes. What we know about a tree beyond its place and block (ages, what burned) stays in the forest's own record.
    /// </summary>
    public static class TreeRecord
    {
        private static readonly AccessTools.FieldRef<DecoManager, Dictionary<int, DecoChunk>> DecoChunks =
            AccessTools.FieldRefAccess<DecoManager, Dictionary<int, DecoChunk>>("decoChunks");

        /// <summary>The entries of one chunk that stand (a removed tree the world was made with stays in the list, switched off).</summary>
        public static IEnumerable<DecoObject> InChunk(int cx, int cz)
        {
            var key = DecoChunk.MakeKey16(DecoChunk.ToDecoChunkPos(cx * 16), DecoChunk.ToDecoChunkPos(cz * 16));
            if (!DecoChunks(DecoManager.Instance).TryGetValue(key, out var area) || !area.decosPerSmallChunks.TryGetValue(WorldChunkCache.MakeChunkKey(cx, cz), out var list))
            {
                return Enumerable.Empty<DecoObject>();
            }

            return list.Where(d => d.state != DecoState.GeneratedInactive);
        }

        /// <summary>Counts every entry on the map, by block. The full table goes to the log; the console gets the totals.</summary>
        public static string Census()
        {
            var clock = Stopwatch.StartNew();
            var counts = new Dictionary<Block, int>();
            int standing = 0, removed = 0;
            foreach (var area in DecoChunks(DecoManager.Instance).Values)
            {
                foreach (var list in area.decosPerSmallChunks.Values)
                {
                    foreach (var d in list)
                    {
                        if (d.state == DecoState.GeneratedInactive)
                        {
                            removed++;
                            continue;
                        }

                        var block = d.bv.Block;
                        counts.TryGetValue(block, out var n);
                        counts[block] = n + 1;
                        standing++;
                    }
                }
            }

            var trees = counts.Where(p => p.Key is BlockModelTree).Sum(p => p.Value);
            var grown = counts.Where(p => ForestRecovery.IsGrownKind(p.Key)).Sum(p => p.Value);
            var table = new StringBuilder();
            foreach (var pair in counts.OrderByDescending(p => p.Value))
            {
                table.Append("\n  ").Append(pair.Value).Append(' ').Append(pair.Key.GetBlockName());
            }

            Tbm.Log.Out("Tree record census:" + table);
            return $"Tree record: {standing} entries standing on the whole map ({removed} removed), {trees} of them trees, {grown} grown oak or pine. "
                + $"Read in {clock.ElapsedMilliseconds} ms; the table by block is in the log.";
        }

        /// <summary>
        /// Holds the record against the real blocks in the loaded chunks near a spot: entries with no such block there, and tree blocks of a kind that
        /// should be listed with no entry.
        /// </summary>
        public static string Check(World world, Vector3i at, int chunks = 4)
        {
            int looked = 0, matched = 0, missing = 0, unlisted = 0;
            var example = "";
            var here = World.toChunkXZ(at.x);
            var there = World.toChunkXZ(at.z);
            for (var cx = here - chunks; cx <= here + chunks; cx++)
            {
                for (var cz = there - chunks; cz <= there + chunks; cz++)
                {
                    if (!(world.GetChunkSync(cx, cz) is Chunk chunk) || chunk.NeedsDecoration || chunk.InProgressDecorating)
                    {
                        continue;
                    }

                    looked++;
                    var listed = new HashSet<Vector3i>();
                    foreach (var d in InChunk(cx, cz))
                    {
                        var bv = chunk.GetBlock(World.toBlockXZ(d.pos.x), d.pos.y, World.toBlockXZ(d.pos.z));
                        listed.Add(d.pos);
                        if (!bv.ischild && bv.type == d.bv.type)
                        {
                            matched++;
                        }
                        else
                        {
                            missing++;
                            example = $" For example the record has {d.bv.Block.GetBlockName()} at {d.pos}, the world {bv.Block.GetBlockName()}.";
                        }
                    }

                    for (var x = 0; x < 16; x++)
                    {
                        for (var z = 0; z < 16; z++)
                        {
                            var y = chunk.GetTerrainHeight(x, z) + 1;
                            var bv = chunk.GetBlock(x, y, z);
                            var pos = new Vector3i(cx * 16 + x, y, cz * 16 + z);
                            if (!bv.isair && !bv.ischild && bv.Block.IsDistantDecoration && !listed.Contains(pos))
                            {
                                unlisted++;
                                example = $" For example {bv.Block.GetBlockName()} at {pos} is not in the record.";
                            }
                        }
                    }
                }
            }

            return $"Tree record against the world, {looked} chunks: {matched} entries match, {missing} have no such block, {unlisted} blocks are not listed.{example}";
        }
    }
}
