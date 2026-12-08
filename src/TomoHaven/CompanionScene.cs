using System;
using System.Windows;
using System.Windows.Controls;

namespace TomoHaven;

// The backdrop defines the scene's layout. Dialogue gets its own bounded
// layer, with no route to change the sidebar's desired size.
internal sealed class CompanionScene : Panel
{
    private readonly FrameworkElement artwork;
    private readonly Border dialogue;

    internal CompanionScene(FrameworkElement artwork, FrameworkElement bubble)
    {
        this.artwork = artwork;
        ClipToBounds = true;
        dialogue = new Border
        {
            Child = bubble, Padding = new Thickness(0, 4, 0, 0),
            IsHitTestVisible = false, ClipToBounds = true
        };
        bubble.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(artwork);
        Children.Add(dialogue);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        artwork.Measure(availableSize);
        // Measure with a real width for wrapping. Do not feed the text's
        // desired size back into the sprite, card, or scroll viewer.
        var footprint = artwork.DesiredSize;
        double width = double.IsPositiveInfinity(availableSize.Width) ? footprint.Width : availableSize.Width;
        dialogue.Measure(new Size(width, footprint.Height));
        return footprint;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var scene = new Rect(finalSize);
        artwork.Arrange(scene);
        dialogue.Arrange(scene);
        return finalSize;
    }
}
