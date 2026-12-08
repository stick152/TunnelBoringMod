using FieldbookCore;
using UnityEngine.Scripting;

namespace Fieldbook
{
    /// <summary>
    /// The laptop's top panel (slice 4b): the taskbar, start menu, context menus and calendar, in a window of their own so they sit over the app windows.
    /// The shell (<see cref="XUiC_FbLaptop"/>) wires its widgets; this controller answers their bindings and is redrawn with the app windows.
    /// </summary>
    [Preserve]
    public class XUiC_FbLaptopTop : XUiController
    {
        public override void Init()
        {
            base.Init();
            AppWindowHost.Windows.Add(this);
        }

        public override bool GetBindingValueInternal(ref string value, string bindingName)
        {
            return LaptopBindings.Answer(ref value, bindingName) || base.GetBindingValueInternal(ref value, bindingName);
        }
    }

    /// <summary>Finds a widget of the laptop shell, in its desktop panel or in its top panel.</summary>
    internal static class LaptopFind
    {
        public const string TopWindow = "windowFbLaptopTop";

        public static XUiController Get(XUiController root, string id)
        {
            var c = root.GetChildById(id);
            if (c != null)
            {
                return c;
            }

            var top = Top(root.xui);
            return top != null ? top.GetChildById(id) : null;
        }

        public static XUiController Top(XUi xui)
        {
            var w = xui.GetWindow(TopWindow);
            return w != null ? w.Controller : null;
        }
    }
}
