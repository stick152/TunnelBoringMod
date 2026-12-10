using System;
using UnityEngine;

namespace FieldbookCore
{
    /// <summary>
    /// What the machine panels share (a machine's panels: the carrier panel and the shaft digger panel in TBM): finding combo boxes and buttons by id, the press-again-to-confirm
    /// rule, a status line, and hold-repeat on the number steppers (mouse hold on an arrow, or the controller's right stick).
    /// </summary>
    public abstract class PanelBase : XUiController
    {
        /// <summary>Whether a destructive press needs a second press first. The mod that owns the panels sets this from its own setting (default: never).</summary>
        public static Func<bool> ConfirmRule = () => false;

        /// <summary>The same question when the panel is shown inside the laptop: the laptop's one setting decides there (the shell sets this; default: never).</summary>
        public static Func<bool> LaptopConfirmRule = () => false;

        /// <summary>The line the panel shows under its buttons.</summary>
        protected string status = "";

        private string armedKey = "";
        private float armedUntil;

        /// <summary>With "confirm" on, the first press only arms the action (and says so); a second press within five seconds does it.</summary>
        protected bool Confirmed(string key, string what)
        {
            if (!(Host is XUiC_AppWindow ? LaptopConfirmRule() : ConfirmRule()))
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

        /// <summary>
        /// Inside the laptop, a command to a machine needs the radio link to it (the machine's own terminal never does). True when the command is blocked: the
        /// status line says why. With no laptop shell installed there is no radio and nothing is blocked.
        /// </summary>
        protected bool LinkBlocked(Vector3 machineAt, string who)
        {
            if (!(Host is XUiC_AppWindow) || LaptopDevices.Link(machineAt) > 0f)
            {
                return false;
            }

            status = "No radio link to " + who + ". Move closer, or use its own panel.";
            RefreshBindings();
            return true;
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

        /// <summary>What shows this panel (see <see cref="IPanelHost"/>): the nearest ancestor that is a host (the laptop or a machine's terminal).</summary>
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
