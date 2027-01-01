using System.Collections.Generic;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the drones treat as one crate: the storage block they were given, and, when that is part of the camp, the camp's other containers and its parked flatbed's storage too.
    /// An item goes to a camp container that already holds some of it, so the player sorts the camp by putting one of a thing where it belongs.
    /// </summary>
    internal sealed class CrateSet
    {
        private readonly List<TEFeatureStorage> all = new List<TEFeatureStorage>();   // the given crate first
        private readonly List<ItemStackGrid> grids = new List<ItemStackGrid>();       // their contents, and the flatbed's behind the given crate's
        private EntityVehicle truck;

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

            foreach (var s in set.all)
            {
                set.grids.Add(s.ItemGrid);
            }

            set.truck = Camp.Holds(pos) ? Camp.Truckbed(world) : null;
            if (set.truck != null)
            {
                set.grids.Insert(1, set.truck.bag.ItemGrid);
            }

            return set;
        }

        internal IEnumerable<ItemStackGrid> Grids { get { return grids; } }

        /// <summary>A player has one of them open: leave them all alone, so nothing lands in the wrong one.</summary>
        internal bool InUse { get { return all.Exists(Tender.InUse) || truck != null && LockManager.Instance != null && LockManager.Instance.IsLockedServer(truck, 0); } }

        internal bool Put(ItemStack add)
        {
            var holds = new bool[grids.Count];
            for (var i = 0; i < grids.Count; i++)
            {
                holds[i] = DroneTools.Count(grids[i], add.itemValue) > 0;
            }

            foreach (var i in CampMath.PutOrder(holds))
            {
                if (Tender.Put(grids[i], add))
                {
                    return true;
                }
            }

            return false;
        }

        internal int Take(ItemValue item, int n)
        {
            var took = 0;
            for (var i = 0; i < grids.Count && took < n; i++)
            {
                took += Lumber.TakeFrom(grids[i], item, n - took);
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

            if (truck != null)
            {
                truck.bag.onBackpackChanged();
            }
        }
    }
}
