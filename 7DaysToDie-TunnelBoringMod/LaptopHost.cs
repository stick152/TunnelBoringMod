using System;
using System.Collections.Generic;
using UnityEngine;

namespace TunnelBoringMod
{
    /// <summary>
    /// What the laptop shell gives an app: its window controller (to find widgets and own row lists), buttons that refresh the screen after a press, a tooltip,
    /// the press-twice confirmation, and the terminal map. An app uses only this, never the laptop window's own members, so it can move to another mod.
    /// </summary>
    internal interface ILaptopHost
    {
        XUiController Controller { get; }

        XUi Xui { get; }

        TerminalMap Map { get; }

        EntityPlayerLocal Player { get; }

        /// <summary>Wires the named button: the action runs on a press, then the captions and bindings refresh.</summary>
        void Press(string name, Action action);

        void Say(string text);

        bool Confirmed(string key, string what);

        /// <summary>Re-read every app's captions (the whole laptop).</summary>
        void Captions();

        void RefreshBindings();

        bool ShowMapAt(float x, float z, float extent);

        /// <summary>Reload the Plans app's rows, name field and captions (after something changes a plan).</summary>
        void RereadPlans();

        /// <summary>Closes the laptop window.</summary>
        void CloseLaptop();

        /// <summary>The apps that list what they have in the Everything app, in the order they are listed.</summary>
        IEnumerable<LaptopAppUi> Apps { get; }

        /// <summary>Wires a combo box of the SETTINGS pages: the text for a value, the current value, and what to do when it changes. The box is reloaded each time the laptop opens.</summary>
        void Setting(string name, Func<long, string> text, Func<int> get, Action<int> set);
    }

    /// <summary>One thing the player has deployed or planned, for the Everything app: where it lives (the app's index) and what to select there.</summary>
    internal sealed class LaptopItem
    {
        public int Tab;
        public string Text, Find;
        public Plan Plan;
        public int CarrierId, DiggerId;
    }

    /// <summary>The window side of one laptop app: what it does when the laptop starts, each refresh, and when asked for its text, bindings and Everything entries.</summary>
    internal abstract class LaptopAppUi
    {
        protected ILaptopHost host;

        protected static string OnOff(long v)
        {
            return v == 0 ? "off" : "on";
        }

        public abstract LaptopApp App { get; }

        /// <summary>The laptop window has been built: find the widgets, wire the buttons.</summary>
        public virtual void Init(ILaptopHost laptop)
        {
            host = laptop;
        }

        /// <summary>Every caption this app owns is set from the current state.</summary>
        public virtual void Captions()
        {
        }

        /// <summary>Twice a second: reload the app's rows.</summary>
        public virtual void Refresh()
        {
        }

        /// <summary>The text under the app's list.</summary>
        public virtual string Text()
        {
            return "";
        }

        /// <summary>A binding the app owns (its page switches and the like); true if it answered.</summary>
        public virtual bool Binding(string name, ref string value)
        {
            return false;
        }

        /// <summary>Every frame while the laptop is open.</summary>
        public virtual void Update()
        {
        }

        /// <summary>GO TO in the Everything list was pressed on one of this app's entries: select it here.</summary>
        public virtual void GoTo(LaptopItem item)
        {
        }

        /// <summary>Adds what the app has to the Everything list.</summary>
        public virtual void AddItems(List<LaptopItem> all)
        {
        }
    }
}
