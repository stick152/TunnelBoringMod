/// <summary>
/// The handheld laptop's use: opens the laptop window (tabs; OPEN MAP there opens the map in TBM mode, which lasts while the laptop is the held item). The game finds the class from the item's
/// <c>Class="TbmLaptop"</c> action as "ItemAction" + the name, in no namespace, so this one sits outside the mod's namespace. Slice one of the
/// laptop; the remote panel for deployed carriers comes next.
/// </summary>
public class ItemActionTbmLaptop : ItemAction
{
    public override void ExecuteAction(ItemActionData _actionData, bool _bReleased)
    {
        if (_bReleased)
        {
            return;
        }

        var player = _actionData.invData.holdingEntity as EntityPlayerLocal;
        if (player != null)
        {
            player.PlayerUI.windowManager.Open(TunnelBoringMod.XUiC_TbmLaptop.Group, true); // the laptop's window; its OPEN MAP button opens the map in TBM mode
        }
    }
}
