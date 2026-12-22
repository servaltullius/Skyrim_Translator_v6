using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace XTranslatorAi.App.Controls;

/// <summary>
/// A line of controls, some of them docked to its right end. Tab goes through them as they stand, from left to right: a
/// DockPanel's go as they are written, so what is docked right came first, and backwards.
/// </summary>
public sealed class Bar : DockPanel
{
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        var parts = InternalChildren.Cast<UIElement>().ToList();
        var fill = LastChildFill ? parts.LastOrDefault() : null;
        var right = parts.Where(part => part != fill && GetDock(part) == Dock.Right).ToList();

        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Local);
        var index = 0;
        foreach (var part in parts.Except(right).Concat(right.AsEnumerable().Reverse()))
        {
            KeyboardNavigation.SetTabIndex(part, index++);
            // The place of a panel counts for what is in it only when it keeps an order of its own.
            if (part is not Control && KeyboardNavigation.GetTabNavigation(part) == KeyboardNavigationMode.Continue)
            {
                KeyboardNavigation.SetTabNavigation(part, KeyboardNavigationMode.Local);
            }
        }
    }
}
