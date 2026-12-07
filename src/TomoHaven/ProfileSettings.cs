using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace TomoHaven;

internal sealed class ProfileSettings : Window
{
    private readonly ProfileFiles store;
    private readonly ComboBox profiles = new();
    private readonly ComboBox hotkeys = new();
    private readonly ComboBox kinds = new();
    private readonly ComboBox builtIns = new();
    private readonly ListBox actions = new() { Height = 110, DisplayMemberPath = nameof(QuickAction.Name) };
    private readonly TextBox name = new() { MaxLength = 48 };
    private readonly TextBox target = new() { MaxLength = 1024 };
    private readonly Label targetLabel = new();
    private readonly Button browse = new() { Content = "_Browse…", Padding = new Thickness(7, 3, 7, 3) };
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) };
    private readonly CheckBox quiet = new() { Content = "_Quiet profile (mute automatic companion chatter)" };
    private ProfileDocument draft;
    private bool filling;

    internal ProfileDocument? Saved { get; private set; }

    internal ProfileSettings(ProfileFiles store, ProfileDocument current, string active)
    {
        this.store = store;
        draft = current;
        Title = "Activity profiles";
        Width = 530;
        Height = 735;
        MinHeight = 350;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock
        {
            Text = "Edit each profile's quick actions. Nothing opens until you select an action on the dashboard.",
            TextWrapping = TextWrapping.Wrap
        });
        Setup(panel, "_Profile", profiles);
        Setup(panel, "Cycle _shortcut", hotkeys);
        panel.Children.Add(quiet);
        Setup(panel, "Saved _actions", actions);
        Setup(panel, "Action _name", name);
        Setup(panel, "Action t_ype", kinds);
        panel.Children.Add(targetLabel);
        panel.Children.Add(target);
        panel.Children.Add(builtIns);
        panel.Children.Add(browse);

        var edit = new WrapPanel();
        Add(edit, "_Add action", () => Edit(replace: false));
        Add(edit, "_Replace selected", () => Edit(replace: true));
        Add(edit, "_Delete selected", Delete);
        panel.Children.Add(edit);
        panel.Children.Add(message);
        var buttons = new WrapPanel();
        Add(buttons, "_Save profiles", Save);
        var cancel = new Button { Content = "_Cancel", IsCancel = true, Padding = new Thickness(9, 4, 9, 4) };
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        profiles.ItemsSource = LayoutDocument.Profiles;
        hotkeys.ItemsSource = ProfileDocument.Keys.Select(ProfileDocument.Shortcut).ToArray();
        hotkeys.SelectedIndex = Array.IndexOf(ProfileDocument.Keys, current.CycleKey);
        builtIns.ItemsSource = QuickAction.BuiltIns;
        kinds.ItemsSource = QuickAction.Kinds;
        kinds.SelectedIndex = 0;
        builtIns.SelectedIndex = 0;
        profiles.SelectionChanged += (_, _) => Fill();
        kinds.SelectionChanged += (_, _) => RefreshTarget();
        browse.Click += (_, _) => Browse();
        actions.SelectionChanged += (_, _) =>
        {
            if (actions.SelectedItem is not QuickAction action) return;
            name.Text = action.Name;
            kinds.SelectedItem = action.Kind;
            if (action.Kind == "Built-in") builtIns.SelectedItem = action.Target;
            else target.Text = action.Target;
        };
        quiet.Checked += (_, _) => SaveQuiet();
        quiet.Unchecked += (_, _) => SaveQuiet();
        profiles.SelectedItem = active;
        RefreshTarget();
    }

    private static void Setup(Panel panel, string label, Control target)
    {
        panel.Children.Add(new Label { Content = label, Target = target });
        AutomationProperties.SetName(target, label.Replace("_", ""));
        panel.Children.Add(target);
    }

    private static void Add(Panel panel, string label, Action click)
    {
        var b = new Button { Content = label, Margin = new Thickness(0, 5, 5, 0), Padding = new Thickness(9, 4, 9, 4) };
        b.Click += (_, _) => click();
        panel.Children.Add(b);
    }

    private string Active => profiles.SelectedItem as string ?? LayoutDocument.Profiles[0];
    private string Kind => kinds.SelectedItem as string ?? "Built-in";

    private void Fill()
    {
        filling = true;
        try
        {
            var profile = draft.Get(Active);
            quiet.IsChecked = profile.Quiet;
            actions.ItemsSource = profile.Actions;
            name.Clear();
            target.Clear();
            message.Text = "";
        }
        finally { filling = false; }
    }

    private void RefreshTarget()
    {
        bool local = Kind is "App" or "File" or "Folder";
        target.Visibility = Kind == "Built-in" ? Visibility.Collapsed : Visibility.Visible;
        builtIns.Visibility = Kind == "Built-in" ? Visibility.Visible : Visibility.Collapsed;
        browse.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        targetLabel.Content = Kind == "Built-in" ? "_Built-in action" : Kind == "Website" ? "_HTTPS or HTTP address" : "_Local path";
        targetLabel.Target = Kind == "Built-in" ? builtIns : target;
        AutomationProperties.SetName(targetLabel.Target, ((string)targetLabel.Content).Replace("_", ""));
    }

    private void Browse()
    {
        if (Kind == "Folder")
        {
            using var dialog = new Forms.FolderBrowserDialog { ShowNewFolderButton = false };
            if (dialog.ShowDialog() == Forms.DialogResult.OK) target.Text = dialog.SelectedPath;
        }
        else
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                CheckFileExists = true,
                Filter = Kind == "App" ? "Windows applications (*.exe)|*.exe" :
                    "Supported files|*.txt;*.md;*.pdf;*.png;*.jpg;*.jpeg;*.gif;*.webp;*.csv;*.mp4;*.mkv;*.mp3;*.wav"
            };
            if (dialog.ShowDialog(this) == true) target.Text = dialog.FileName;
        }
    }

    private void Set(LocalProfile replacement) =>
        draft = draft with { Entries = draft.Entries.Select(x => x.Name == replacement.Name ? replacement : x).ToArray() };

    private void SaveQuiet()
    {
        if (!filling) Set(draft.Get(Active) with { Quiet = quiet.IsChecked == true });
    }

    private void Edit(bool replace)
    {
        var profile = draft.Get(Active);
        if (replace && actions.SelectedIndex < 0) { message.Text = "Select an action to replace."; return; }
        if (!replace && profile.Actions.Length >= 8) { message.Text = "A profile can have up to eight actions."; return; }
        string value = Kind == "Built-in" ? builtIns.SelectedItem as string ?? "" : target.Text.Trim();
        var action = new QuickAction(name.Text.Trim(), Kind, value);
        if (!action.IsValid()) { message.Text = "Enter a name and a valid target for the selected action type."; return; }
        var entries = profile.Actions.ToList();
        if (replace) entries[actions.SelectedIndex] = action;
        else entries.Add(action);
        Set(profile with { Actions = entries.ToArray() });
        Fill();
    }

    private void Delete()
    {
        if (actions.SelectedIndex < 0) return;
        var profile = draft.Get(Active);
        Set(profile with { Actions = profile.Actions.Where((_, index) => index != actions.SelectedIndex).ToArray() });
        Fill();
    }

    private void Save()
    {
        if (hotkeys.SelectedIndex < 0) return;
        var value = draft with { CycleKey = ProfileDocument.Keys[hotkeys.SelectedIndex] };
        try
        {
            store.Save(value);
            Saved = value;
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { message.Text = "Could not save your profile preferences."; }
    }
}
