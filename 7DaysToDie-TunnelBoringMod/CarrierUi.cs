using System;
using HarmonyLib;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>Marks which vehicles are TBM carriers and gives them the "TBM Program" interaction that opens our window.</summary>
    public static class CarrierInfo
    {
        public const string EntityName = "vehicleTbmCarrier";
        public const string Command = "tbm";

        public static bool IsCarrier(EntityVehicle v)
        {
            if (v == null)
            {
                return false;
            }

            EntityClass ec;
            return EntityClass.list.TryGetValue(v.entityClass, out ec) && ec.entityClassName == EntityName;
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "InitLocalActivationCommands")]
    public static class CarrierCommandsPatch
    {
        public static void Postfix(EntityVehicle __instance, Action<EntityActivationCommand> _addCallback)
        {
            if (CarrierInfo.IsCarrier(__instance))
            {
                _addCallback(new EntityActivationCommand(CarrierInfo.Command, "electric_switch"));
            }
        }
    }

    [HarmonyPatch(typeof(EntityVehicle), "OnEntityActivated")]
    public static class CarrierActivatedPatch
    {
        public static bool Prefix(EntityVehicle __instance, EntityActivationCommand _command, EntityPlayerLocal _playerFocusing)
        {
            if (_command.commandId != CarrierInfo.Command || !CarrierInfo.IsCarrier(__instance))
            {
                return true;
            }

            LaptopLink.OpenCarrierPanel(_playerFocusing, __instance.entityId);
            return false;
        }
    }
}
