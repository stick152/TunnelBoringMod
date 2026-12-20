using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// <c>tbm heat</c>: reads the game's heat map (AIDirector chunk data) around the player, to measure what a chainsaw, a drone or a build job adds. Heat cells are 5 x 5 chunks (80 m).
    /// Reads only. Activity at or above 25 in a ready cell sends a scout horde; the numbers are after the game's own sensitivity modifier.
    /// </summary>
    internal static class HeatReader
    {
        public static string Command(List<string> p)
        {
            var world = GameManager.Instance.World;
            var me = world != null ? world.GetPrimaryPlayer() : null;
            var dir = world != null ? world.aiDirector : null;
            if (me == null || dir == null || dir.chunkEventComponent == null)
            {
                return "No player or no AI director (the game has to be the server).";
            }

            float sens;
            if (p.Count > 2 && p[1].ToLowerInvariant() == "sens" && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sens))
            {
                AIDirector.HeatMapSensitivityModifier = sens;
                return "Heat map sensitivity set to " + sens + " for this session only (the save's own world option reloads next time; 0 = disabled, 1 = default).";
            }

            var comp = dir.chunkEventComponent;
            var sb = new StringBuilder();
            sb.Append("Heat map ").Append(GameStats.GetBool(EnumGameStats.ZombieHordeMeter) ? "on" : "OFF (ZombieHordeMeter)").Append(", spawn enemies ").Append(GameStats.GetBool(EnumGameStats.IsSpawnEnemies)).Append(", sensitivity ").Append(AIDirector.HeatMapSensitivityModifier.ToString("0.00")).Append(", blood moon ").Append(dir.BloodMoonComponent.BloodMoonActive).Append(", active cells ").Append(comp.GetActiveCount()).Append(". Spawn threshold 25.\n");
            var here = new Vector3i(Mathf.FloorToInt(me.position.x), 0, Mathf.FloorToInt(me.position.z));
            var found = false;
            for (var dz = -1; dz <= 1; dz++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    var at = new Vector3i(here.x + dx * 80, 0, here.z + dz * 80);
                    var data = comp.GetChunkDataFromPosition(at, false);
                    if (data == null)
                    {
                        continue;
                    }

                    found = true;
                    sb.Append(dx == 0 && dz == 0 ? "HERE " : "     ").Append("cell offset (").Append(dx).Append(",").Append(dz).Append(") activity ").Append(data.ActivityLevel.ToString("0.0")).Append(", cooldown ").Append(data.cooldownDelay.ToString("0")).Append(" s, events ").Append(data.EventCount);
                    for (var i = 0; i < data.EventCount; i++)
                    {
                        var e = data.GetEvent(i);
                        sb.Append("\n        ").Append(e.EventType).Append(" value ").Append(e.Value.ToString("0.0")).Append(" for ").Append(e.Duration.ToString("0")).Append(" s at ").Append(e.Position);
                    }

                    sb.Append("\n");
                }
            }

            if (!found)
            {
                sb.Append("No heat recorded in the 3 x 3 cells around you.");
            }

            return sb.ToString().TrimEnd();
        }
    }
}
