using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Calendar = System.Windows.Controls.Calendar;

namespace TomoHaven;

internal sealed record AgendaDate(string Title, DateOnly First, DateOnly LastInclusive)
{
    internal bool IsOn(DateOnly day) => day >= First && day <= LastInclusive;
}

internal static class LocalTime
{
    internal static DateTimeOffset InZone(DateTimeOffset utc, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(utc, zone);
    internal static string IsoWeek(DateOnly date)
    {
        var day = date.ToDateTime(TimeOnly.MinValue);
        return $"{ISOWeek.GetYear(day)}-W{ISOWeek.GetWeekOfYear(day):00}";
    }
    internal static DateOnly MonthStart(DateOnly date, DayOfWeek firstDay)
    {
        var first = new DateOnly(date.Year, date.Month, 1);
        return first.AddDays(-((7 + (int)first.DayOfWeek - (int)firstDay) % 7));
    }
}

internal sealed class Countdown
{
    private TimeSpan budget;
    private TimeSpan started;
    private bool running;
    internal bool Running => running;
    internal TimeSpan Remaining(TimeSpan now) => running ? MaxZero(budget - (now - started)) : budget;
    internal void Start(TimeSpan duration, TimeSpan now) { budget = duration; started = now; running = true; }
    internal void Pause(TimeSpan now) { budget = Remaining(now); running = false; }
    internal void Resume(TimeSpan now) { if (budget > TimeSpan.Zero) { started = now; running = true; } }
    internal void Reset() { budget = TimeSpan.Zero; running = false; }
    private static TimeSpan MaxZero(TimeSpan value) => value < TimeSpan.Zero ? TimeSpan.Zero : value;
}

internal sealed class LocalTimeWidgets : StackPanel
{
    private readonly TextBlock clock = new() { FontSize = 18, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock agendaTitle = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 2) };
    private readonly TextBlock agenda = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock timerLabel = new() { FontSize = 14 };
    private readonly Expander timerDetailsExpander = new() { Header = "_Timer and focus", Margin = new Thickness(0, 3, 0, 0) };
    private readonly CheckBox monday = new() { Content = "Start weeks on _Monday", IsChecked = true };
    private readonly Expander preferences = new() { Header = "Calendar _settings", Margin = new Thickness(0, 4, 0, 5) };
    private readonly Calendar calendar = new() { SelectionMode = CalendarSelectionMode.SingleDate };
    private readonly Grid weeks = new() { Margin = new Thickness(0, 32, 6, 0) };
    private readonly TextBox minutes = new() { Text = "5", MinWidth = 45, Margin = new Thickness(3) };
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly Countdown countdown = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly IReadOnlyList<AgendaDate> entries;
    private TimeZoneInfo zone = TimeZoneInfo.Local;
    private DateOnly today;
    private bool hasRun;
    private string timerKind = "Countdown";

    internal LocalTimeWidgets(IReadOnlyList<AgendaDate>? agendaEntries = null)
    {
        entries = agendaEntries ?? [];
        clock.TextWrapping = TextWrapping.Wrap;
        Children.Add(clock);
        var calendarSettings = new StackPanel();
        preferences.Content = calendarSettings;
        Children.Add(preferences);
        var zonePicker = new ComboBox
        {
            ItemsSource = TimeZoneInfo.GetSystemTimeZones(),
            DisplayMemberPath = nameof(TimeZoneInfo.DisplayName),
            SelectedValuePath = nameof(TimeZoneInfo.Id),
            SelectedValue = TimeZoneInfo.Local.Id,
            MaxWidth = 240,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Time zone for the clock and calendar"
        };
        calendarSettings.Children.Add(new Label { Content = "_Time zone", Target = zonePicker });
        calendarSettings.Children.Add(zonePicker);
        zonePicker.SelectionChanged += (_, _) =>
        {
            if (zonePicker.SelectedItem is TimeZoneInfo selected)
            {
                zone = selected;
                Tick();
            }
        };
        calendarSettings.Children.Add(monday);
        monday.Checked += (_, _) => RefreshWeeks();
        monday.Unchecked += (_, _) => RefreshWeeks();
        calendar.DisplayDateStart = new DateTime(1900, 1, 1);
        calendar.DisplayDateEnd = new DateTime(2099, 12, 31);
        minutes.TextChanged += (_, _) => RefreshTimer();
        calendar.IsTodayHighlighted = false; // Today follows the selected zone, not the host's Calendar highlight.
        calendar.DisplayMode = CalendarMode.Month;
        // WPF's native calendar has a natural minimum size. Scale the calendar and
        // ISO column together only when necessary, so neither one forces scrolling.
        calendar.Language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        AutomationProperties.SetName(calendar, "Calendar");
        var month = new StackPanel { Orientation = Orientation.Horizontal };
        month.Children.Add(weeks);
        month.Children.Add(calendar);
        Children.Add(new Viewbox
        {
            Child = month, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        calendar.SelectedDatesChanged += (_, _) => RefreshAgenda();
        calendar.DisplayDateChanged += (_, _) => RefreshWeeks();
        calendar.DisplayModeChanged += (_, _) => RefreshWeeks();
        Children.Add(agendaTitle);
        Children.Add(agenda);

        var timerActions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        timerActions.Children.Add(new Label { Content = "Countdown _minutes", Target = minutes });
        timerActions.Children.Add(minutes);
        AddButton(timerActions, "_Start countdown", () =>
        {
            if (int.TryParse(minutes.Text, out int value) && value is >= 1 and <= 1440)
                Start(value, "Countdown");
            else timerLabel.Text = "Enter 1 to 1440 minutes.";
        });
        AddButton(timerActions, "_Focus 25 min", () => Start(25, "Focus"));
        AddButton(timerActions, "_Pause / resume", () =>
        {
            if (countdown.Running) countdown.Pause(elapsed.Elapsed);
            else countdown.Resume(elapsed.Elapsed);
            RefreshTimer();
        });
        AddButton(timerActions, "_Reset timer", () => { countdown.Reset(); hasRun = false; RefreshTimer(); });
        var timerDetails = new StackPanel();
        timerLabel.TextWrapping = TextWrapping.Wrap;
        timerDetails.Children.Add(timerLabel);
        timerDetails.Children.Add(timerActions);
        timerDetailsExpander.Content = timerDetails;
        Children.Add(timerDetailsExpander);
        timer.Tick += (_, _) => Tick();
        IsVisibleChanged += (_, _) => { if (IsVisible) { Tick(); timer.Start(); } else timer.Stop(); };
        today = CurrentDay();
        calendar.SelectedDate = today.ToDateTime(TimeOnly.MinValue);
        calendar.DisplayDate = calendar.SelectedDate.Value;
        RefreshWeeks();
        Tick();
    }

    private static void AddButton(Panel panel, string title, Action run)
    {
        var button = new Button { Content = title, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(3) };
        button.Click += (_, _) => run();
        panel.Children.Add(button);
    }

    private DateOnly CurrentDay() => DateOnly.FromDateTime(LocalTime.InZone(DateTimeOffset.UtcNow, zone).DateTime);

    private void RefreshWeeks()
    {
        var firstDay = monday.IsChecked == true ? DayOfWeek.Monday : CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        calendar.FirstDayOfWeek = firstDay;
        weeks.Children.Clear();
        weeks.RowDefinitions.Clear();
        if (calendar.DisplayMode != CalendarMode.Month) return;
        DateOnly start = LocalTime.MonthStart(DateOnly.FromDateTime(calendar.DisplayDate), firstDay);
        for (int row = 0; row < 6; row++)
        {
            var day = start.AddDays(row * 7);
            // Give each display row the ISO week containing its Thursday even when Sunday is first.
            var thursday = day.AddDays((7 + (int)DayOfWeek.Thursday - (int)day.DayOfWeek) % 7);
            weeks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string iso = LocalTime.IsoWeek(thursday);
            var text = new TextBlock { Text = iso[5..], Height = 19, FontSize = 10, ToolTip = iso };
            AutomationProperties.SetName(text, iso);
            Grid.SetRow(text, row);
            weeks.Children.Add(text);
        }
    }

    private void RefreshAgenda()
    {
        var chosen = DateOnly.FromDateTime(calendar.SelectedDate ?? today.ToDateTime(TimeOnly.MinValue));
        agendaTitle.Text = $"{chosen:d} · {LocalTime.IsoWeek(chosen)}{(chosen == today ? " · Today" : "")}";
        if (entries.Count == 0)
        {
            agenda.Visibility = Visibility.Collapsed;
            return;
        }
        var names = entries.Where(x => x.IsOn(chosen)).Select(x => x.Title).ToArray();
        agenda.Text = names.Length == 0 ? "No events scheduled." : string.Join(Environment.NewLine, names);
    }

    private void Start(int value, string kind)
    {
        timerKind = kind;
        hasRun = true;
        countdown.Start(TimeSpan.FromMinutes(value), elapsed.Elapsed);
        RefreshTimer();
    }

    private void RefreshTimer()
    {
        var remaining = countdown.Remaining(elapsed.Elapsed);
        if (remaining == TimeSpan.Zero && countdown.Running) countdown.Pause(elapsed.Elapsed);
        var rounded = TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
        var formatted = $"{(int)rounded.TotalHours:00}:{rounded.Minutes:00}:{rounded.Seconds:00}";
        timerLabel.Text = !hasRun ? "Timer ready" : remaining == TimeSpan.Zero ? $"{timerKind} complete" :
            $"{timerKind}: {formatted}{(countdown.Running ? "" : " (paused)")}";
        string heading = hasRun ? timerLabel.Text : "_Timer and focus";
        if (!Equals(timerDetailsExpander.Header, heading)) timerDetailsExpander.Header = heading;
    }

    private void Tick()
    {
        var local = LocalTime.InZone(DateTimeOffset.UtcNow, zone);
        var day = DateOnly.FromDateTime(local.DateTime);
        if (day != today)
        {
            var previous = today;
            today = day;
            if (calendar.SelectedDate is { } selected && DateOnly.FromDateTime(selected) == previous)
            {
                calendar.SelectedDate = day.ToDateTime(TimeOnly.MinValue);
                calendar.DisplayDate = calendar.SelectedDate.Value;
            }
        }
        calendar.IsTodayHighlighted = day == DateOnly.FromDateTime(DateTime.Today);
        clock.Text = $"{local:t}  ·  Today: {day:d}";
        RefreshAgenda();
        // Keep invalid-input feedback visible until the user edits or starts a timer.
        if (timerLabel.Text != "Enter 1 to 1440 minutes.") RefreshTimer();
    }

    internal bool CalendarSettingsCollapsed => !preferences.IsExpanded;

    internal bool SidebarCalendarReady => calendar.IsVisible && calendar.ActualWidth > 0 &&
        CalendarSettingsCollapsed && !timerDetailsExpander.IsExpanded;

    internal bool IsLive => clock.Text.Contains("Today:", StringComparison.Ordinal) &&
        agendaTitle.Text.Contains("-W", StringComparison.Ordinal) && timerLabel.Text == "Timer ready";
}
