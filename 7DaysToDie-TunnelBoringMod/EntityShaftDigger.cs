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
        private const string CmdStorage = "tbmDiggerStorage";

        /// <summary>Slots in the rig's storage (one row; the game's storage window lays them out). What it digs and the buried caches it breaks into go here first.</summary>
        public const int StorageSlots = 24;

        /// <summary>The turret's only command is "take"; the digger opens its panel first (a tap on activate runs the first command, holding it opens the menu).</summary>
        public override void InitLocalActivationCommands(Action<EntityActivationCommand> _addCallback)
        {
            _addCallback(new EntityActivationCommand(CmdProgram, "electric_switch"));
            _addCallback(new EntityActivationCommand(CmdStorage, "loot_sack"));
            base.InitLocalActivationCommands(_addCallback);
        }

        public override void OnEntityActivated(EntityActivationCommand _command, EntityPlayerLocal _playerFocusing)
        {
            if (_command.commandId == CmdStorage)
            {
                OpenStorage(_playerFocusing);
                return;
            }

            if (_command.commandId != CmdProgram)
            {
                if (_command.commandId == "take" && SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
                {
                    var why = PackedCargo.RigRefusal(this); // a joined player's pick-up is checked when it reaches the server
                    if (why != null)
                    {
                        GameManager.ShowTooltip(_playerFocusing, why, string.Empty, "ui_denied");
                        return;
                    }
                }

                base.OnEntityActivated(_command, _playerFocusing);
                return;
            }

            var known = System.Linq.Enumerable.FirstOrDefault(ShaftDiggers.List, d => d.EntityId == entityId);
            if (known == null)
            {
                GameManager.ShowTooltip(_playerFocusing, "This digger is not known here yet."); // a joined player hears of it within a second of it being there
                return;
            }

            LaptopLink.OpenDiggerPanel(_playerFocusing, known.Id);
        }

        /// <summary>Opens the game's own storage window on the rig's bag (the one the drone uses). A joined player goes through the game's lock: the server sends what the rig
        /// holds, one player has it open at a time, and every change goes back.</summary>
        private void OpenStorage(EntityPlayerLocal player)
        {
            if (!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                // by reflection: naming the method makes the compiler look at its ReadOnlySpan overload, which this project cannot see
                typeof(LockManager).GetMethod("LockRequestLocal", new[] { typeof(ILockTarget), typeof(ushort) }).Invoke(LockManager.Instance, new object[] { this, (ushort)0 });
                return;
            }

            EnsureBag();
            ShowStorage(player, null, null);
        }

        private void ShowStorage(EntityPlayerLocal player, System.Action modified, System.Action closed)
        {
            var ui = LocalPlayerUI.GetUIForPlayer(player);
            var list = LootContainer.GetLootContainer("roboticDrone", false) ?? LootContainer.GetLootContainer(RigBonus.CacheList, false);
            XUiC_BagStorageWindowGroup.Open(ui.xui, this, bag, list, Localization.Get("xuiStorage"), modified, closed, () =>
            {
                var reach = Constants.cDigAndBuildDistance + 1f;
                return !IsDead() && GetDistanceSq(player) <= reach * reach;
            });
        }

        public override bool OnLockRequestServer(int _lockingPlayerID, PooledBinaryReader _brLocalContext, ushort _channel)
        {
            EnsureBag();
            bag.ItemGrid.Touch(); // its own storage, never a loot roll
            return base.OnLockRequestServer(_lockingPlayerID, _brLocalContext, _channel);
        }

        public override bool OnLockResponseLocal(bool _success, PooledBinaryReader _brServerContext, ushort _channel)
        {
            var player = GameManager.Instance?.World?.GetPrimaryPlayer();
            if (!_success || player == null)
            {
                if (player != null)
                {
                    GameManager.ShowTooltip(player, "Someone else has the digger's storage open.");
                }

                return false;
            }

            EnsureBag();
            _brServerContext.ReadBoolean(); // whether to show a loot timer: never
            bag.ItemGrid.ReadInto(_brServerContext, StreamModeRead.FromServer);
            ShowStorage(player, OnBagModified, () => LockManager.Instance.UnlockRequestLocal());
            return true;
        }

        /// <summary>The rig's storage: made when it is placed (a rig loaded from a save already has its bag, read back by the game with the entity).</summary>
        public void EnsureBag()
        {
            if (bag == null)
            {
                bag = new Bag(new Vector2i(StorageSlots, 1), XUiC_ItemStack.StackLocationTypes.LootContainer, this);
            }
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
            EnsureBag();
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
