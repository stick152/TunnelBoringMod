/// <summary>
/// The handheld tablet's use: opens the map in TBM mode (the mode lasts while the tablet is the held item). The game finds the class from the item's
/// <c>Class="TbmTablet"</c> action as "ItemAction" + the name, in no namespace, so this one sits outside the mod's namespace. Slice one of the
/// tablet; the remote panel for deployed carriers comes next.
/// </summary>
public class ItemActionTbmTablet : ItemAction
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
            TunnelBoringMod.TbmMode.TabletMap = true;
            XUiC_WindowSelector.OpenSelectorAndWindow(player, "map");
        }
    }
}
