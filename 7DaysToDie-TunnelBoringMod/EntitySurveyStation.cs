using System;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The survey station: a deployed entity that keeps the item it was made from (quality, mod slots, the battery in them) through place and pick-up, the way the game's junk turrets and drones
    /// do (OriginalItemValue, handed back on pick-up). For now it is the junk sledge turret under our class name: the vanilla spawn action, saving and sync come with EntityTurret, and the
    /// turret behaviour is switched off (IsOn stays false). Tap activate reads (see SurveyStations); hold it for the menu with Take. The battery is the laptop's mod, modFbBattery, fitted
    /// to the item before it is placed (a placed turret has no menu), so changing it means picking the station up.
    /// XML: &lt;property name="Class" value="TunnelBoringMod.EntitySurveyStation, TunnelBoringMod"/&gt; in entityclasses.xml.
    /// </summary>
    [Preserve]
    public class EntitySurveyStation : EntityTurret
    {
        public const string BatteryMod = "modFbBattery";
        private const string CmdRead = "tbmStationRead";

        /// <summary>The battery mod fitted to this station's item, or null.</summary>
        public ItemValue Battery()
        {
            var iv = OriginalItemValue;
            for (var i = 0; iv != null && i < iv.ModificationCount; i++)
            {
                var m = iv.GetModification(i);
                if (m != null && !m.IsEmpty() && m.ItemClass?.Name == BatteryMod)
                {
                    return m;
                }
            }

            return null;
        }

        /// <summary>The turret's only command is "take"; the station reads first: a tap on activate runs the first command, holding it opens the menu (XUiC_Radial).</summary>
        public override void InitLocalActivationCommands(Action<EntityActivationCommand> _addCallback)
        {
            _addCallback(new EntityActivationCommand(CmdRead, "electric_switch"));
            base.InitLocalActivationCommands(_addCallback);
        }

        public override void OnEntityActivated(EntityActivationCommand _command, EntityPlayerLocal _playerFocusing)
        {
            if (_command.commandId != CmdRead)
            {
                base.OnEntityActivated(_command, _playerFocusing);
                return;
            }

            GameManager.ShowTooltip(_playerFocusing, SurveyStations.Start(this, _playerFocusing));
            var plan = SurveyStations.PlanNear(position);
            if (plan != null && FieldbookCore.Laptop.Holds(_playerFocusing))
            {
                FieldbookCore.Laptop.Open("surveys", plan, _playerFocusing); // holding the laptop: show the survey being read
            }
        }

        /// <summary>The turret's prompt says only "Pick up Turret"; ours names the station.</summary>
        public override string GetActivationText()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer();
            if (player == null)
            {
                return string.Empty;
            }

            var input = player.playerInput;
            var binding = input.Activate.GetBindingXuiMarkupString() + input.PermanentActions.Activate.GetBindingXuiMarkupString();
            var text = string.Format(Localization.Get("tbmSurveyStationPrompt"), binding, Localization.Get("tbmSurveyStation"));
            var placed = SurveyStations.PlacementText(position);
            return placed.Length > 0 ? text + " (" + placed + ")" : text;
        }

        public override void OnAddedToWorld()
        {
            base.OnAddedToWorld();
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                SurveyStations.Register(this);
            }
        }

        public override void OnUpdateEntity()
        {
            base.OnUpdateEntity();

            // Not a gun: the turret code turns itself on to hunt, so keep it off every update.
            IsOn = false;
            if (Laser != null && Laser.gameObject.activeSelf)
            {
                Laser.gameObject.SetActive(false);
            }
        }

        public override void OnEntityUnload()
        {
            SurveyStations.Unregister(entityId);
            base.OnEntityUnload();
        }

        public override void OnCollectServer(int _playerId)
        {
            SurveyStations.Unregister(entityId);
            base.OnCollectServer(_playerId);
        }
    }
}
