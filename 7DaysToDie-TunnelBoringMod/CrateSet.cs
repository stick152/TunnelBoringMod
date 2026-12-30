using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the drones treat as one crate: the storage block they were given, and, when that is part of the camp, the camp's other containers too.
    /// An item goes to a camp container that already holds some of it, so the player sorts the camp by putting one of a thing where it belongs.
    /// </summary>
    internal sealed class CrateSet
    {
        private readonly List<TEFeatureStorage> all = new List<TEFeatureStorage>();   // the given crate first

        /// <summary>Null when the block at <paramref name="pos"/> is no storage.</summary>
        internal static CrateSet At(World world, Vector3i pos)
        {
            var first = Tender.StorageAt(world, pos);
            if (first == null)
            {
                return null;
            }

            var set = new CrateSet();
            set.all.Add(first);
            if (Camp.Holds(pos))
            {
                foreach (var at in Camp.Cells)
                {
                    var other = at == pos ? null : Tender.StorageAt(world, at);
                    if (other != null)
                    {
                        set.all.Add(other);
                    }
                }
            }

            return set;
        }

        internal IEnumerable<ItemStackGrid> Grids
        {
            get
            {
                foreach (var s in all)
                {
                    yield return s.ItemGrid;
                }
            }
        }

        /// <summary>A player has one of them open: leave them all alone, so nothing lands in the wrong one.</summary>
        internal bool InUse { get { return all.Exists(Tender.InUse); } }

        internal bool Put(ItemStack add)
        {
            var holds = new bool[all.Count];
            for (var i = 0; i < all.Count; i++)
            {
                holds[i] = DroneTools.Count(all[i].ItemGrid, add.itemValue) > 0;
            }

            foreach (var i in CampMath.PutOrder(holds))
            {
                if (Tender.Put(all[i].ItemGrid, add))
                {
                    return true;
                }
            }

            return false;
        }

        internal int Take(ItemValue item, int n)
        {
            var took = 0;
            for (var i = 0; i < all.Count && took < n; i++)
            {
                took += Lumber.TakeFrom(all[i].ItemGrid, item, n - took);
            }

            return took;
        }

        internal void Changed()
        {
            foreach (var s in all)
            {
                s.Parent.SetModified();
                s.Parent.NotifyListeners();
            }
        }
    }
}
