using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting;

namespace TunnelBoringMod
{
    /// <summary>
    /// The trader's well-survey job, named in quests.xml as the assembly-qualified type "TunnelBoringMod.TbmSurvey, TunnelBoringMod" (the game adds the prefix "Objective"
    /// to the class name; the 2026-12-13 spike proved that lookup works). It is the game's own go-to objective (a random point a set distance away, with the compass pin and the
    /// distance on the tracker) except that arriving does not finish it: at the point it makes a Site (purpose "well survey") and finishes when the survey holds the site's
    /// ground deep. Host and single player only: the survey and the plan records live on the host, so a client's copy of the job never finishes.
    /// </summary>
    [Preserve]
    public class ObjectiveTbmSurvey : ObjectiveRandomGoto
    {
        /// <summary>Metres round the point that must be read.</summary>
        public const int SiteRadius = 40;

        /// <summary>The share of the site's ground that must be read deep (the disc is sampled; a station disc cannot tile it exactly).</summary>
        public const double Needed = 0.9;

        private double deepRead;
        private float nextCheck;

        public override bool UpdateUI { get { return ObjectiveState != ObjectiveStates.Failed; } }

        public override string StatusText
        {
            get
            {
                if (OwnerQuest.CurrentState == Quest.QuestState.InProgress)
                {
                    return positionSet ? ValueDisplayFormatters.Distance(distance) + ", " + (int)Math.Round(deepRead * 100) + "% read" : "--";
                }

                if (OwnerQuest.CurrentState == Quest.QuestState.NotStarted)
                {
                    return "";
                }

                return ObjectiveState == ObjectiveStates.Failed ? Localization.Get("failed") : Localization.Get("completed");
            }
        }

        /// <summary>The trader only offers a quest when one of its objectives says it found its position (Quest.SetupPosition; the base answer is false). The point itself is picked when the job is accepted.</summary>
        public override bool SetupPosition(EntityNPC ownerNPC = null, EntityPlayer player = null, List<Vector2> usedPOILocations = null, int entityIDforQuests = -1)
        {
            return true;
        }

        public override void SetupObjective()
        {
            base.SetupObjective();
            keyword = "Read the ground at the marked site, deep";
        }

        public override void SetupDisplay()
        {
            Description = keyword;
        }

        /// <summary>The Site at the job's point, made when there is none (host only).</summary>
        private Plan SiteHere(bool create)
        {
            ProjectRecords.EnsureLoadedPublic();
            var x = (int)Math.Round(position.x);
            var z = (int)Math.Round(position.z);
            var found = ProjectRecords.Plans.Find(p => p.IsSite && p.Purpose == "well survey" && Math.Abs(p.Start.x - x) <= 1 && Math.Abs(p.Start.z - z) <= 1);
            if (found != null || !create)
            {
                return found;
            }

            var previous = ProjectRecords.ActivePlan; // making a site selects it; the player's own selection stays
            var site = ProjectRecords.NewSite(new Vector3i(x, (int)position.y, z), SiteRadius, "well survey");
            if (previous != null)
            {
                ProjectRecords.SelectPlan(previous);
            }

            Tbm.Log.Out($"Well survey job: {site.Name} made at {x}, {z}, radius {SiteRadius} m");
            return site;
        }

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (!positionSet || CurrentValue >= 3 || UnityEngine.Time.time < nextCheck || !SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer)
            {
                return;
            }

            nextCheck = UnityEngine.Time.time + 1f;
            var site = SiteHere(true);
            double basic, deep;
            Survey.Fractions(site, out basic, out deep);
            deepRead = deep;
            if (deep >= Needed)
            {
                Tbm.Log.Out($"Well survey job: {site.Name} read {Math.Round(deep * 100)}% deep, done");
                CurrentValue = 3;
                Refresh();
            }
        }

        public override BaseObjective Clone()
        {
            var o = new ObjectiveTbmSurvey();
            CopyValues(o);
            o.position = position;
            o.positionSet = positionSet;
            o.completionDistance = completionDistance;
            o.biomeFilter = biomeFilter;
            o.biomeFilterType = biomeFilterType;
            return o;
        }
    }
}
