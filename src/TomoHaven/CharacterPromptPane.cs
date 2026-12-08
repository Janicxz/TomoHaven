using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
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
    private readonly TextBox response = new() { MaxLength = CompanionPersonaJson.Limit, MinHeight = 100, MaxHeight = 180,
        TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock preview = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel[] steps = [new(), new(), new()];
    private readonly TextBlock stepHeading = new() { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) };
    private readonly Action<MinionBehavior> apply;
    private readonly Action<string> notify;
    private int step;
    private readonly Dictionary<PromptFields, (string Identity, string Appearance)> drafts = new();

    internal CharacterPromptPane(Action<string> notify, Action<MinionBehavior>? apply = null,
        Func<string, Task>? importArt = null)
    {
        this.notify = notify;
        this.apply = apply ?? (_ => { });
        Children.Add(stepHeading);
        foreach (var panel in steps) Children.Add(panel);
        var brief = steps[0];
        var prompts = steps[1];
        var finish = steps[2];

        Note(brief, "Describe your character. TomoHaven uses your choices to write prompts locally, without contacting any AI service.");
        Field(brief, "Character _type", kind);
        var identityLabel = Field(brief, "", identity);
        var appearanceLabel = Field(brief, "", appearance);
        var toaster = Add(brief, "Try the sentient toaster example", () =>
        {
            identity.Text = "sentient toaster";
            appearance.Text = "brushed steel, purple status light, and little spring feet";
            personality.Text = "dry, overconfident, secretly helpful";
        });
        Field(brief, "_Presentation (optional)", presentation);
        var customPresentationLabel = Field(brief, "Describe custom presentation", customPresentation);
        Field(brief, "Persona_lity and voice", personality);
        Field(brief, "Art _style", style);
        var customStyleLabel = Field(brief, "Describe custom art style", customStyle);
        Add(brief, "_Generate prompts →", () => { Generate(); ShowStep(1); });

        Note(prompts, "Copy the behavior prompt into an AI tool of your choice. Ask it to return the JSON object. The separate art prompt is optional.");
        Field(prompts, "Editable _behavior prompt", behavior);
        Add(prompts, "Copy behavior prompt", () => Copy(behavior));
        Field(prompts, "Editable _art prompt", art);
        Add(prompts, "Copy art prompt", () => Copy(art));
        var promptNav = new WrapPanel();
        prompts.Children.Add(promptNav);
        Add(promptNav, "← _Back", () => ShowStep(0));
        Add(promptNav, "_Import response →", () => ShowStep(2));

        Note(finish, "Paste the AI's JSON response below or choose a UTF-8 .json file. Preview it, then apply it to this draft. This changes personality and behavior only.");
        Field(finish, "_JSON response", response);
        response.TextChanged += (_, _) => preview.Text = "";
        var responseActions = new WrapPanel();
        finish.Children.Add(responseActions);
        Add(responseActions, "Open JSON _file…", () =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog { Filter = "JSON files (*.json)|*.json", CheckFileExists = true };
            if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
            try { response.Text = CompanionPersonaJson.ReadFile(picker.FileName); PreviewResponse(); }
            catch (Exception ex) when (MinionPackage.IsInputError(ex)) { notify("Couldn't open the response: " + ex.Message); }
        });
        Add(responseActions, "_Preview response", PreviewResponse);
        Add(responseActions, "_Apply to draft", () => ApplyResponse());
        finish.Children.Add(preview);
        Note(finish, "Put the artwork PNGs in one local folder. Name the required transparent idle pose idle.png. Optional files such as happy.png, curious.png, sleep.png, and warning.png use matching states. Keep the AI response JSON in a different folder. Loading PNGs replaces the draft's artwork, not its personality or messages.");
        var artFolder = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Text = "No folder selected" };
        Field(finish, "Artwork folder", artFolder);
        if (importArt is not null)
        {
            string? path = null;
            var folderActions = new WrapPanel();
            finish.Children.Add(folderActions);
            Add(folderActions, "_Choose artwork folder…", () =>
            {
                var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choose the folder containing idle.png", Multiselect = false };
                if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
                path = picker.FolderName;
                artFolder.Text = path;
            });
            Add(folderActions, "Load _PNGs from folder", async () =>
            {
                if (path is null) { notify("Choose the local folder containing idle.png first."); return; }
                await importArt(path);
            });
        }
        Note(finish, "Use the Artwork and Behavior tabs to make manual changes. When ready, use the companion or export a .tomo package below.");
        Add(finish, "← _Back", () => ShowStep(1));
        ShowStep(0);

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

        static Label Field(Panel panel, string title, Control input)
        {
            var label = new Label { Content = title, Target = input, Padding = new Thickness(0, 5, 0, 2) };
            AutomationProperties.SetName(input, title.Replace("_", ""));
            panel.Children.Add(label);
            panel.Children.Add(input);
            return label;
        }
        static void Note(Panel panel, string text) => panel.Children.Add(new TextBlock
        { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 7) });
        static Button Add(Panel panel, string title, Action run)
        {
            var button = new Button { Content = title, HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 4, 6, 3) };
            button.Click += (_, _) => run();
            panel.Children.Add(button);
            return button;
        }
        void Copy(TextBox value)
        {
            if (string.IsNullOrWhiteSpace(value.Text)) { notify("Generate or type a prompt first."); return; }
            try { Clipboard.SetText(value.Text); notify("Prompt copied."); }
            catch (System.Runtime.InteropServices.ExternalException) { notify("Couldn't access the clipboard. Select and copy the prompt instead."); }
        }
    }

    private void ShowStep(int next)
    {
        step = next;
        stepHeading.Text = next switch { 0 => "1 of 3 · Describe", 1 => "2 of 3 · Copy the prompts", _ => "3 of 3 · Import and add artwork" };
        for (int i = 0; i < steps.Length; i++) steps[i].Visibility = i == next ? Visibility.Visible : Visibility.Collapsed;
        if (IsLoaded) stepHeading.BringIntoView();
    }

    private MinionBehavior? Preview()
    {
        try
        {
            var data = CompanionPersonaJson.Parse(response.Text);
            preview.Text = $"Personality: {data.Personality}\nRoutine: {data.Routine}\n" +
                $"Click: {Describe(data.Click)}\nHover: {Describe(data.Hover)}\nTest: {Describe(data.Test)}";
            notify("");
            return data;
        }
        catch (InvalidDataException ex) { preview.Text = ""; notify(ex.Message); return null; }

        static string Describe(MinionReply reply) => $"{reply.Pose} · {(reply.Text.Length == 0 ? "(silent)" : reply.Text)}";
    }

    private void PreviewResponse() => Preview();

    private bool ApplyResponse()
    {
        if (Preview() is not { } valid) return false;
        apply(valid);
        return true;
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
        MinionBehavior? imported = null;
        var pane = new CharacterPromptPane(_ => { }, data => imported = data);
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
            !pane.behavior.Text.Contains(CompanionPersonaJson.Example, StringComparison.Ordinal) ||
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
        pane.ShowStep(2);
        pane.response.Text = CompanionPersonaJson.Example;
        if (pane.step != 2 || !pane.ApplyResponse() || imported is not { Personality: "Dry, overconfident, secretly helpful" } ||
            pane.preview.Text.Length == 0) throw new InvalidOperationException("Wizard JSON did not apply.");
        var previous = imported;
        pane.response.Text = CompanionPersonaJson.Example.Replace("\"version\": 1,", "\"version\": 1, \"version\": 1,", StringComparison.Ordinal);
        if (pane.ApplyResponse() || !ReferenceEquals(imported, previous))
            throw new InvalidOperationException("Invalid Wizard JSON changed the draft.");
    }
}
