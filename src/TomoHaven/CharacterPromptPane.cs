using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TomoHaven;

internal sealed class CharacterPromptPane : StackPanel
{
    private readonly ComboBox kind = new() { ItemsSource = CharacterPromptBuilder.Kinds, DisplayMemberPath = "Kind", SelectedIndex = 0 };
    private readonly ComboBox presentation = new() { ItemsSource = CharacterPromptBuilder.Presentations, SelectedIndex = 0 };
    private readonly ComboBox style = new() { ItemsSource = CharacterPromptBuilder.Styles, SelectedIndex = 0 };
    private readonly TextBox identity = Input(), appearance = Input(), personality = Input();
    private readonly TextBox customStyle = Input(), customPresentation = Input();
    private readonly TextBox art = Output(), behavior = Output();
    private readonly Dictionary<PromptFields, (string Identity, string Appearance)> drafts = new();

    internal CharacterPromptPane(Action<string> notify)
    {
        Children.Add(new TextBlock { Text = "Describe a character, then generate two editable prompts. Everything stays on this PC unless you copy it out.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 7) });
        Field("Character _type", kind);
        var identityLabel = Field("", identity);
        var appearanceLabel = Field("", appearance);
        var toaster = Add("Try the sentient toaster example", () =>
        {
            identity.Text = "sentient toaster";
            appearance.Text = "brushed steel, purple status light, and little spring feet";
            personality.Text = "dry, overconfident, secretly helpful";
        });
        Field("_Presentation (optional)", presentation);
        var customPresentationLabel = Field("Describe custom presentation", customPresentation);
        Field("Persona_lity and voice", personality);
        Field("Art _style", style);
        var customStyleLabel = Field("Describe custom art style", customStyle);
        Add("_Generate / replace prompts", Generate);
        Field("Editable _art prompt", art);
        Add("Copy art prompt", () => Copy(art));
        Field("Editable _behavior prompt", behavior);
        Add("Copy behavior prompt", () => Copy(behavior));

        PromptFields? previous = null;
        void Adapt()
        {
            if (previous is not null) drafts[previous] = (identity.Text, appearance.Text);
            var active = Selected;
            var saved = drafts.GetValueOrDefault(active);
            identity.Text = saved.Identity ?? "";
            appearance.Text = saved.Appearance ?? "";
            identityLabel.Content = active.IdentityLabel;
            appearanceLabel.Content = active.AppearanceLabel;
            AutomationProperties.SetName(identity, active.IdentityLabel);
            AutomationProperties.SetName(appearance, active.AppearanceLabel);
            toaster.Visibility = active.Kind == "Robot" ? Visibility.Visible : Visibility.Collapsed;
            previous = active;
        }
        kind.SelectionChanged += (_, _) => Adapt();
        Adapt();
        void CustomVisibility()
        {
            customPresentationLabel.Visibility = customPresentation.Visibility =
                presentation.SelectedItem is "Custom" ? Visibility.Visible : Visibility.Collapsed;
            customStyleLabel.Visibility = customStyle.Visibility =
                style.SelectedItem is "Custom" ? Visibility.Visible : Visibility.Collapsed;
        }
        presentation.SelectionChanged += (_, _) => CustomVisibility();
        style.SelectionChanged += (_, _) => CustomVisibility();
        CustomVisibility();

        Label Field(string title, Control input)
        {
            var label = new Label { Content = title, Target = input, Padding = new Thickness(0, 5, 0, 2) };
            Children.Add(label);
            Children.Add(input);
            return label;
        }
        Button Add(string title, Action run)
        {
            var button = new Button { Content = title, HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 4, 0, 3) };
            button.Click += (_, _) => run();
            Children.Add(button);
            return button;
        }
        void Copy(TextBox value)
        {
            if (string.IsNullOrWhiteSpace(value.Text)) { notify("Generate or type a prompt first."); return; }
            try { Clipboard.SetText(value.Text); notify("Prompt copied."); }
            catch (System.Runtime.InteropServices.ExternalException) { notify("Couldn't access the clipboard. Select and copy the prompt instead."); }
        }
    }

    private static TextBox Input() => new() { MaxLength = 400, TextWrapping = TextWrapping.Wrap };
    private static TextBox Output() => new() { MaxLength = 8000, MinHeight = 76, MaxHeight = 168,
        TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private PromptFields Selected => kind.SelectedItem as PromptFields ?? CharacterPromptBuilder.Kinds[0];

    private void Generate()
    {
        static string Choice(ComboBox picker, TextBox custom) => picker.SelectedItem switch
        {
            "Custom" => custom.Text, "Unspecified" => "", string s => s, _ => ""
        };
        var result = CharacterPromptBuilder.Build(Selected, identity.Text, appearance.Text,
            Choice(presentation, customPresentation), personality.Text, Choice(style, customStyle));
        art.Text = result.Art;
        behavior.Text = result.Behavior;
    }

    internal static void Smoke()
    {
        var pane = new CharacterPromptPane(_ => { });
        pane.identity.Text = "short red hair";
        pane.kind.SelectedIndex = 1;
        if (AutomationProperties.GetName(pane.identity) != "Species or breed" || pane.identity.Text.Length != 0)
            throw new InvalidOperationException("Animal fields copied irrelevant human details");
        pane.identity.Text = "fox";
        pane.appearance.Text = "silver markings";
        pane.personality.Text = "dry and playful";
        pane.style.SelectedItem = "Anime";
        pane.Generate();
        if (!pane.art.Text.Contains("Species or breed: fox", StringComparison.Ordinal) ||
            !pane.art.Text.Contains("Art style: Anime", StringComparison.Ordinal) ||
            pane.art.Text.Contains("Presentation:", StringComparison.Ordinal) ||
            !pane.behavior.Text.Contains("Personality: dry and playful", StringComparison.Ordinal) ||
            !pane.behavior.Text.Contains("click, hover, and the test button", StringComparison.Ordinal) ||
            pane.art.IsReadOnly || pane.behavior.IsReadOnly)
            throw new InvalidOperationException("Artwork or behavior prompt is missing required content");
        pane.kind.SelectedIndex = 0;
        if (pane.identity.Text != "short red hair") throw new InvalidOperationException("Changing kinds lost the draft");
        pane.kind.SelectedIndex = 2;
        pane.identity.Text = "sentient toaster";
        pane.style.SelectedItem = "Custom";
        pane.customStyle.Text = "claymation";
        pane.presentation.SelectedItem = "Custom";
        pane.customPresentation.Text = "no gender cues";
        pane.Generate();
        if (!pane.art.Text.Contains("Chassis or robot type: sentient toaster", StringComparison.Ordinal) ||
            !pane.art.Text.Contains("Art style: claymation", StringComparison.Ordinal) ||
            !pane.art.Text.Contains("Presentation: no gender cues", StringComparison.Ordinal))
            throw new InvalidOperationException("Robot or custom prompt fields failed");
        pane.art.Text = "Edited prompt";
        pane.personality.Text = "reserved";
        if (pane.art.Text != "Edited prompt") throw new InvalidOperationException("Input change overwrote edited prompt");
    }
}
