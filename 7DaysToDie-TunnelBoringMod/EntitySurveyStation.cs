using System;
using System.Text;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// TEST of a deployable entity that keeps its item (quality, mods) through place and pick-up, the way the game's junk turrets and drones do: the entity holds the item it was made
    /// from in OriginalItemValue, and picking it up hands that same item back. This one is the junk sledge turret with our class name on it (the vanilla spawn action, saving and
    /// sync come with EntityTurret) and logs what it holds when it is added and picked up. The survey station will be built on this once the test holds up.
    /// XML: &lt;property name="Class" value="TunnelBoringMod.EntitySurveyStation, TunnelBoringMod"/&gt; in entityclasses.xml.
    /// </summary>
    [Preserve]
    public class EntitySurveyStation : EntityTurret
    {
        private const string CmdRead = "tbmStationRead";

        /// <summary>The turret's only command is "take"; the station adds its own (for now it only reports the fitted battery). The base class allows every command but "take" for anyone.</summary>
        public override void InitLocalActivationCommands(Action<EntityActivationCommand> _addCallback)
        {
            // Read first: a tap on activate runs the first command, holding it opens the menu (XUiC_Radial), so a tap reads and pick-up is in the held menu.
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

            // Test: report the battery mod the way a read would find it (its charge is kept in UseTimes, like the game's batteries).
            var iv = OriginalItemValue;
            for (var i = 0; iv != null && i < iv.ModificationCount; i++)
            {
                var m = iv.GetModification(i);
                if (m != null && !m.IsEmpty() && m.ItemClass?.Name == "modFbBattery")
                {
                    var left = m.MaxUseTimes > 0f ? 1f - m.UseTimes / m.MaxUseTimes : 0f;
                    var text = "Station battery: quality " + m.Quality + ", " + (int)(left * 100f) + "% charge (test: no read yet).";
                    Tbm.Log.Out("Survey station entity " + entityId + ": " + text);
                    GameManager.ShowTooltip(_playerFocusing, text);
                    return;
                }
            }

            GameManager.ShowTooltip(_playerFocusing, "Station: no battery fitted. Pick it up and fit one in its mod slots.");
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
            return string.Format(Localization.Get("tbmSurveyStationPrompt"), binding, Localization.Get("tbmSurveyStationTest"));
        }

        public override void OnAddedToWorld()
        {
            base.OnAddedToWorld();
            Describe("added");
        }

        public override void OnCollectServer(int _playerId)
        {
            Describe("picked up (server)");
            base.OnCollectServer(_playerId);
        }

        public override void OnCollectLocal(int _playerId)
        {
            Describe("picked up (local)");
            base.OnCollectLocal(_playerId);
        }

        private void Describe(string what)
        {
            var iv = OriginalItemValue;
            var sb = new StringBuilder();
            if (iv == null || iv.IsEmpty())
            {
                sb.Append("no item");
            }
            else
            {
                sb.Append(iv.ItemClass?.Name).Append(", quality ").Append(iv.Quality).Append(", ").Append(iv.ModificationCount).Append(" mods");
                for (var i = 0; i < iv.ModificationCount; i++)
                {
                    var m = iv.GetModification(i);
                    sb.Append(i == 0 ? " (" : ", ").Append(m == null || m.IsEmpty() ? "empty" : m.ItemClass?.Name);
                }

                if (iv.ModificationCount > 0)
                {
                    sb.Append(')');
                }
            }

            Tbm.Log.Out("Survey station entity " + entityId + " " + what + ": " + sb);
        }
    }
}
