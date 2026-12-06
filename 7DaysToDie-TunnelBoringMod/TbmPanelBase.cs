using System;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the machine panels share (the carrier panel and the shaft digger panel): finding combo boxes and buttons by id, the press-again-to-confirm
    /// rule, a status line, and hold-repeat on the number steppers (mouse hold on an arrow, or the controller's right stick).
    /// </summary>
    public abstract class TbmPanelBase : XUiController
    {
        /// <summary>The line the panel shows under its buttons.</summary>
        protected string status = "";

        private string armedKey = "";
        private float armedUntil;

        /// <summary>With "confirm" on, the first press only arms the action (and says so); a second press within five seconds does it.</summary>
        protected bool Confirmed(string key, string what)
        {
            GlobalSettings.EnsureLoaded();
            if (!GlobalSettings.Confirm)
            {
                return true;
            }

            if (armedKey == key && Time.time < armedUntil)
            {
                armedKey = "";
                return true;
            }

            armedKey = key;
            armedUntil = Time.time + 5f;
            status = "Press again within 5 s to confirm: " + what + ".";
            RefreshBindings();
            return false;
        }

        protected XUiC_ComboBoxList<string> List(string name)
        {
            return (XUiC_ComboBoxList<string>)Find(name);
        }

        protected XUiC_ComboBoxInt Int(string name)
        {
            return (XUiC_ComboBoxInt)Find(name);
        }

        private IPanelHost host;

        /// <summary>What shows this panel (see <see cref="IPanelHost"/>): the nearest ancestor that is a host, else a window of its own.</summary>
        protected IPanelHost Host
        {
            get
            {
                if (host == null)
                {
                    for (var c = Parent; c != null && host == null; c = c.Parent)
                    {
                        host = c as IPanelHost;
                    }

                    if (host == null)
                    {
                        host = new WindowHost(this);
                    }
                }

                return host;
            }
        }

        /// <summary>A control of this panel, or one the panel uses that sits elsewhere in the window it is hosted in (the carrier settings page of the laptop).</summary>
        private XUiController Find(string name)
        {
            for (var c = (XUiController)this; c != null; c = c.Parent)
            {
                var found = c.GetChildById(name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        protected void Hook(string name, Action action)
        {
            var b = GetChildById(name) as XUiC_SimpleButton;
            if (b != null) // the panel inside the laptop has no CLOSE button
            {
                b.OnPressed += (_, _2) => action();
            }
        }

        /// <summary>Hold-repeat on the number steppers: see <see cref="HoldRepeater"/> (shared by every window and app).</summary>
        protected void HoldRepeat(float dt)
        {
            HoldRepeater.Tick(xui, dt);
        }
    }
}
