using System;
using System.Collections.Generic;

namespace FieldbookCore
{
    /// <summary>
    /// What the laptop shell gives an app: its window controller (to find widgets and own row lists), buttons that refresh the screen after a press, a tooltip,
    /// the press-twice confirmation, and the settings boxes. An app uses only this, never the shell's own members, so it can live in any mod.
    /// </summary>
    public interface ILaptopHost
    {
        XUiController Controller { get; }

        XUi Xui { get; }

        EntityPlayerLocal Player { get; }

        /// <summary>The apps that list what they have in the Everything app, in the order they are listed.</summary>
        IEnumerable<LaptopAppUi> Apps { get; }

        /// <summary>Wires the named button: the action runs on a press, then the captions and bindings refresh.</summary>
        void Press(string name, Action action);

        void Say(string text);

        bool Confirmed(string key, string what);

        /// <summary>Re-read every app's captions (the whole laptop).</summary>
        void Captions();

        void RefreshBindings();

        /// <summary>Closes the laptop window.</summary>
        void CloseLaptop();

        /// <summary>Wires a combo box of the SETTINGS pages: the text for a value, the current value, and what to do when it changes. The box is reloaded each time the laptop opens.</summary>
        void Setting(string name, Func<long, string> text, Func<int> get, Action<int> set);
    }

    /// <summary>One thing the player has deployed or planned, for the Everything app: the app it lives in, what to show for it, and whatever the app needs to select it again.</summary>
    public sealed class LaptopItem
    {
        public LaptopApp App;
        public string Text, Find;

        /// <summary>Whatever the owning app needs to find the thing again (a plan, an entity id). Every app is asked to go to the item, so check the app and the type before using it.</summary>
        public object Data;

        public int Tab => App.Index;
    }

    /// <summary>The window side of one laptop app: what it does when the laptop starts, each refresh, and when asked for its text, bindings and Everything entries.</summary>
    public abstract class LaptopAppUi
    {
        protected ILaptopHost host;

        public abstract LaptopApp App { get; }

        /// <summary>The window this app lived in was destroyed (a relog builds the XUi again).</summary>
        internal bool Stale => host is AppWindowHost h && !h.Alive;

        protected static string OnOff(long v)
        {
            return v == 0 ? "off" : "on";
        }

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

        /// <summary>GO TO in the Everything list was pressed on one item: select it here if it is this app's.</summary>
        public virtual void GoTo(LaptopItem item)
        {
        }

        /// <summary>Adds what the app has to the Everything list.</summary>
        public virtual void AddItems(List<LaptopItem> all)
        {
        }
    }
}
