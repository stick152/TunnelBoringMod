using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ToyShell
{
    /// <summary>Spike: the "laptop shell". Apps register by id in InitMod; the shell window reports what it finds when its XUi is built.</summary>
    public static class Registry
    {
        public static readonly List<string> Apps = new List<string>();

        public static void Register(string id)
        {
            Apps.Add(id);
            Log.Out("[ToyShell] app registered: " + id);
        }
    }

    public class ToyShellApi : IModApi
    {
        public void InitMod(Mod modInstance)
        {
            Log.Out("[ToyShell] InitMod");
            ModEvents.GameUpdate.RegisterHandler((ref ModEvents.SGameUpdateData _) => Embed.Keys());
        }
    }

    public class XUiC_ToyShell : XUiController
    {
        public override void Init()
        {
            base.Init();
            Embed.Shell = this;
            Log.Out("[ToyShell] window Init; registered apps at this point: " + string.Join(",", Registry.Apps.ToArray()));
            Report("Init");
        }

        public override void Update(float _dt)
        {
            base.Update(_dt);
            if (Embed.On)
            {
                foreach (var id in Embed.Ids)
                {
                    var w = Embed.Win(id);
                    if (w != null && w.UiTransform.parent != ViewComponent.UiTransform)
                    {
                        Embed.Place(id, false);
                    }
                }
            }
        }

        public override void OnClose()
        {
            base.OnClose();
            if (Embed.On)
            {
                // Esc (or anything else) closed the shell: the apps own windows must go with it, or they keep the cursor locked.
                Embed.On = false;
                var wm = xui.playerUI.windowManager;
                wm.Close("toyAppA");
                wm.Close("toyAppZ");
                Log.Out("[ToyShell] shell closed: apps closed with it");
            }
        }

        public override void OnOpen()
        {
            base.OnOpen();
            Embed.Shell = this;
            Report("OnOpen");
        }

        private void Report(string when)
        {
            var host = GetChildById("appHost");
            var sb = new StringBuilder();
            if (host == null)
            {
                sb.Append("appHost NOT FOUND");
            }
            else
            {
                sb.Append("appHost children=").Append(host.Children.Count);
                foreach (var c in host.Children)
                {
                    sb.Append(" [").Append(c.ViewComponent != null ? c.ViewComponent.ID : "?").Append(":").Append(c.GetType().Name).Append("]");
                }
            }

            foreach (var id in new[] { "toyAppA", "toyAppZ" })
            {
                var c = GetChildById(id);
                sb.Append(" ").Append(id).Append("=").Append(c == null ? "missing" : c.GetType().FullName);
            }

            Log.Out("[ToyShell] " + when + ": " + sb);
        }
    }

    /// <summary>Spike: embedding. Apps own top-level windows are re-parented under the shell windows transform and kept there.</summary>
    public static class Embed
    {
        public static XUiC_ToyShell Shell;
        public static readonly string[] Ids = { "A", "Z" };
        public static readonly Dictionary<string, Vector3> Local = new Dictionary<string, Vector3>();
        public static bool On;
        public static int Resnaps;

        public static XUiV_Window Win(string id)
        {
            var ui = LocalPlayerUI.GetUIForPrimaryPlayer();
            return ui.xui.GetWindow("windowToyApp" + id);
        }

        public static Transform ShellTr()
        {
            return Shell != null && Shell.ViewComponent != null ? Shell.ViewComponent.UiTransform : null;
        }

        public static void Place(string id, bool first)
        {
            var w = Win(id);
            var st = ShellTr();
            if (w == null || st == null)
            {
                return;
            }

            if (!first)
            {
                Resnaps++;
            }

            w.UiTransform.SetParent(st, false);
            w.UiTransform.localScale = Vector3.one;
            w.UiTransform.localPosition = Local[id];
        }

        public static string Do(string verb, string[] p)
        {
            var wm = GameManager.Instance.World.GetPrimaryPlayer().PlayerUI.windowManager;
            if (verb == "open")
            {
                wm.Open("toyShell", true);
                wm.Open("toyAppA", false);
                wm.Open("toyAppZ", false);
                Local["A"] = new Vector3(20f, -70f, 0f);
                Local["Z"] = new Vector3(20f, -140f, 0f);
                foreach (var id in Ids) { Place(id, true); }
                On = true;
            }
            else if (verb == "close")
            {
                On = false;
                foreach (var g in new[] { "toyAppA", "toyAppZ", "toyShell" }) { wm.Close(g); }
            }
            else if (verb == "zoom")
            {
                ShellTr().localScale = Vector3.one * float.Parse(p[0]);
            }
            else if (verb == "move")
            {
                Local[p[0]] += new Vector3(float.Parse(p[1]), float.Parse(p[2]), 0f);
                Place(p[0], true);
            }
            else if (verb == "front")
            {
                var w = Win(p[0]);
                var other = Win(p[0] == "A" ? "Z" : "A");
                w.UiTransform.GetComponent<UIPanel>().depth = other.UiTransform.GetComponent<UIPanel>().depth + 1;
            }

            return verb + ": " + Status();
        }

        private static bool zoomed;
        private static bool aFront;

        /// <summary>Hotkeys (keypad), so the console need not be open (it takes the mouse): 1 open/close, 2 zoom 0.6/1, 3 move A right 50 (wraps), 4 swap which app is in front.</summary>
        public static void Keys()
        {
            if (GameManager.Instance == null || GameManager.Instance.World == null || GameManager.Instance.World.GetPrimaryPlayer() == null)
            {
                return;
            }

            string msg = null;
            if (Input.GetKeyDown(KeyCode.F9))
            {
                msg = Do(On ? "close" : "open", new string[0]);
            }
            else if (Input.GetKeyDown(KeyCode.F10) && On)
            {
                zoomed = !zoomed;
                msg = Do("zoom", new[] { zoomed ? "0.6" : "1" });
            }
            else if (Input.GetKeyDown(KeyCode.LeftBracket) && On)
            {
                msg = Do("move", new[] { "A", Local["A"].x > 150f ? "-150" : "50", "0" });
            }
            else if (Input.GetKeyDown(KeyCode.RightBracket) && On)
            {
                aFront = !aFront;
                msg = Do("front", new[] { aFront ? "A" : "Z" });
            }

            if (msg != null)
            {
                Log.Out("[ToyShell] key " + msg);
            }
        }

        public static string Status()
        {
            var sb = new StringBuilder("resnaps=" + Resnaps);
            var st = ShellTr();
            var sp = st != null ? st.GetComponent<UIPanel>() : null;
            sb.Append(" shell[scale=").Append(st != null ? st.localScale.x : -1f).Append(" panelDepth=").Append(sp != null ? sp.depth : -1).Append("]");
            foreach (var id in Ids)
            {
                var w = Win(id);
                if (w == null) { sb.Append(" ").Append(id).Append("=none"); continue; }
                var t = w.UiTransform;
                var p = t.GetComponent<UIPanel>();
                sb.Append(" ").Append(id).Append("[parent=").Append(t.parent != null ? t.parent.name : "none").Append(" local=").Append(t.localPosition).Append(" world=").Append(t.position)
                    .Append(" lossyScale=").Append(t.lossyScale.x).Append(" panelDepth=").Append(p != null ? p.depth : -1).Append(" alpha=").Append(p != null ? p.alpha : -1f).Append("]");
            }

            return sb.ToString();
        }
    }

    public class ConsoleCmdToyShell : ConsoleCmdAbstract
    {
        public override string[] getCommands()
        {
            return new[] { "toyshell" };
        }

        public override string getDescription()
        {
            return "spike: toyshell | zoom f | move A|Z dx dy | front A|Z | status | close";
        }

        public override void Execute(List<string> p, CommandSenderInfo _senderInfo)
        {
            Log.Out("[ToyShell] " + Embed.Do(p.Count > 0 ? p[0] : "open", p.Count > 1 ? p.GetRange(1, p.Count - 1).ToArray() : new string[0]));
        }
    }
}
