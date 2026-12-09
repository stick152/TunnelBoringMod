using FieldbookCore;
using Fieldbook;
using UnityEngine;
/// <summary>
/// The handheld laptop's use: opens the laptop window. The game finds the class from the item's
/// <c>Class="FbLaptop"</c> action as "ItemAction" + the name, in no namespace, so this one sits outside the mod's namespace. Slice one of the
/// laptop; the remote panel for deployed carriers comes next.
/// </summary>
public class ItemActionFbLaptop : ItemAction
{
    private static float lastLog;


    public override void ExecuteAction(ItemActionData _actionData, bool _bReleased)
    {
        var player = _actionData.invData.holdingEntity as EntityPlayerLocal;
        if (Time.unscaledTime - lastLog > 0.25f || _bReleased)
        {
            lastLog = Time.unscaledTime; // diagnosing the two-click open: each press and release, the hand state, and whether the window is open
            var wm = player != null ? player.PlayerUI.windowManager : null;
            Fb.Log.Out("Laptop use: " + (_bReleased ? "release" : "press") + ", window open " + (wm != null && wm.IsWindowOpen(Laptop.Shell != null ? Laptop.Shell.Group : "")) + ", hand switching " + (player != null && player.inventory.IsHandSwitching()));
        }

        if (_bReleased)
        {
            return;
        }

        if (player != null)
        {
            Laptop.OpenWindow(player.PlayerUI);
            // The modal window swallows the button release, and ItemClass.ExecuteAction ignores a press while HasExecuted is set (only a
            // release clears it); so without this the first click after closing sends just the stale release and the second one opens.
            _actionData.HasExecuted = false;
        }
    }
}
