using System;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The deployable shaft digger: an entity that keeps the item it was made from (quality, mod slots) through place and pick-up, like the survey station (see EntitySurveyStation). First slice:
    /// it registers in ShaftDiggers, so the laptop lists it, the map shows it and its panel and program work; it cannot run a job yet (jobs still need the console block). Tap activate opens its
    /// panel; hold it for the menu with Take. Turret behaviour is off (IsOn stays false).
    /// XML: &lt;property name="Class" value="TunnelBoringMod.EntityShaftDigger, TunnelBoringMod"/&gt; in entityclasses.xml.
    /// </summary>
    [Preserve]
    public class EntityShaftDigger : EntityTurret
    {
        private const string CmdProgram = "tbmDiggerProgram";

        /// <summary>The turret's only command is "take"; the digger opens its panel first (a tap on activate runs the first command, holding it opens the menu).</summary>
        public override void InitLocalActivationCommands(Action<EntityActivationCommand> _addCallback)
        {
            _addCallback(new EntityActivationCommand(CmdProgram, "electric_switch"));
            base.InitLocalActivationCommands(_addCallback);
        }

        public override void OnEntityActivated(EntityActivationCommand _command, EntityPlayerLocal _playerFocusing)
        {
            if (_command.commandId != CmdProgram)
            {
                base.OnEntityActivated(_command, _playerFocusing);
                return;
            }

            var known = ShaftDiggers.List.Count > 0 ? System.Linq.Enumerable.FirstOrDefault(ShaftDiggers.List, d => d.EntityId == entityId) : null;
            if (known == null)
            {
                GameManager.ShowTooltip(_playerFocusing, "This digger is not known here yet."); // a client has no registry yet
                return;
            }

            LaptopLink.OpenDiggerPanel(_playerFocusing, known.Id);
        }

        public override string GetActivationText()
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer();
            if (player == null)
            {
                return string.Empty;
            }

            var input = player.playerInput;
            var binding = input.Activate.GetBindingXuiMarkupString() + input.PermanentActions.Activate.GetBindingXuiMarkupString();
            var text = string.Format(Localization.Get("tbmShaftDiggerPrompt"), binding, Localization.Get("tbmShaftDiggerUnit"));
            var placed = RigBonus.Text(position, rotation.y);
            return placed.Length > 0 ? text + " (" + placed + ")" : text;
        }

        public override void OnAddedToWorld()
        {
            base.OnAddedToWorld();
            if (SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                ShaftDiggers.RegisterEntity(entityId, new Vector3i(position), "");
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

        // Unloading with its chunk keeps the registry entry (id, program, settings); only picking it up removes it.
        public override void OnCollectServer(int _playerId)
        {
            ShaftDiggers.UnregisterEntity(entityId);
            base.OnCollectServer(_playerId);
        }
    }
}
