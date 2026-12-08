using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TomoHaven;

internal static class ThemeVisual
{
    internal const string BorderKey = "TomoHaven.Theme.Border";
    internal const string SurfaceKey = "TomoHaven.Theme.Surface";
    internal const string AccentKey = "TomoHaven.Theme.Accent";
    private const string TextKey = "TomoHaven.Theme.Text";
    private const string BackgroundKey = "TomoHaven.Theme.Background";
    private const string FocusKey = "TomoHaven.Theme.Focus";
    private static readonly Type[] StyledTypes =
        [typeof(Label), typeof(Button), typeof(CheckBox), typeof(Expander), typeof(TextBox), typeof(ComboBox),
            typeof(ComboBoxItem), typeof(ListBox), typeof(ListBoxItem), typeof(TabControl), typeof(TabItem)];
    private static ResourceDictionary? controlStyles;
    private static string[]? fontNames;
    internal static string[] FontsOnPc() => fontNames ??= Fonts.SystemFontFamilies.Select(f => f.Source)
        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();

    internal static string EffectiveFont(string requested) =>
        FontsOnPc().FirstOrDefault(f => f.Equals(requested, StringComparison.OrdinalIgnoreCase)) ??
        SystemFonts.MessageFontFamily.Source;

    internal static void Apply(Window window, ThemePalette? palette, bool clearOuterBackground = false)
    {
        if (palette is null || SystemParameters.HighContrast)
        {
            foreach (Type t in StyledTypes) window.Resources.Remove(t);
            window.Resources.Remove(FocusKey);
            window.Resources.Remove(typeof(Calendar));
            if (clearOuterBackground && !SystemParameters.HighContrast) window.Background = Brushes.Transparent;
            else window.SetResourceReference(Control.BackgroundProperty, SystemColors.WindowBrushKey);
            window.SetResourceReference(Control.ForegroundProperty, SystemColors.WindowTextBrushKey);
            window.SetResourceReference(Control.FontFamilyProperty, SystemFonts.MessageFontFamilyKey);
            window.SetResourceReference(Control.FontSizeProperty, SystemFonts.MessageFontSizeKey);
            window.Resources[BorderKey] = SystemColors.ActiveBorderBrush;
            window.Resources[SurfaceKey] = SystemColors.WindowBrush;
            window.Resources[AccentKey] = SystemColors.WindowTextBrush;
            return;
        }

        var text = Paint(palette.Text);
        var accent = Paint(palette.Accent);
        var background = Paint(palette.Background);
        window.Background = clearOuterBackground ? Brushes.Transparent : background;
        window.Resources[TextKey] = text;
        window.Resources[BackgroundKey] = background;
        window.Foreground = text;
        window.FontFamily = new FontFamily(EffectiveFont(palette.Font));
        window.FontSize = palette.Size;
        window.Resources[BorderKey] = Paint(palette.Border);
        window.Resources[SurfaceKey] = Paint(palette.Surface);
        window.Resources[AccentKey] = accent;

        var adorner = new FrameworkElementFactory(typeof(Rectangle));
        adorner.SetValue(Shape.StrokeProperty, accent);
        adorner.SetValue(Shape.StrokeThicknessProperty, 2.0);
        adorner.SetValue(Shape.StrokeDashArrayProperty, new DoubleCollection([2, 1]));
        adorner.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
        adorner.SetValue(UIElement.IsHitTestVisibleProperty, false);
        var focus = new Style(typeof(Control));
        focus.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = adorner }));
        window.Resources[FocusKey] = focus;
        window.Resources[typeof(Calendar)] = CalendarTheme.CalendarStyle;
        controlStyles ??= (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(ControlStyles);
        foreach (Type t in StyledTypes)
            if (!ReferenceEquals(window.Resources[t], controlStyles[t])) window.Resources[t] = controlStyles[t];
    }

    // Keep the stock templates for System and Windows high contrast. These styles are
    // parsed once, and use dynamic brush references so repeated previews don't rebuild templates.
    private const string ControlStyles = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="Frame" TargetType="Control">
            <Setter Property="Foreground" Value="{DynamicResource TomoHaven.Theme.Text}"/>
            <Setter Property="Background" Value="{DynamicResource TomoHaven.Theme.Surface}"/>
            <Setter Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Border}"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="FocusVisualStyle" Value="{DynamicResource TomoHaven.Theme.Focus}"/>
            <Style.Triggers>
              <Trigger Property="IsEnabled" Value="False">
                <Setter Property="Foreground" Value="{DynamicResource TomoHaven.Theme.Border}"/>
              </Trigger>
            </Style.Triggers>
          </Style>
          <Style TargetType="Label" BasedOn="{StaticResource Frame}">
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="BorderThickness" Value="0"/>
          </Style>
          <Style TargetType="CheckBox" BasedOn="{StaticResource Frame}"/>
          <Style TargetType="Expander" BasedOn="{StaticResource Frame}"/>
          <Style TargetType="Button" BasedOn="{StaticResource Frame}">
            <Setter Property="Padding" Value="9,5"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="Button">
                  <Border x:Name="Chrome" Background="{TemplateBinding Background}"
                          BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                          CornerRadius="4" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
                    <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                                      VerticalAlignment="{TemplateBinding VerticalContentAlignment}"
                                      RecognizesAccessKey="True"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsDefaulted" Value="True">
                      <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsPressed" Value="True">
                      <Setter TargetName="Chrome" Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                      <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="TextBox" BasedOn="{StaticResource Frame}">
            <Setter Property="Padding" Value="5,3"/>
            <Setter Property="CaretBrush" Value="{DynamicResource TomoHaven.Theme.Text}"/>
            <Setter Property="SelectionBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
            <Setter Property="SelectionOpacity" Value="0.35"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="TextBox">
                  <Border x:Name="Chrome" Background="{TemplateBinding Background}"
                          BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                          CornerRadius="4" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
                    <ScrollViewer x:Name="PART_ContentHost" Focusable="False"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsKeyboardFocusWithin" Value="True">
                      <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsReadOnly" Value="True">
                      <Setter TargetName="Chrome" Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="ComboBox" BasedOn="{StaticResource Frame}">
            <Setter Property="Padding" Value="6,4"/>
            <Style.Triggers>
              <Trigger Property="IsEditable" Value="False">
                <Setter Property="Template">
                  <Setter.Value>
                    <ControlTemplate TargetType="ComboBox">
                      <Grid>
                        <ToggleButton Focusable="False" ClickMode="Press" Background="{TemplateBinding Background}"
                                      HorizontalContentAlignment="Stretch" VerticalContentAlignment="Stretch"
                                      BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                                      IsChecked="{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}">
                          <ToggleButton.Template>
                            <ControlTemplate TargetType="ToggleButton">
                              <Border x:Name="Chrome" Background="{TemplateBinding Background}"
                                      BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                                      CornerRadius="4" SnapsToDevicePixels="True">
                                <ContentPresenter/>
                              </Border>
                              <ControlTemplate.Triggers>
                                <Trigger Property="IsMouseOver" Value="True">
                                  <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                                </Trigger>
                                <Trigger Property="IsChecked" Value="True">
                                  <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                                </Trigger>
                              </ControlTemplate.Triggers>
                            </ControlTemplate>
                          </ToggleButton.Template>
                          <Grid Margin="{TemplateBinding Padding}">
                            <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="20"/></Grid.ColumnDefinitions>
                            <ContentPresenter IsHitTestVisible="False"
                                              Content="{TemplateBinding SelectionBoxItem}"
                                              ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"
                                              ContentTemplateSelector="{TemplateBinding ItemTemplateSelector}"
                                              ContentStringFormat="{TemplateBinding SelectionBoxItemStringFormat}"
                                              VerticalAlignment="Center"/>
                            <Path Grid.Column="1" Stroke="{TemplateBinding Foreground}" StrokeThickness="1.5"
                                  Data="M 0 0 L 4 4 L 8 0" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                          </Grid>
                        </ToggleButton>
                        <Popup x:Name="PART_Popup" Placement="Bottom" AllowsTransparency="True" Focusable="False"
                               IsOpen="{TemplateBinding IsDropDownOpen}">
                          <Border MinWidth="{TemplateBinding ActualWidth}" MaxHeight="{TemplateBinding MaxDropDownHeight}"
                                  TextElement.Foreground="{TemplateBinding Foreground}"
                                  TextElement.FontFamily="{TemplateBinding FontFamily}" TextElement.FontSize="{TemplateBinding FontSize}"
                                  Background="{DynamicResource TomoHaven.Theme.Surface}" BorderThickness="1" CornerRadius="4"
                                  BorderBrush="{DynamicResource TomoHaven.Theme.Border}">
                            <ScrollViewer CanContentScroll="True" HorizontalScrollBarVisibility="Auto" VerticalScrollBarVisibility="Auto">
                              <ItemsPresenter/>
                            </ScrollViewer>
                          </Border>
                        </Popup>
                      </Grid>
                    </ControlTemplate>
                  </Setter.Value>
                </Setter>
              </Trigger>
            </Style.Triggers>
          </Style>
          <Style x:Key="Item" TargetType="ContentControl" BasedOn="{StaticResource Frame}">
            <Setter Property="Padding" Value="6,4"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="ContentControl">
                  <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                          BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
                    <ContentPresenter ContentSource="Content"
                                      HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"
                                      VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
                  </Border>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
            <Setter Property="BorderBrush" Value="Transparent"/>
            <Style.Triggers>
              <Trigger Property="IsMouseOver" Value="True">
                <Setter Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                <Setter Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
              </Trigger>
            </Style.Triggers>
          </Style>
          <Style TargetType="ComboBoxItem" BasedOn="{StaticResource Item}">
            <Style.Triggers>
              <Trigger Property="IsHighlighted" Value="True">
                <Setter Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                <Setter Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
              </Trigger>
              <Trigger Property="IsSelected" Value="True">
                <Setter Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
              </Trigger>
            </Style.Triggers>
          </Style>
          <Style TargetType="ListBoxItem" BasedOn="{StaticResource Item}">
            <Style.Triggers>
              <Trigger Property="IsSelected" Value="True">
                <Setter Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                <Setter Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
              </Trigger>
            </Style.Triggers>
          </Style>
          <Style TargetType="ListBox" BasedOn="{StaticResource Frame}"/>
          <Style TargetType="TabControl" BasedOn="{StaticResource Frame}"/>
          <Style TargetType="TabItem" BasedOn="{StaticResource Frame}">
            <Setter Property="Padding" Value="9,5"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="TabItem">
                  <Border x:Name="Chrome" Background="{TemplateBinding Background}"
                          BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"
                          Padding="{TemplateBinding Padding}">
                    <ContentPresenter ContentSource="Header" RecognizesAccessKey="True"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsSelected" Value="True">
                      <Setter TargetName="Chrome" Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                      <Setter TargetName="Chrome" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """;

    private static SolidColorBrush Paint(string hex)
    {
        ThemePalette.TryColor(hex, out var color);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

internal sealed partial class Dashboard
{
    private ThemeDocument themes = ThemeDocument.Default;
    private readonly TextBlock themeNotice = new() { TextWrapping = TextWrapping.Wrap };
    private ThemeSettings? activeThemeEditor;
    private ThemePalette? currentPalette;

    private void InitTheme(StackPanel panel, Panel actions)
    {
        if (!smoke) {
            var saved = new ThemeFiles(layoutFiles.Folder).Read();
            themes = saved.Document;
            themeNotice.Text = saved.Warning ?? "";
        }
        AddButton(actions, "_Theme settings", ShowThemeSettings);
        panel.Children.Add(themeNotice);
        SystemParameters.StaticPropertyChanged += ThemeSystemChanged;
        Closed += (_, _) => SystemParameters.StaticPropertyChanged -= ThemeSystemChanged;
    }

    private void ThemeSystemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.HighContrast) && !string.IsNullOrEmpty(e.PropertyName)) return;
        if (Dispatcher.HasShutdownStarted) return;
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            if (activeThemeEditor is { } editor) editor.RefreshPreview();
            else ApplyProfileTheme();
        }));
    }

    private void ApplyProfileTheme()
    {
        if (activeThemeEditor is null)
        {
            currentPalette = themes.Resolve(layout.Profile, SystemParameters.HighContrast);
            ThemeVisual.Apply(this, currentPalette, clearOuterBackground: true);
            if (settingsWindow is { } menu) StyleDialog(menu);
        }
    }

    private void ShowThemeSettings()
    {
        if (smoke || !IsVisible || activeThemeEditor is not null) return;
        var dialog = new ThemeSettings(themes, layout.Profile, palette => ThemeVisual.Apply(this, palette, clearOuterBackground: true)) { Owner = SettingsOwner };
        activeThemeEditor = dialog;
        try
        {
            if (dialog.ShowDialog() != true || dialog.Saved is not { } next) return;
            try
            {
                new ThemeFiles(layoutFiles.Folder).Save(next);
                themes = next;
                themeNotice.Text = "";
            }
            catch (Exception ex) when (MinionPackage.IsInputError(ex))
            { themeNotice.Text = "Couldn't save the theme. The previous theme is still selected."; }
        }
        finally
        {
            activeThemeEditor = null;
            ApplyProfileTheme();
        }
    }

    private void StyleDialog(Window window) => ThemeVisual.Apply(window, currentPalette);
}
