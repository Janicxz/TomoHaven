using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace TomoHaven;

// The native Calendar still owns date selection, keyboard navigation and automation.
// These templates only replace its visuals while a custom TomoHaven palette is active.
internal static class CalendarTheme
{
    private static ResourceDictionary? styles;
    internal static Style CalendarStyle => (Style)(styles ??=
        (ResourceDictionary)XamlReader.Parse(Markup))[typeof(Calendar)];

    private const string Markup = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style x:Key="CalendarDayTomo" TargetType="CalendarDayButton">
            <Setter Property="Foreground" Value="{DynamicResource TomoHaven.Theme.Text}"/>
            <Setter Property="MinWidth" Value="28"/>
            <Setter Property="MinHeight" Value="24"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="CalendarDayButton">
                  <Border x:Name="Tile" CornerRadius="3" Padding="2" Margin="1" BorderThickness="1"
                          Background="Transparent" BorderBrush="Transparent">
                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsInactive" Value="True">
                      <Setter TargetName="Tile" Property="Opacity" Value=".55"/>
                    </Trigger>
                    <MultiDataTrigger>
                      <MultiDataTrigger.Conditions>
                        <Condition Binding="{Binding IsToday, RelativeSource={RelativeSource Self}}" Value="True"/>
                        <Condition Binding="{Binding IsTodayHighlighted, RelativeSource={RelativeSource AncestorType=Calendar}}" Value="True"/>
                      </MultiDataTrigger.Conditions>
                      <Setter TargetName="Tile" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Border}"/>
                    </MultiDataTrigger>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Tile" Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                      <Setter TargetName="Tile" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsSelected" Value="True">
                      <Setter TargetName="Tile" Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                      <Setter TargetName="Tile" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                      <Setter Property="FontWeight" Value="Bold"/>
                    </Trigger>
                    <Trigger Property="IsKeyboardFocused" Value="True">
                      <Setter TargetName="Tile" Property="BorderThickness" Value="2"/>
                      <Setter TargetName="Tile" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsBlackedOut" Value="True">
                      <Setter TargetName="Tile" Property="Opacity" Value=".4"/>
                    </Trigger>
                    <Trigger Property="IsEnabled" Value="False">
                      <Setter TargetName="Tile" Property="Opacity" Value=".35"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style x:Key="CalendarPeriodTomo" TargetType="CalendarButton">
            <Setter Property="Foreground" Value="{DynamicResource TomoHaven.Theme.Text}"/>
            <Setter Property="MinWidth" Value="46"/>
            <Setter Property="MinHeight" Value="25"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="CalendarButton">
                  <Border x:Name="Tile" CornerRadius="3" Padding="2" Margin="1" BorderThickness="1"
                          Background="Transparent" BorderBrush="Transparent">
                    <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsInactive" Value="True">
                      <Setter TargetName="Tile" Property="Opacity" Value=".55"/>
                    </Trigger>
                    <Trigger Property="HasSelectedDays" Value="True">
                      <Setter TargetName="Tile" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Border}"/>
                    </Trigger>
                    <Trigger Property="IsMouseOver" Value="True">
                      <Setter TargetName="Tile" Property="Background" Value="{DynamicResource TomoHaven.Theme.Background}"/>
                      <Setter TargetName="Tile" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsKeyboardFocused" Value="True">
                      <Setter TargetName="Tile" Property="BorderThickness" Value="2"/>
                      <Setter TargetName="Tile" Property="BorderBrush" Value="{DynamicResource TomoHaven.Theme.Accent}"/>
                    </Trigger>
                    <Trigger Property="IsEnabled" Value="False">
                      <Setter TargetName="Tile" Property="Opacity" Value=".35"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style x:Key="CalendarChromeTomo" TargetType="CalendarItem">
            <Setter Property="Background" Value="{DynamicResource TomoHaven.Theme.Surface}"/>
            <Setter Property="Foreground" Value="{DynamicResource TomoHaven.Theme.Text}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="CalendarItem">
                  <ControlTemplate.Resources>
                    <DataTemplate x:Key="{x:Static CalendarItem.DayTitleTemplateResourceKey}">
                      <TextBlock Text="{Binding}" Foreground="{DynamicResource TomoHaven.Theme.Text}"
                                 FontWeight="SemiBold" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                    </DataTemplate>
                  </ControlTemplate.Resources>
                  <Border x:Name="PART_Root" CornerRadius="4" Padding="3" BorderThickness="1"
                          BorderBrush="{DynamicResource TomoHaven.Theme.Border}" Background="{TemplateBinding Background}">
                    <Grid KeyboardNavigation.TabNavigation="Local">
                      <Grid.RowDefinitions>
                        <RowDefinition Height="28"/><RowDefinition Height="Auto"/>
                      </Grid.RowDefinitions>
                      <DockPanel Margin="1,0,1,3">
                        <Button x:Name="PART_PreviousButton" DockPanel.Dock="Left" Width="24" Padding="0"
                                Content="‹" AutomationProperties.Name="Previous period"/>
                        <Button x:Name="PART_NextButton" DockPanel.Dock="Right" Width="24" Padding="0"
                                Content="›" AutomationProperties.Name="Next period"/>
                        <Button x:Name="PART_HeaderButton" Margin="3,0" Padding="2,0"
                                FontWeight="SemiBold" HorizontalContentAlignment="Center"/>
                      </DockPanel>
                      <Grid x:Name="PART_MonthView" Grid.Row="1" KeyboardNavigation.TabNavigation="Once">
                        <Grid.ColumnDefinitions>
                          <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
                          <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
                        </Grid.ColumnDefinitions>
                        <Grid.RowDefinitions>
                          <RowDefinition Height="24"/><RowDefinition Height="24"/><RowDefinition Height="24"/>
                          <RowDefinition Height="24"/><RowDefinition Height="24"/><RowDefinition Height="24"/>
                          <RowDefinition Height="24"/>
                        </Grid.RowDefinitions>
                      </Grid>
                      <Grid x:Name="PART_YearView" Grid.Row="1" Visibility="Collapsed" KeyboardNavigation.TabNavigation="Once">
                        <Grid.ColumnDefinitions>
                          <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
                        </Grid.ColumnDefinitions>
                        <Grid.RowDefinitions>
                          <RowDefinition/><RowDefinition/><RowDefinition/>
                        </Grid.RowDefinitions>
                      </Grid>
                      <Border x:Name="PART_DisabledVisual" Grid.RowSpan="2" Visibility="Collapsed"
                              Background="{DynamicResource TomoHaven.Theme.Background}" Opacity=".45"/>
                    </Grid>
                  </Border>
                  <ControlTemplate.Triggers>
                    <DataTrigger Binding="{Binding DisplayMode, RelativeSource={RelativeSource AncestorType=Calendar}}" Value="Year">
                      <Setter TargetName="PART_MonthView" Property="Visibility" Value="Collapsed"/>
                      <Setter TargetName="PART_YearView" Property="Visibility" Value="Visible"/>
                    </DataTrigger>
                    <DataTrigger Binding="{Binding DisplayMode, RelativeSource={RelativeSource AncestorType=Calendar}}" Value="Decade">
                      <Setter TargetName="PART_MonthView" Property="Visibility" Value="Collapsed"/>
                      <Setter TargetName="PART_YearView" Property="Visibility" Value="Visible"/>
                    </DataTrigger>
                    <Trigger Property="IsEnabled" Value="False">
                      <Setter TargetName="PART_DisabledVisual" Property="Visibility" Value="Visible"/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
          <Style TargetType="Calendar">
            <Setter Property="Foreground" Value="{DynamicResource TomoHaven.Theme.Text}"/>
            <Setter Property="Background" Value="{DynamicResource TomoHaven.Theme.Surface}"/>
            <Setter Property="CalendarButtonStyle" Value="{StaticResource CalendarPeriodTomo}"/>
            <Setter Property="CalendarDayButtonStyle" Value="{StaticResource CalendarDayTomo}"/>
            <Setter Property="CalendarItemStyle" Value="{StaticResource CalendarChromeTomo}"/>
            <Setter Property="Template">
              <Setter.Value>
                <ControlTemplate TargetType="Calendar">
                  <StackPanel x:Name="PART_Root" HorizontalAlignment="Center" KeyboardNavigation.TabNavigation="Once">
                    <CalendarItem x:Name="PART_CalendarItem" Style="{TemplateBinding CalendarItemStyle}"/>
                  </StackPanel>
                </ControlTemplate>
              </Setter.Value>
            </Setter>
          </Style>
        </ResourceDictionary>
        """;
}
