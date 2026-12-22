using System;
using System.Collections.Generic;
using System.IO;
using TunnelBoringMod;
using Xunit;

public class SurveyStoreTests
{
    private static Survey.Run R(int y0, int y1, HazardKind kind, byte ore = 0, bool probable = false)
    {
        return new Survey.Run { Y0 = y0, Y1 = y1, Kind = kind, Ore = ore, Probable = probable };
    }

    private static void Set(SurveyStore s, int x, int z, params Survey.Run[] runs)
    {
        s.Set(x, z, runs, runs.Length);
    }

    private static string Text(SurveyStore s, int x, int z)
    {
        ColumnRuns runs;
        if (!s.TryGetValue(x, z, out runs))
        {
            return "";
        }

        var parts = new List<string>();
        foreach (var r in runs)
        {
            parts.Add($"{r.Kind}.{r.Ore}{(r.Probable ? "p" : "")}:{r.Y0}-{r.Y1}");
        }

        return string.Join(" ", parts);
    }

    [Fact]
    public void Columns_of_a_chunk_stay_apart_as_they_grow_shrink_and_go()
    {
        // random changes against a plain dictionary, with negative coordinates
        var store = new SurveyStore();
        var model = new Dictionary<(int, int), Survey.Run[]>();
        var random = new Random(1);
        for (var step = 0; step < 20000; step++)
        {
            int x = random.Next(-40, 8), z = random.Next(-8, 24);
            var runs = new Survey.Run[random.Next(0, 5)];
            for (var i = 0; i < runs.Length; i++)
            {
                var kind = (HazardKind)random.Next(1, 5);
                runs[i] = R(i * 50, i * 50 + random.Next(0, 40), kind, kind == HazardKind.Ore ? (byte)random.Next(0, 6) : (byte)0, random.Next(2) == 0);
            }

            store.Set(x, z, runs, runs.Length);
            if (runs.Length == 0) model.Remove((x, z));
            else model[(x, z)] = runs;
        }

        Assert.Equal(model.Count, store.Count);
        var kinds = new int[SurveyStore.KindSlots];
        var ores = new int[SurveyStore.OreSlots];
        foreach (var kv in model)
        {
            ColumnRuns held;
            Assert.True(store.TryGetValue(kv.Key.Item1, kv.Key.Item2, out held));
            Assert.Equal(kv.Value.Length, held.Count);
            for (var i = 0; i < held.Count; i++)
            {
                Assert.Equal(kv.Value[i], held[i]);
                kinds[(int)held[i].Kind] += held[i].Y1 - held[i].Y0 + 1;
                if (held[i].Kind == HazardKind.Ore) ores[held[i].Ore] += held[i].Y1 - held[i].Y0 + 1;
            }
        }

        Assert.Equal(kinds, store.Kinds);
        Assert.Equal(ores, store.Ores);

        foreach (var b in new List<SurveyStore.Block>(store.Blocks))
        {
            store.RemoveChunk(b.Cx, b.Cz);
        }

        Assert.Equal(0, store.Count);
        Assert.Equal(new int[SurveyStore.KindSlots], store.Kinds);
        Assert.Equal(new int[SurveyStore.OreSlots], store.Ores);
    }

    [Fact]
    public void Lines_are_written_as_before_and_read_back()
    {
        var store = new SurveyStore();
        Set(store, -3, 20, R(4, 9, HazardKind.Void), R(10, 10, HazardKind.Ore, 2), R(200, 255, HazardKind.Ore, 0), R(30, 31, HazardKind.Water, 0, true));
        var w = new StringWriter();
        store.WriteColumns(w);
        Assert.Equal("C\t-3\t20\t1:4-9\t4.2:10-10\t4:200-255\t3.0.1:30-31\n", w.ToString());

        var back = new SurveyStore();
        back.ReadColumnLine(w.ToString().TrimEnd('\n').Split('\t'));
        Assert.Equal(Text(store, -3, 20), Text(back, -3, 20));
    }

    [Fact]
    public void A_snapshot_does_not_change_with_the_store()
    {
        var store = new SurveyStore();
        Set(store, 1, 1, R(4, 9, HazardKind.Ore, 1));
        var copy = store.Snapshot();
        store.MarkOre(true);
        Set(store, 1, 2, R(4, 9, HazardKind.Void));
        Set(store, 1, 1);
        Assert.Equal("Ore.1:4-9", Text(copy, 1, 1));
        Assert.Equal("", Text(copy, 1, 2));
        Assert.Equal(1, copy.Count);
        Assert.Equal(6, copy.Kinds[(int)HazardKind.Ore]);
    }

    [Fact]
    public void Ground_cells_are_written_in_runs_with_negative_rows_in_order()
    {
        Func<int, int, long> key = (gx, gz) => ((long)gx << 32) ^ (uint)gz;
        var ground = new[]
        {
            new KeyValuePair<long, int>(key(2, 0), 40),
            new KeyValuePair<long, int>(key(-1, 5), 30),
            new KeyValuePair<long, int>(key(2, -1), 39),
            new KeyValuePair<long, int>(key(2, 7), 41),
        };
        var w = new StringWriter();
        SurveyStore.WriteGround(w, ground);
        Assert.Equal("G\t-1\t5\t30\nG\t2\t-1\t39,40\nG\t2\t7\t41\n", w.ToString());
    }
}
