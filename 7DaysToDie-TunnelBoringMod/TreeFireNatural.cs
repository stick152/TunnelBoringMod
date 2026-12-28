using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// Fires that start on their own: a lit campfire beside something that burns, its sparks, and lightning (on trees, grass and roofs).
    /// Trader Protection applies as to any fire. Runs on the host.
    /// </summary>
    public static partial class TreeFire
    {
        public static bool Natural = true;          // saved with the player's settings

        private const float LookForFires = 3f;      // seconds between looks for lit campfires
        private const int CampfireChunks = 5;       // round each player
        private const double CampfireFlux = 20;     // kW/m2 on the block beside it (assumed): lights dry stuff, cloth and in time wood, never living grass
        private const double SparkSeconds = 240;    // a lit campfire throws a spark that finds fuel about this often, in still air (assumed)
        private const float Cloudy = 70f;           // the game's own cloud figure for thunder
        private const double StrikeLights = 0.3;    // and this share of strikes on something that burns set it alight (assumed; dead wood twice that)

        private static readonly List<Vector3i> Campfires = new List<Vector3i>();
        private static float nextLook;
        private static float nextStrike;

        private static void ClearNatural()
        {
            Campfires.Clear();
            nextLook = 0;
            nextStrike = 0;
        }

        /// <summary>Every frame: keeps the list of lit campfires and lets lightning fall.</summary>
        private static void Elements(World world)
        {
            GlobalSettings.EnsureLoaded();
            if (!Natural)
            {
                Campfires.Clear();
                nextStrike = 0;
                return;
            }

            if (Time.time >= nextLook || nextLook - Time.time > LookForFires)
            {
                nextLook = Time.time + LookForFires;
                FindCampfires(world);
            }

            // The first storm strike comes after a wait too.
            if (nextStrike <= 0 || nextStrike - Time.time > 120)
            {
                nextStrike = Time.time + StrikeWait();
            }
            else if (Time.time >= nextStrike)
            {
                nextStrike = Time.time + StrikeWait();
                var players = world.Players.list;
                if (WeatherManager.GetCloudThickness() >= Cloudy && players.Count > 0)
                {
                    var player = players[Roll.Next(players.Count)];
                    var angle = Roll.NextDouble() * Math.PI * 2;
                    var away = 30 + Roll.NextDouble() * 120;
                    Weather(world);
                    Strike(world, player.position + new Vector3((float)(Math.Cos(angle) * away), 0, (float)(Math.Sin(angle) * away)), false);
                }
            }
        }

        private static float StrikeWait()
        {
            return 45f + (float)Roll.NextDouble() * 75f;
        }

        private static void FindCampfires(World world)
        {
            Campfires.Clear();
            foreach (var player in world.Players.list)
            {
                var cx = World.toChunkXZ((int)Math.Floor(player.position.x));
                var cz = World.toChunkXZ((int)Math.Floor(player.position.z));
                for (var x = -CampfireChunks; x <= CampfireChunks; x++)
                {
                    for (var z = -CampfireChunks; z <= CampfireChunks; z++)
                    {
                        if (!(world.GetChunkSync(cx + x, cz + z) is Chunk chunk))
                        {
                            continue;
                        }

                        foreach (var entity in chunk.tileEntities.list)
                        {
                            if (entity is TileEntityWorkstation station && station.IsBurning)
                            {
                                var pos = entity.ToWorldPos();
                                var block = world.GetBlock(pos).Block;
                                // The chemistry station is the same class of block and has no open fire.
                                if (block is BlockCampfire && block.GetBlockName().IndexOf("campfire", StringComparison.OrdinalIgnoreCase) >= 0 && !Campfires.Contains(pos))
                                {
                                    Campfires.Add(pos);
                                }
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Once a second: what stands beside a lit campfire warms, and now and then a spark flies. Not below it: it sits in its own
        /// ring of stones.</summary>
        private static void Hearths(World world, float seconds)
        {
            foreach (var fire in Campfires)
            {
                for (var x = -1; x <= 1; x++)
                {
                    for (var z = -1; z <= 1; z++)
                    {
                        if (x != 0 || z != 0)
                        {
                            Touch(world, fire + new Vector3i(x, 0, z), CampfireFlux, false);
                        }
                    }
                }

                Touch(world, fire + new Vector3i(0, 1, 0), CampfireFlux, false);
                if (Roll.NextDouble() < seconds / SparkSeconds * (1 + 2 * windStrength) * FireMath.RainFactor(rain))
                {
                    Spark(world, fire);
                }
            }
        }

        private static void Spark(World world, Vector3i fire)
        {
            // Anywhere in calm air, a narrowing cone downwind as it blows harder.
            var angle = Math.Atan2(wind.y, wind.x) + (Roll.NextDouble() * 2 - 1) * Math.PI * (1 - 0.75 * windStrength);
            var away = 1.5 + Roll.NextDouble() * 2;
            var x = fire.x + (int)Math.Round(Math.Cos(angle) * away);
            var z = fire.z + (int)Math.Round(Math.Sin(angle) * away);
            if (Find(world, x, z, out var pos, out var name, out var fuel) && Math.Abs(pos.y - fire.y) <= 2
                && (fuel == FireMath.Fuel.DryGrass || fuel == FireMath.Fuel.Brush || (fuel == FireMath.Fuel.GreenGrass && UnderConifer(world, pos)))
                && Light(world, pos))
            {
                Tbm.Log.Out($"Fire: a campfire spark lit {name} at {pos.x}, {pos.y}, {pos.z}");
            }
        }

        /// <summary>Lightning at about this place: it finds the highest thing within a few blocks, flashes, thunders, and may set it alight.</summary>
        private static string Strike(World world, Vector3 near, bool surely)
        {
            var at = World.worldToBlockPos(near);
            var found = false;
            var target = at;
            var top = 0;
            var tree = false;
            var fuel = FireMath.Fuel.None;
            for (var x = at.x - 4; x <= at.x + 4; x++)
            {
                for (var z = at.z - 4; z <= at.z + 4; z++)
                {
                    if (world.GetChunkFromWorldPos(new Vector3i(x, 0, z)) == null)
                    {
                        continue;
                    }

                    int roof = world.GetHeight(x, z);
                    if (!found || roof > top)
                    {
                        found = true;
                        top = roof;
                        target = new Vector3i(x, roof, z);
                        tree = false;
                    }

                    if (Find(world, x, z, out var pos, out _, out var kind) && pos.y + Tall(world, pos) >= top)
                    {
                        top = pos.y + Tall(world, pos);
                        target = pos;
                        tree = true;
                        fuel = kind;
                    }
                }
            }

            if (!found)
            {
                return "No loaded ground there for lightning.";
            }

            var head = new Vector3(target.x + 0.5f, top, target.z + 0.5f);
            if (!GameManager.IsDedicatedServer)
            {
                Bolt(head);
                Thunder.Clap(head, world.GetPrimaryPlayer());
            }

            FireNet.Struck(head);

            var lit = false;
            var chance = surely ? 1 : StrikeLights * (tree && fuel == FireMath.Fuel.DeadWood ? 2 : 1);
            if (FireMath.RainFactor(rain) > 0 && Roll.NextDouble() < chance)
            {
                lit = tree ? Light(world, target) : BuildingFire.Burnable(world, target, out _) && BuildingFire.Take(world, target, 1);
                if (lit)
                {
                    wait = Math.Min(wait, 0.1f);
                }
            }

            var what = NameAt(world, target, out _);
            var said = $"Fire: lightning struck {what} at {target.x}, {target.y}, {target.z}{(lit ? " and set it alight" : "")}";
            Tbm.Log.Out(said);
            return said.Substring("Fire: ".Length) + ".";
        }

        private static void Bolt(Vector3 foot)
        {
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
            {
                return;
            }

            var root = new GameObject("TbmBolt");
            var line = root.AddComponent<LineRenderer>();
            var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            line.sharedMaterial = material;
            line.startColor = line.endColor = new Color(0.85f, 0.9f, 1f);
            line.startWidth = 1.2f;
            line.endWidth = 0.25f;
            const int Joints = 14;
            line.positionCount = Joints;
            var from = foot - Origin.position;
            for (var i = 0; i < Joints; i++)
            {
                var up = 1f - (float)i / (Joints - 1);      // from the clouds down
                var sway = up * (1 - up) * 24f;
                line.SetPosition(i, from + new Vector3(((float)Roll.NextDouble() - 0.5f) * sway, up * 120f, ((float)Roll.NextDouble() - 0.5f) * sway));
            }

            UnityEngine.Object.Destroy(root, 0.3f);
            UnityEngine.Object.Destroy(material, 0.4f);
        }

        private static string NaturalStatus()
        {
            return Natural
                ? $"Natural fires on: {Campfires.Count} lit campfires near, cloud {WeatherManager.GetCloudThickness():0} of the {Cloudy:0} lightning needs."
                : "Natural fires off.";
        }
    }
}
