using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace XTranslatorAi.App.Controls;

/// <summary>A button that opens its context menu under itself.</summary>
public sealed class MenuButton : Button
{
    protected override void OnClick()
    {
        base.OnClick();
        if (ContextMenu is not { } menu) return;
        menu.DataContext = DataContext;
        menu.PlacementTarget = this;
        menu.Placement = PlacementMode.Bottom;
        menu.VerticalOffset = 4;
        menu.IsOpen = true;
    }
}
