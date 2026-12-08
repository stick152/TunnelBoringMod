using FieldbookCore;
/// <summary>
/// The handheld laptop's use: opens the laptop window. The game finds the class from the item's
/// <c>Class="FbLaptop"</c> action as "ItemAction" + the name, in no namespace, so this one sits outside the mod's namespace. Slice one of the
/// laptop; the remote panel for deployed carriers comes next.
/// </summary>
public class ItemActionFbLaptop : ItemAction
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
            Laptop.OpenWindow(player.PlayerUI);
        }
    }
}
