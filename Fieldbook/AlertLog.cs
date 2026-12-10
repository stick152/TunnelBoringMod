using System.Collections.Generic;

namespace Fieldbook
{
    internal enum Severity { Info = 0, Warning = 1, Critical = 2 }

    internal sealed class AlertEntry
    {
        public Severity Sev;
        public string Text;
        public float Time;
        public bool Read;
    }

    /// <summary>
    /// The laptop's alert list (no game types, so it is unit-tested). Newest first, capped. A condition alert is raised once by key and stays quiet until the
    /// condition clears and the key is cleared; a one-off event is posted every time.
    /// </summary>
    internal sealed class AlertLog
    {
        public const int Max = 20;
        private readonly List<AlertEntry> entries = new List<AlertEntry>();
        private readonly HashSet<string> raised = new HashSet<string>();

        public IReadOnlyList<AlertEntry> Entries { get { return entries; } }

        /// <summary>Raises a condition alert unless that key is already raised. True when it was new.</summary>
        public bool Raise(string key, Severity sev, string text, float now)
        {
            if (!raised.Add(key))
            {
                return false;
            }

            Post(sev, text, now);
            return true;
        }

        /// <summary>The condition is over; the same key can raise again.</summary>
        public void Clear(string key)
        {
            raised.Remove(key);
        }

        public void Post(Severity sev, string text, float now)
        {
            entries.Insert(0, new AlertEntry { Sev = sev, Text = text, Time = now });
            if (entries.Count > Max)
            {
                entries.RemoveAt(entries.Count - 1);
            }
        }

        public int Unread
        {
            get
            {
                var n = 0;
                foreach (var e in entries)
                {
                    if (!e.Read)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        /// <summary>The worst severity among the unread alerts, or -1 when none is unread.</summary>
        public int WorstUnread
        {
            get
            {
                var worst = -1;
                foreach (var e in entries)
                {
                    if (!e.Read && (int)e.Sev > worst)
                    {
                        worst = (int)e.Sev;
                    }
                }

                return worst;
            }
        }

        public void MarkAllRead()
        {
            foreach (var e in entries)
            {
                e.Read = true;
            }
        }
    }
}
