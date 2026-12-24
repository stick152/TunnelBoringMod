using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fieldbook
{
    /// <summary>
    /// Tests that run inside the real game (real item registry, real XML with this mod's patches, real item values and power code): start the game with the launch
    /// argument <c>-fbselftest</c> (Scripts\run-selftest.ps1 does it, headless) and the results are written to the log as <c>SELFTEST</c> lines, then the game quits.
    /// What does not need the game is tested without it, in Fieldbook.Tests.
    /// </summary>
    internal static class FbSelfTest
    {
        private const string Arg = "fbselftest";
        private static int passed, failed;

        public static bool Requested => GameUtils.GetLaunchArgument(Arg) != null;

        private sealed class Check
        {
            public string Name;
            public Action Run;
        }

        private static void Expect(bool ok, string what)
        {
            if (!ok)
            {
                throw new Exception(what);
            }
        }

        private static void Near(float want, float got, float tol, string what)
        {
            Expect(Mathf.Abs(want - got) <= tol, what + ": wanted " + want + ", got " + got);
        }

        private static ItemValue Item(string name, int quality)
        {
            var cls = ItemClass.GetItemClass(name);
            Expect(cls != null, "item class " + name + " is not loaded");
            return new ItemValue(cls.Id) { Quality = (ushort)quality };
        }

        private static ItemValue LaptopWith(ItemValue battery)
        {
            var laptop = Item(FbShell.ItemName, 1);
            if (laptop.modifications == null)
            {
                laptop.modifications = new ItemValue[4];
            }

            for (var i = 0; i < laptop.modifications.Length; i++)
            {
                laptop.modifications[i] = ItemValue.None.Clone();
            }

            laptop.modifications[0] = battery;
            return laptop;
        }

        private static TileEntityPowerSource BankWith(params ItemValue[] batteries)
        {
            var stacks = new ItemStack[6];
            for (var i = 0; i < stacks.Length; i++)
            {
                stacks[i] = i < batteries.Length ? new ItemStack(batteries[i], 1) : ItemStack.Empty.Clone();
            }

            Chunk none = null;
            var te = new TileEntityPowerSource(none);
            var power = new PowerBatteryBank();
            power.SetSlots(stacks);
            te.PowerItem = power;
            te.PowerItemType = PowerItem.PowerItemTypes.BatteryBank;
            return te;
        }

        private static float Left(TileEntityPowerSource bank, int slot)
        {
            var v = bank.ItemSlots[slot].itemValue;
            return v.MaxUseTimes - v.UseTimes;
        }

        private static readonly List<Check> Checks = new List<Check>
        {
            new Check
            {
                Name = "Max Skill Tree sets every attribute, perk, book and crafting skill to its maximum",
                Run = () =>
                {
                    var cls = ItemClass.GetItemClass("adminTbmAllSkillsBook");
                    Expect(cls != null, "adminTbmAllSkillsBook is missing");
                    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var group in cls.Effects.EffectGroups)
                    {
                        foreach (var effect in group.GetTriggeredEffects(MinEventTypes.onSelfPrimaryActionEnd))
                        {
                            var level = effect as MinEventActionSetProgressionLevel;
                            Expect(level != null && level.level == -1, "an effect is not SetProgressionLevel to the maximum");
                            Expect(Progression.ProgressionClasses.ContainsKey(level.progressionName), "unknown progression: " + level.progressionName);
                            set.Add(level.progressionName);
                        }
                    }

                    foreach (var p in Progression.ProgressionClasses.Values)
                    {
                        if (p.IsAttribute && p.MaxLevel > 0 || p.IsPerk || p.IsBook || p.IsCrafting)
                        {
                            Expect(set.Contains(p.Name), "not set by the item: " + p.Name);
                        }
                    }
                }
            },
            new Check
            {
                Name = "the test bundles are Dev items in the creative menu and everything in them exists, one count each",
                Run = () =>
                {
                    var shown = new List<ItemClass>();
                    ItemClass.GetItemsAndBlocks(shown, _bShowUserHidden: true);
                    foreach (var name in new[] { "adminTbmRadioBatteryBundle", "adminTbmAutopilotBundle", "adminTbmFreshStartBundle", "adminTbmDroneToolsBundle", "adminTbmSuppliesBundle" })
                    {
                        var cls = ItemClass.GetItemClass(name);
                        Expect(cls != null, name + " is missing");
                        Expect(cls.CreativeMode == EnumCreativeMode.Dev && shown.Contains(cls), name + " would not show in the creative menu with the dev toggle");
                        var open = cls.Actions[0] as ItemActionOpenBundle;
                        Expect(open != null, name + " has no OpenBundle action");
                        Expect(open.CreateItem.Length == open.CreateItemCount.Length, name + ": " + open.CreateItem.Length + " items, " + open.CreateItemCount.Length + " counts");
                        for (var i = 0; i < open.CreateItem.Length; i++)
                        {
                            var item = ItemClass.GetItemClass(open.CreateItem[i]);
                            Expect(item != null, name + " lists an unknown item: " + open.CreateItem[i]);
                            // the count is the tier for an item with quality, else the size of one stack
                            var count = int.Parse(open.CreateItemCount[i]);
                            var most = item.HasQuality ? 6 : item.Stacknumber.Value;
                            Expect(count >= 1 && count <= most, name + ": " + open.CreateItem[i] + " count " + count + " is over " + most);
                        }
                    }
                }
            },
            new Check
            {
                Name = "our item_modifiers patch loaded: modFbBattery is a modifier for the laptop",
                Run = () =>
                {
                    var cls = ItemClass.GetItemClass(LaptopPower.Battery) as ItemClassModifier;
                    Expect(cls != null, "modFbBattery is missing or not an ItemClassModifier");
                    Expect(cls.MaxModsAllowed == 1, "MaxModsAllowed is " + cls.MaxModsAllowed);
                    Expect(cls.Type == ItemClassModifier.ModifierTypes.Attachment, "the battery must be type attachment or it cannot be taken out of the laptop (type is " + cls.Type + ")");
                    Expect(ItemClass.GetItemClass(FbShell.ItemName).HasAnyTags(cls.InstallableTags), "the laptop does not match the battery's installable tags");
                }
            },
            new Check
            {
                Name = "modFbRadio is a one-per-laptop modifier that shows quality, and the laptop reads its tier (0 with none)",
                Run = () =>
                {
                    var cls = ItemClass.GetItemClass(LaptopSignal.Radio) as ItemClassModifier;
                    Expect(cls != null, "modFbRadio is missing or not an ItemClassModifier");
                    Expect(cls.MaxModsAllowed == 1, "MaxModsAllowed is " + cls.MaxModsAllowed);
                    Expect(cls.Type == ItemClassModifier.ModifierTypes.Attachment, "the radio must be type attachment or it cannot be taken out of the laptop (type is " + cls.Type + ")");
                    Expect(ItemClass.GetItemClass(FbShell.ItemName).HasAnyTags(cls.InstallableTags), "the laptop does not match the radio's installable tags");
                    var laptop = Item(FbShell.ItemName, 1);
                    Expect(LaptopSignal.TierOf(laptop) == 0, "an empty laptop should read tier 0, got " + LaptopSignal.TierOf(laptop));
                    for (var q = 1; q <= 6; q++)
                    {
                        laptop.SetModification(1, Item(LaptopSignal.Radio, q));
                        Expect(LaptopSignal.TierOf(laptop) == q, "a quality " + q + " module should read tier " + q + ", got " + LaptopSignal.TierOf(laptop));
                    }
                }
            },
            new Check
            {
                Name = "the laptop item has 4 mod slots",
                Run = () => Expect(Item(FbShell.ItemName, 1).ModificationCount == 4, "mod slots: " + Item(FbShell.ItemName, 1).ModificationCount)
            },
            new Check
            {
                Name = "BatteryMath capacity equals the real carBattery DegradationMax in every tier (drift guard)",
                Run = () =>
                {
                    for (var q = 1; q <= 6; q++)
                    {
                        Near(Item("carBattery", q).MaxUseTimes, BatteryMath.Capacity(q), 1f, "tier " + q);
                    }
                }
            },
            new Check
            {
                Name = "our battery and radio modules are tiered (colour and number), and the battery bar capacity follows the tier",
                Run = () =>
                {
                    foreach (var n in new[] { LaptopPower.Battery, LaptopSignal.Radio })
                    {
                        Expect(ItemClass.GetItemClass(n).HasQuality, n + " has no tiered effect group, so it would stay tier 1 with no colour");
                    }

                    for (var q = 1; q <= 6; q++)
                    {
                        Near(Item(LaptopPower.Battery, q).MaxUseTimes, BatteryMath.Capacity(q), 1f, "battery bar capacity, tier " + q);
                    }
                }
            },
            new Check
            {
                Name = "a fresh laptop battery is full, and runs for its minutes",
                Run = () =>
                {
                    var battery = Item(LaptopPower.Battery, 1);
                    var laptop = LaptopWith(battery);
                    Near(1f, LaptopPower.Level(laptop), 0.001f, "level of a new battery");
                    for (var t = 0; t < 30 * 60 - 1; t++)
                    {
                        Expect(!LaptopPower.Drain(laptop, 1f), "went flat early at " + t + " s");
                    }

                    Expect(LaptopPower.Drain(laptop, 2f), "not flat after 30 minutes");
                    Near(0f, LaptopPower.Level(laptop), 0.001f, "level when flat");
                }
            },
            new Check
            {
                Name = "play-test scenario: recharge at 2%, run flat, short recharge, nothing left",
                Run = () =>
                {
                    var laptop = LaptopWith(Item(LaptopPower.Battery, 1));
                    var battery = LaptopPower.FindBattery(laptop);
                    var bank = BankWith(Item("carBattery", 1));
                    var bankFull = Left(bank, 0);

                    LaptopPower.Drain(laptop, 30f * 60f * 0.98f); // run to 2%
                    Near(0.02f, LaptopPower.Level(laptop), 0.002f, "level after running to 2%");

                    var moved = LaptopCharge.Transfer(battery, bank); // first recharge, plenty in the bank
                    Near(1f, LaptopPower.Level(laptop), 0.001f, "level after the first recharge");
                    Near(bankFull * 0.98f, moved, bankFull * 0.003f, "charge moved");
                    Near(bankFull * 0.02f, Left(bank, 0), bankFull * 0.003f, "charge left in the bank");

                    LaptopPower.Drain(laptop, 30f * 60f * 2f); // run it flat
                    Near(0f, LaptopPower.Level(laptop), 0.001f, "level when flat");

                    moved = LaptopCharge.Transfer(battery, bank); // a full recharge needed, the bank holds 2%
                    Near(0.02f, LaptopPower.Level(laptop), 0.002f, "level after the short recharge");
                    Near(0f, Left(bank, 0), 1f, "bank is empty");
                    Expect(LaptopCharge.Transfer(battery, bank) == 0f, "an empty bank still gave charge");
                }
            },
            new Check
            {
                Name = "recharge draws from several car batteries in turn and leaves the unused ones alone",
                Run = () =>
                {
                    var laptop = LaptopWith(Item(LaptopPower.Battery, 1));
                    var battery = LaptopPower.FindBattery(laptop);
                    var bank = BankWith(Item("carBattery", 1), Item("carBattery", 1), Item("carBattery", 1));
                    var each = Left(bank, 0);

                    LaptopPower.Drain(laptop, 30f * 60f); // flat: needs a whole battery's worth
                    LaptopCharge.Transfer(battery, bank);
                    Near(1f, LaptopPower.Level(laptop), 0.001f, "level after charging");
                    Near(0f, Left(bank, 0), 1f, "first bank battery emptied");
                    Near(each, Left(bank, 1), 1f, "second bank battery untouched");
                    Near(each, Left(bank, 2), 1f, "third bank battery untouched");
                }
            },
            new Check
            {
                Name = "wild oak and pine have their growth chain; the largest sizes and the placeholder helpers have none",
                Run = () =>
                {
                    Expect(NextPlant("treeOakSml01") == "treeOakMed01", "small oak grows to medium");
                    Expect(NextPlant("treeMountainPine27m") == "treeMountainPine41m", "27 m mountain pine grows to 41 m");
                    Expect(NextPlant("treeWinterPine19m") == "treeWinterPine28m", "19 m winter pine grows to 28 m");
                    foreach (var name in new[] { "treeOakLrg01", "treeMountainPine41m", "treeWinterPine28m", "treeSmallRandomHelper", "treeMediumRandomHelper", "treeLargeRandomHelper" })
                    {
                        Expect(NextPlant(name) == null, name + " must not grow, but has Next " + NextPlant(name));
                    }

                    Expect(Block.GetBlockByName("treeOakSml01").IsRandomlyTick, "a wild oak is ticked");
                }
            },
            new Check
            {
                Name = "planted mushrooms have the chain the wasteland cleanup expects, and the radiated one does not grow",
                Run = () =>
                {
                    Expect(NextPlant("plantedMushroom1") == "plantedMushroom2", "sprout grows");
                    Expect(NextPlant("plantedMushroom2") == "plantedMushroom3HarvestPlayer", "growing mushroom ripens");
                    Expect(NextPlant("mushroomRadiated02") == null, "a radiated mushroom must not grow");
                    foreach (var name in new[] { "terrForestGround", "terrDestroyedGrass", "terrDestroyedStone" })
                    {
                        Expect(Block.GetBlockByName(name) != null, "block " + name + " is not loaded");
                    }
                }
            },
            new Check
            {
                Name = "self-sown saplings load and do not grow on the game's own timer",
                Run = () =>
                {
                    foreach (var name in new[] { "tbmSownOak1m", "tbmSownOak8m", "tbmSownPine1m" })
                    {
                        Expect(Block.GetBlockByName(name) is BlockModelTree, name + " is not loaded as a tree");
                        Expect(NextPlant(name) == null, name + " must not grow, but has Next " + NextPlant(name));
                    }
                }
            },
            new Check
            {
                Name = "every vanilla block the forest cycle places or looks for is loaded",
                Run = () =>
                {
                    foreach (var name in new[] { "treePineBurntLrg", "treePineBurntMed", "treePineBurntFullMed", "treeBurntMaple01", "treeDeadTree01", "treeMountainPineDry21m", "treeStump",
                        "treeAzalea", "treeJuniper4m", "treeDeadPineLeaf", "treeBrownGrassDiagonal", "treeTallGrassDiagonal", "treeShortGrass", "terrForestGround", "terrBurntForestGround" })
                    {
                        Expect(Block.GetBlockByName(name) != null, "block " + name + " is not loaded");
                    }
                }
            },
        };

        private static string NextPlant(string block)
        {
            var b = Block.GetBlockByName(block);
            Expect(b != null, "block " + block + " is not loaded");
            return b.Properties.Classes.ContainsKey("PlantGrowing") && b.Properties.Classes["PlantGrowing"].Values.ContainsKey("Next")
                ? b.Properties.Classes["PlantGrowing"].Values["Next"]
                : null;
        }

        private static bool started;

        /// <summary>
        /// Called every frame when the tests were asked for. The game stops at its "Ready to spawn?" prompt and waits for a click, so this does not wait for the spawn:
        /// it runs as soon as the item registry is loaded (the world's XML is loaded by then), which is all the checks need.
        /// </summary>
        public static void Tick()
        {
            if (started || !(ItemClass.GetItemClass(LaptopPower.Battery) is ItemClassModifier) || ItemClass.GetItemClass("carBattery") == null || !WorldStaticData.LoadAllXmlsCoComplete)
            {
                return;
            }

            started = true;
            RunAndQuit();
        }

        /// <summary>Runs every check, logs one SELFTEST line each and a total, then quits the game.</summary>
        public static void RunAndQuit()
        {
            Fb.Log.Out("SELFTEST start (" + Checks.Count + " checks)");
            foreach (var c in Checks)
            {
                try
                {
                    c.Run();
                    passed++;
                    Fb.Log.Out("SELFTEST PASS " + c.Name);
                }
                catch (Exception e)
                {
                    failed++;
                    var inner = e.InnerException ?? e;
                    Fb.Log.Out("SELFTEST FAIL " + c.Name + " :: " + inner.GetType().Name + ": " + inner.Message + " @ " + (inner.StackTrace ?? "").Split('\n')[0].Trim());
                }
            }

            Fb.Log.Out("SELFTEST DONE passed=" + passed + " failed=" + failed);
            Application.Quit(failed == 0 ? 0 : 1);
        }
    }
}
