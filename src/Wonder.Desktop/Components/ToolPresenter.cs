// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.UI;
using Wonder.Workspace;
using Wonder.Extensibility.Packages;
using static Wonder.Core.LauncherText;

namespace Wonder.Desktop.Components;

internal static class ToolPresenter
{
    internal static void AddVariants(ComponentRegistry registry, string id, WorkerApplication app)
    {
        var glyph = app.TextInput ? ShortcutGlyph.Note : ShortcutGlyph.Plugin;
        var open = Tr("打开") + " " + app.Title;
        string Summary(IReadOnlyDictionary<string, string> values)
        {
            var draft = values.GetValueOrDefault("input");
            return !string.IsNullOrWhiteSpace(draft) ? draft : values.GetValueOrDefault("text", app.Description);
        }
        static ShortcutStatus Status(IReadOnlyDictionary<string, string> values) =>
            values.GetValueOrDefault("failed") == "true" ? ShortcutStatus.Error :
            values.GetValueOrDefault("highlight") == "true" || values.GetValueOrDefault("active") == "true"
                ? ShortcutStatus.Active : ShortcutStatus.None;

        if (app.Variants.Contains("Compact"))
            registry.RegisterVariant(id, ComponentVariant.Compact, CompactEntry.Size, context =>
                CompactEntry.Create(context, open, _ => app.Title, _ => glyph, _ => context.OpenDetails(), Status, Summary));
        if (app.Variants.Contains("Icon"))
            registry.RegisterVariant(id, ComponentVariant.Icon, ShortcutMetrics.Icon, context =>
                ComponentShortcuts.DrawnIconShortcut(context, open, _ => glyph, _ => context.OpenDetails(), Status, Summary),
                shape: ShortcutMetrics.UtilityShape);
        if (app.Variants.Contains("Bar"))
            registry.RegisterVariant(id, ComponentVariant.Bar, ShortcutMetrics.Bar, context =>
                ComponentContent.FeatureBar(context, open, glyph, Summary, _ => context.OpenDetails(), Summary, Status));
        if (app.Variants.Contains("Panel"))
            registry.RegisterVariant(id, ComponentVariant.Panel, ShortcutMetrics.Panel, context => Present(context, app, true));
    }

    internal static ComponentContent Present(ComponentPresentationContext context, WorkerApplication app, bool panel = false)
    {
        if (context.IsPreview) return ComponentContent.Text(context, app.Description);
        var title = panel ? PageStyles.PageTitle(app.Title) : PageStyles.SectionTitle(app.Title);
        var header = new DockPanel();
        var light = new Avalonia.Controls.Shapes.Ellipse
        {
            Width = 10, Height = 10, Margin = new Thickness(12, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(light, Dock.Right);
        header.Children.Add(light);
        header.Children.Add(title);
        var text = PageStyles.Body("");
        var caption = PageStyles.Hint();
        var message = PageStyles.Body("", TextTone.Accent);
        var input = new TextBox { MaxLength = 2048, AcceptsReturn = false, IsEnabled = false };
        AutomationProperties.SetName(input, app.Title + " · " + Tr("输入"));
        var updating = false;
        if (app.TextInput)
            // Match the built-in note: capture the property before a queued view refresh or close.
            input.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty && !updating && input.Text != context.Get("input"))
                    context.Invoke("$edit", input.Text ?? "");
            };
        var link = new CheckBox { Content = Tr("本次会话启用游戏联动"), IsVisible = app.Game is not null };
        link.IsCheckedChanged += (_, _) => { if (!updating) context.Invoke("$link"); };
        var inspect = PageStyles.Button(Tr("查询上次操作"), Tr("查询上次操作"), () => context.Invoke("$inspect"));
        var controls = new WrapPanel();
        var buttons = app.Commands.ToDictionary(id => id,
            id => PageStyles.Button(id, id, () => context.Invoke(id, app.TextInput ? input.Text ?? "" : null)));
        foreach (var button in buttons.Values) controls.Children.Add(button);
        var retry = PageStyles.Button(Tr("重试"), Tr("重试工具"), () => context.Invoke("$retry"));
        controls.Children.Add(retry);
        controls.Children.Add(inspect);
        var spacing = panel ? 12 : 6;
        var body = new StackPanel { Spacing = spacing, Children = { caption, text } };
        if (app.TextInput) body.Children.Add(input);
        if (app.Game is not null) body.Children.Add(link);
        body.Children.Add(controls);
        body.Children.Add(message);
        var scroll = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        void Display()
        {
            var state = context.Values;
            title.Text = state.GetValueOrDefault("title") ?? app.Title;
            text.Text = context.Get("text");
            caption.Text = context.Get("caption");
            caption.IsVisible = !string.IsNullOrEmpty(caption.Text);
            message.Text = context.Get("notice");
            message.IsVisible = !string.IsNullOrEmpty(message.Text);
            retry.IsVisible = context.Get("failed") == "true";
            var ready = context.Get("ready") == "true";
            inspect.IsVisible = !retry.IsVisible && context.Get("unknown") == "true";
            inspect.IsEnabled = ready;
            light.Fill = retry.IsVisible ? Palette.Error :
                context.Get("highlight") == "true" || context.Get("active") == "true" ? Palette.Accent : Palette.Muted;
            text.Foreground = retry.IsVisible ? Palette.Error : Palette.Text;
            updating = true;
            try
            {
                link.IsChecked = context.Get("linked") == "true";
                link.IsEnabled = ready && context.Get("canLink") == "true";
                if (app.TextInput)
                {
                    input.IsEnabled = ready && state.ContainsKey("input");
                    input.PlaceholderText = context.Get("placeholder");
                    if (state.TryGetValue("input", out var draft) && input.Text != draft) input.Text = draft;
                }
            }
            finally { updating = false; }
            foreach (var (id, button) in buttons)
            {
                var label = context.Get("label." + id);
                button.IsVisible = !retry.IsVisible && !inspect.IsVisible && !string.IsNullOrEmpty(label);
                button.IsEnabled = context.Get("ready") == "true" && context.Get("enabled." + id) == "true";
                button.Content = label;
                AutomationProperties.SetName(button, label);
            }
        }
        Display();
        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = spacing,
            Margin = new Thickness(panel ? 20 : 14)
        };
        Grid.SetRow(scroll, 1);
        layout.Children.Add(header);
        layout.Children.Add(scroll);
        return ComponentContent.Card(layout, Display, point => point.Y < layout.Margin.Top + header.Bounds.Height,
            focusTarget: app.TextInput ? input : scroll);
    }
}
