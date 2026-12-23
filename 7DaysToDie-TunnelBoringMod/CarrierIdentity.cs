namespace TunnelBoringMod
{
    /// <summary>
    /// Which carrier this is, across pickup and placing again (the entity id changes then). A random number kept in the metadata of the vehicle's
    /// item: it goes into the inventory and back with the carrier, and a newly crafted or spawned carrier has none yet, so it starts with no past.
    /// </summary>
    internal static class CarrierIdentity
    {
        private const string Key = "tbmSerial";
        private static readonly System.Random Numbers = new System.Random();

        /// <summary>The serial of the carrier with this entity id, given on first ask; 0 when there is no such vehicle loaded.</summary>
        public static int Serial(int entityId)
        {
            var world = GameManager.Instance != null ? GameManager.Instance.World : null;
            var item = (world?.GetEntity(entityId) as EntityVehicle)?.GetVehicle()?.itemValue;
            if (item == null)
            {
                return 0;
            }

            int serial;
            if (!item.TryGetMetadata(Key, out serial) || serial == 0)
            {
                serial = Numbers.Next(1, int.MaxValue);
                item.SetMetadata(Key, serial);
            }

            return serial;
        }
    }
}
