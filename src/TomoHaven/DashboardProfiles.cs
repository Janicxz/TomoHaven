using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Forms = System.Windows.Forms;

namespace TomoHaven;

internal sealed partial class Dashboard
{
    private readonly ComboBox profilePicker = new() { MinWidth = 160, Margin = new Thickness(0, 3, 0, 5),
        HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock profileMessage = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock shortcutStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly WrapPanel quickActions = new();
    private ProfileDocument profileData = ProfileDocument.Defaults();
    private bool syncingProfilePicker;
    private bool cycleRegistered;
    private const int CycleId = 2;

    private void InitProfiles(StackPanel panel)
    {
        if (!smoke) (profileData, profileMessage.Text) = new ProfileFiles(layoutFiles.Folder).Read();
        panel.Children.Add(new Label { Content = "Activity _profile", Target = profilePicker });
        AutomationProperties.SetName(profilePicker, "Activity profile");
        profilePicker.ItemsSource = LayoutDocument.Profiles;
        profilePicker.SelectionChanged += (_, _) =>
        {
            if (!syncingProfilePicker && profilePicker.SelectedItem is string name) SelectProfile(name);
        };
        panel.Children.Add(profilePicker);
        panel.Children.Add(shortcutStatus);
        panel.Children.Add(profileMessage);
        var config = new WrapPanel();
        AddButton(config, "Edit _profiles", EditProfiles);
        panel.Children.Add(config);
        panel.Children.Add(quickActions);
        RefreshProfile();
    }

    private void RefreshProfile()
    {
        syncingProfilePicker = true;
        try { profilePicker.SelectedItem = layout.Profile; }
        finally { syncingProfilePicker = false; }

        var current = profileData.Get(layout.Profile);
        quickActions.Children.Clear();
        foreach (var action in current.Actions) AddButton(quickActions, action.Name.Replace("_", "__"), () => InvokeAction(action));
        shortcutStatus.Text = cycleRegistered
            ? $"{ProfileDocument.Shortcut(profileData.CycleKey)} cycles activity profiles."
            : $"{ProfileDocument.Shortcut(profileData.CycleKey)} is unavailable. Use the profile picker or tray, or remap it in Edit profiles.";
        RefreshReaction();
    }

    private void RegisterProfileKey()
    {
        if (source is not { IsDisposed: false } || smoke) return;
        UnregisterProfileKey();
        cycleRegistered = WindowsNative.RegisterHotKey(source.Handle, CycleId, WindowsNative.HotkeyModifiers,
            (uint)profileData.CycleKey);
        RefreshProfile();
    }

    private void UnregisterProfileKey()
    {
        if (cycleRegistered && source is { IsDisposed: false }) WindowsNative.UnregisterHotKey(source.Handle, CycleId);
        cycleRegistered = false;
    }

    internal void AddProfileTrayMenu(Forms.ContextMenuStrip menu)
    {
        var sub = new Forms.ToolStripMenuItem("Activity profile");
        foreach (var name in LayoutDocument.Profiles)
        {
            var item = new Forms.ToolStripMenuItem(name);
            item.Click += (_, _) => SelectProfile(name);
            sub.DropDownItems.Add(item);
        }
        sub.DropDownOpening += (_, _) =>
        {
            foreach (Forms.ToolStripMenuItem item in sub.DropDownItems) item.Checked = item.Text == layout.Profile;
        };
        menu.Items.Add(sub);
    }

    private void CycleProfile() => SelectProfile(ProfileDocument.Next(layout.Profile));

    private void SelectProfile(string name)
    {
        if (name == layout.Profile) return;
        try
        {
            // Preserve a fresh valid edit to other settings instead of overwriting it with stale widget state.
            var result = layoutFiles.Read();
            if (result.Warning is not null)
            {
                profileMessage.Text = "Fix or reset the invalid layout before changing profiles.";
                RefreshProfile();
                return;
            }
            var next = (result.Layout ?? layout) with { Profile = name };
            layoutFiles.Save(next);
            ApplyLayout(next);
            profileMessage.Text = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            profileMessage.Text = "Could not save the selected profile.";
            RefreshProfile();
        }
    }

    private void EditProfiles()
    {
        if (smoke || !IsVisible) return;
        var dialog = new ProfileSettings(new ProfileFiles(layoutFiles.Folder), profileData, layout.Profile) { Owner = SettingsOwner };
        StyleDialog(dialog);
        if (dialog.ShowDialog() != true || dialog.Saved is not { } saved) return;
        profileData = saved;
        profileMessage.Text = "";
        RegisterProfileKey();
    }

    private void InvokeAction(QuickAction action)
    {
        try
        {
            if (!action.IsValid()) return;
            if (action.Kind != "Built-in") QuickAction.OpenTarget(action.Kind, action.Target);
            else switch (action.Target)
            {
                case "Hide dashboard": Hide(); break;
                case "Test companion reaction": Trigger(); break;
                case "Calculator":
                    QuickAction.OpenTarget("App", Path.Combine(Environment.SystemDirectory, "calc.exe"));
                    break;
                case "Documents":
                    var path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    QuickAction.OpenTarget("Folder", path);
                    break;
            }
            profileMessage.Text = "";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException or IOException
            or UnauthorizedAccessException)
        { profileMessage.Text = "Could not open that action. Check its target in Edit profiles."; }
    }

    internal bool ProfilesRendered => quickActions.Children.Count > 0 && profilePicker.SelectedItem is "Everyday";
}
