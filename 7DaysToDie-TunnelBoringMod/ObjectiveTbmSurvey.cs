using System.Collections.Generic;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// SPIKE (2026-12-13): a quest objective of ours, named in quests.xml as the assembly-qualified type "TunnelBoringMod.TbmSurvey, TunnelBoringMod" (the game adds the
    /// prefix "Objective" to the class name). It only proves that the game loads an objective from a mod assembly and runs it; it completes after the quest has been in
    /// progress for a few seconds. The real one will count surveyed columns inside the quest's POI.
    /// </summary>
    [Preserve]
    public class ObjectiveTbmSurvey : BaseObjective
    {
        private float elapsed;
        private const float Needed = 10f;

        public override bool useUpdateLoop { get { return true; } }

        public override ObjectiveValueTypes ObjectiveValueType { get { return ObjectiveValueTypes.Number; } }

        public override bool UpdateUI { get { return true; } }

        public override string StatusText
        {
            get { return ObjectiveState == ObjectiveStates.Complete ? "done" : (int)elapsed + "/" + (int)Needed; }
        }

        /// <summary>
        /// The trader only offers a quest when one of its objectives says it found its position (Quest.SetupPosition; the base answer is false, and the vanilla
        /// ReturnToNPC and InteractWithNPC do not override it). The spike has no place to go, so it just says yes; the real one will pick the POI here.
        /// </summary>
        public override bool SetupPosition(EntityNPC ownerNPC = null, EntityPlayer player = null, List<UnityEngine.Vector2> usedPOILocations = null, int entityIDforQuests = -1)
        {
            return true;
        }

        public override void SetupObjective()
        {
            keyword = "Survey the area (spike)";
        }

        public override void SetupDisplay()
        {
            Description = keyword;
        }

        public override void AddHooks()
        {
            QuestEventManager.Current.AddObjectiveToBeUpdated(this);
            Tbm.Log.Out("TbmSurvey objective: hooks added");
        }

        public override void RemoveHooks()
        {
            QuestEventManager.Current.RemoveObjectiveToBeUpdated(this);
        }

        public override void Refresh()
        {
            SetupDisplay();
            if (elapsed >= Needed)
            {
                Complete = true;
                // what every finished objective does (see ObjectiveTime): without this the quest never looks at its phases again, so it stays in this one and is never turned in
                OwnerQuest.RefreshQuestCompletion();
            }
        }

        public override void Update(float deltaTime)
        {
            if (OwnerQuest.CurrentState != Quest.QuestState.InProgress || ObjectiveState == ObjectiveStates.Complete)
            {
                return;
            }

            elapsed += deltaTime;
            if (elapsed >= Needed)
            {
                Tbm.Log.Out("TbmSurvey objective: complete");
                QuestEventManager.Current.RemoveObjectiveToBeUpdated(this);
                Refresh();
            }
        }

        public override void Read(PooledBinaryReader _br)
        {
            elapsed = _br.ReadSingle();
        }

        public override void Write(PooledBinaryWriter _bw)
        {
            ((System.IO.BinaryWriter)_bw).Write(elapsed); // cast: avoids the PooledBinaryWriter overloads that need System.Memory types
        }

        public override void CopyValues(BaseObjective objective)
        {
            base.CopyValues(objective);
            ((ObjectiveTbmSurvey)objective).elapsed = elapsed;
        }

        public override BaseObjective Clone()
        {
            var o = new ObjectiveTbmSurvey();
            CopyValues(o);
            return o;
        }

        public override void InternalToParametersDictionary(ref Dictionary<string, object> parameters)
        {
        }
    }
}
