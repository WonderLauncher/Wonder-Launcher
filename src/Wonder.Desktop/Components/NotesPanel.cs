// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;

namespace Wonder.Desktop.Components;

internal sealed class NotesPanel : EditablePanel
{
    private readonly PanelBackground _backdrop;
    private readonly Control _title, _footer;
    private readonly TextBox _editor;
    private bool _compact;

    internal NotesPanel(ComponentPresentationContext context, PanelBackground backdrop, Control title, TextBox editor, Control footer) : base(context)
    {
        _backdrop = backdrop;
        _title = title;
        _editor = editor;
        _footer = footer;
        _editor.Margin = new Thickness(0);
        _footer.Margin = new Thickness(0);
        _backdrop.Button.Margin = new Thickness(0);
        Children.Add(backdrop.Layer);
        AddPart("title", title);
        AddPart("editor", editor);
        AddPart("footer", footer);
        AddPart("background", backdrop.Button);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = PanelStackLayout.Finite(availableSize);
        var compact = size.Height < 90;
        if (_compact != compact)
        {
            _compact = compact;
            _footer.IsVisible = !compact;
            if (compact)
            {
                _editor.MinHeight = 0;
                _editor.Padding = new Thickness(4, 1);
            }
            else
            {
                _editor.ClearValue(TextBox.MinHeightProperty);
                _editor.ClearValue(TextBox.PaddingProperty);
            }
        }
        foreach (var child in Children) child.Measure(size);
        return default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = finalSize.Width;
        var header = _compact ? 28 : 32;
        var footer = _compact ? 0 : 25;
        _backdrop.Layer.Arrange(new Rect(finalSize));
        // The heading remains independently movable, with space at each end for the panel tools.
        ArrangePart(_title, new Rect(0, 0, Math.Max(0, width - 28), Math.Min(header, finalSize.Height)), finalSize);
        ArrangePart(_editor, new Rect(12, Math.Min(header + 2, finalSize.Height), Math.Max(0, width - 24),
            Math.Max(0, finalSize.Height - header - footer - 4)), finalSize);
        ArrangePart(_footer, new Rect(15, Math.Max(0, finalSize.Height - footer + 2), Math.Max(0, width - 27), Math.Max(0, footer - 2)), finalSize);
        ArrangePart(_backdrop.Button, PanelBackground.ButtonBounds, finalSize);
        ArrangeEditor(finalSize);
        return finalSize;
    }
}
