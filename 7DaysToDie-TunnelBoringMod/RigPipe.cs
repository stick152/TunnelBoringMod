using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// The drill pipe of a deployable shaft digger. Tier 1 uses the ordinary metal pipe (resourceMetalPipe): one length for each metre the head goes down (or up), taken from the rig's storage
    /// as the head moves on, and given back to the storage when the job ends (done or aborted) or is replaced. A job that has no pipe left waits, like one that has no ladders.
    /// The count is BoreJob.PipeUsed (saved with the job).
    /// </summary>
    internal static class RigPipe
    {
        public const string Item = "resourceMetalPipe";

        public static ItemValue PipeItem()
        {
            return ItemClass.GetItem(Item);
        }

        /// <summary>How many lengths the storage holds.</summary>
        public static int Held(Bag bag)
        {
            var item = PipeItem();
            return bag == null || item == null ? 0 : bag.GetItemCount(item);
        }

        /// <summary>The pipe a shaft of this many metres needs (1 when the depth is not set).</summary>
        public static int Needed(int metres)
        {
            return metres > 0 ? metres : 1;
        }

        /// <summary>Makes sure the string in the hole is <paramref name="need"/> lengths long, taking what is missing from the rig's storage. False when the storage runs out.</summary>
        public static bool Pay(World world, BoreJob job, int need)
        {
            if (job.PipeUsed >= need)
            {
                return true;
            }

            var bag = world.GetEntity(job.MachineEntityId)?.bag;
            var item = PipeItem();
            if (bag == null || item == null)
            {
                return true; // no storage or no such item: free, as the other supplies are
            }

            while (job.PipeUsed < need)
            {
                if (bag.GetItemCount(item) < 1 || bag.DecItem(item, 1) != 1)
                {
                    return false;
                }

                job.PipeUsed++;
            }

            return true;
        }

        /// <summary>The job is over: the pipe comes back into the rig's storage; what does not fit goes into the owner's backpack, then drops beside the rig.</summary>
        public static void Return(World world, BoreJob job)
        {
            if (job.PipeUsed <= 0 || job.MachineEntityId == 0)
            {
                return;
            }

            var n = job.PipeUsed;
            job.PipeUsed = 0;
            var item = PipeItem();
            var rig = world.GetEntity(job.MachineEntityId);
            if (item == null || rig == null)
            {
                return;
            }

            var owner = world.GetEntity(job.OwnerEntityId) as EntityPlayerLocal;
            var stored = 0;
            var left = 0;
            for (var i = 0; i < n; i++)
            {
                if (rig.bag != null && rig.bag.AddItem(new ItemStack(item.Clone(), 1)))
                {
                    stored++;
                }
                else if (owner != null && owner.bag.AddItem(new ItemStack(item.Clone(), 1)))
                {
                    continue;
                }
                else
                {
                    left++;
                }
            }

            if (left > 0)
            {
                GameManager.Instance.ItemDropServer(new ItemStack(item.Clone(), left), rig.position + new Vector3(0f, 1f, 0f), new Vector3(0.3f, 0f, 0.3f), -1, Constants.cItemExplosionLifetime);
            }

            Tbm.Log.Out($"Job {job.Id}: {n} length(s) of pipe back: {stored} in the rig's storage, {left} dropped beside it, {n - stored - left} in the backpack");
        }
    }
}
