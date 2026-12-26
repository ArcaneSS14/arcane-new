// Arcane-Start
using System.Numerics;

namespace Content.Client.ContextMenu.UI;

public sealed partial class ContextMenuPopup
{
    public override void Open(UIBox2? box = null, Vector2? altPos = null, Vector2? altPosUp = null)
    {
        if (!Visible)
        {
            Motion.UseStableMenuProfile();
            Motion.Show();
        }
        base.Open(box, altPos, altPosUp);
    }

    protected override bool HasPoint(Vector2 point)
    {
        return base.HasPoint(point - Motion.VisualOffset);
    }
}
// Arcane-End
