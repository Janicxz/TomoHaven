using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Calendar = System.Windows.Controls.Calendar;

namespace TomoHaven;

internal enum CompanionEvent { TimerStarted, TimerSoon, TimerFinished, AgendaToday }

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
    private readonly Button calendarCog = new() { Content = "⚙", FontSize = 17, Width = 32, Height = 29, Padding = new Thickness(0),
        ToolTip = "Calendar settings", HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBox timerName = new() { MaxLength = 48, Margin = new Thickness(0, 1, 0, 3) };
    private bool mondayFirst = true;
    private Window? settingsWindow;
    private readonly Calendar calendar = new() { SelectionMode = CalendarSelectionMode.SingleDate };
    private readonly Grid weeks = new() { Margin = new Thickness(0, 32, 6, 0) };
    private readonly TextBox minutes = new() { Text = "5", MinWidth = 45, Margin = new Thickness(3) };
    private readonly Stopwatch elapsed = Stopwatch.StartNew();
    private readonly Countdown countdown = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private IReadOnlyList<AgendaDate> entries;
    private LocalAgendaStore? agendaStore;
    private string? agendaWarning;
    private readonly HashSet<DateOnly> announcedAgendaDays = new();
    private bool timerSoonSent, timerFinishedSent;
    private string? timerPurpose;
    private string? timerInputError;
    internal Action<Window>? StyleSettingsWindow { get; set; }
    internal event Action<CompanionEvent, string>? CompanionMessage;
    private TimeZoneInfo zone = TimeZoneInfo.Local;
    private DateOnly today;
    private bool hasRun;
    private string timerKind = "Countdown";

    internal LocalTimeWidgets(IReadOnlyList<AgendaDate>? agendaEntries = null)
    {
        entries = agendaEntries ?? [];
        clock.TextWrapping = TextWrapping.Wrap;
        clock.VerticalAlignment = VerticalAlignment.Center;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(calendarCog, Dock.Right);
        AutomationProperties.SetName(calendarCog, "Calendar settings");
        calendarCog.Click += (_, _) => OpenSettings();
        header.Children.Add(calendarCog);
        header.Children.Add(clock);
        Children.Add(header);
        calendar.DisplayDateStart = new DateTime(1900, 1, 1);
        calendar.DisplayDateEnd = new DateTime(2099, 12, 31);
        minutes.TextChanged += (_, _) => { timerInputError = null; RefreshTimer(); };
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
        calendar.LayoutUpdated += (_, _) => AlignIsoWeeks();
        Children.Add(agendaTitle);
        Children.Add(agenda);

        var timerActions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        timerActions.Children.Add(new Label { Content = "Countdown _minutes", Target = minutes });
        timerActions.Children.Add(minutes);
        AddButton(timerActions, "_Start countdown", () =>
        {
            if (int.TryParse(minutes.Text, out int value) && value is >= 1 and <= 1440)
                Start(value, "Countdown");
            else { timerInputError = "Enter 1 to 1440 minutes."; RefreshTimer(); }
        });
        AddButton(timerActions, "_Focus 25 min", () => Start(25, "Focus"));
        AddButton(timerActions, "_Pause / resume", () =>
        {
            if (countdown.Running) countdown.Pause(elapsed.Elapsed);
            else countdown.Resume(elapsed.Elapsed);
            RefreshTimer();
        });
        AddButton(timerActions, "_Reset timer", ResetTimer);
        var timerDetails = new StackPanel();
        timerLabel.TextWrapping = TextWrapping.Wrap;
        timerDetails.Children.Add(timerLabel);
        timerDetails.Children.Add(new Label { Content = "Timer _name (optional)", Target = timerName });
        AutomationProperties.SetName(timerName, "Timer name (optional)");
        timerDetails.Children.Add(timerName);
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

    internal void SetAgendaStore(LocalAgendaStore store)
    {
        agendaStore = store;
        try { entries = store.Read(); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        { agendaWarning = "Couldn't read local calendar events. The file was left unchanged."; }
        RefreshAgenda();
    }

    private void OpenSettings()
    {
        if (settingsWindow is not null) { settingsWindow.Activate(); return; }
        var owner = Window.GetWindow(this);
        if (owner is null) return;
        var date = DateOnly.FromDateTime(calendar.SelectedDate ?? today.ToDateTime(TimeOnly.MinValue));
        var panel = new StackPanel { Margin = new Thickness(16) };
        var zonePicker = new ComboBox
        {
            ItemsSource = TimeZoneInfo.GetSystemTimeZones(),
            DisplayMemberPath = nameof(TimeZoneInfo.DisplayName),
            SelectedValuePath = nameof(TimeZoneInfo.Id),
            SelectedValue = zone.Id,
            ToolTip = "Time zone for the clock and calendar"
        };
        AutomationProperties.SetName(zonePicker, "Calendar time zone");
        panel.Children.Add(new Label { Content = "_Time zone", Target = zonePicker });
        panel.Children.Add(zonePicker);
        zonePicker.SelectionChanged += (_, _) =>
        {
            if (zonePicker.SelectedItem is TimeZoneInfo selected) { zone = selected; Tick(); }
        };
        var monday = new CheckBox { Content = "Start weeks on _Monday", IsChecked = mondayFirst, Margin = new Thickness(0, 10, 0, 0) };
        monday.Click += (_, _) => { mondayFirst = monday.IsChecked == true; RefreshWeeks(); };
        panel.Children.Add(monday);

        var notice = new TextBlock { Text = agendaWarning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        if (agendaStore is not null)
        {
            panel.Children.Add(new TextBlock { Text = $"All-day events · {date:D}", TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 0) });
            var list = new ListBox { DisplayMemberPath = nameof(AgendaDate.Title), MinHeight = 32, MaxHeight = 135 };
            AutomationProperties.SetName(list, "All-day events");
            panel.Children.Add(list);
            var title = new TextBox { MaxLength = LocalAgendaStore.MaxTitleLength, IsEnabled = agendaWarning is null };
            panel.Children.Add(new Label { Content = "Event _title", Target = title });
            AutomationProperties.SetName(title, "Event title");
            panel.Children.Add(title);
            var actions = new WrapPanel();
            panel.Children.Add(actions);
            AddButton(actions, "_Add event", () =>
            {
                if (agendaWarning is not null) return;
                if (entries.Count >= LocalAgendaStore.MaxEntries)
                { notice.Text = $"Calendar is full ({LocalAgendaStore.MaxEntries} events). Remove an old event first."; return; }
                var text = title.Text.Trim();
                if (string.IsNullOrEmpty(text) || text.Any(char.IsControl))
                { notice.Text = "Enter a short event title."; return; }
                if (entries.Any(item => item.First == date && item.LastInclusive == date && item.Title == text))
                { notice.Text = "That event already exists on this day."; return; }
                if (SaveAgenda(entries.Append(new AgendaDate(text, date, date)).ToArray(), notice))
                { title.Clear(); RefreshItems(); }
            });
            AddButton(actions, "_Remove selected", () =>
            {
                if (agendaWarning is not null || list.SelectedItem is not AgendaDate selected) return;
                if (SaveAgenda(entries.Where(item => item != selected).ToArray(), notice)) RefreshItems();
            });
            void RefreshItems() => list.ItemsSource = entries.Where(item => item.IsOn(date)).ToArray();
            RefreshItems();
        }
        panel.Children.Add(notice);
        var close = new Button { Content = "_Close", IsCancel = true, Padding = new Thickness(8, 3, 8, 3),
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(close);
        var dialog = new Window
        {
            Owner = owner, Title = "Calendar settings", Width = 410, Height = 450, MinWidth = 250, MinHeight = 200,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        StyleSettingsWindow?.Invoke(dialog);
        settingsWindow = dialog;
        try { dialog.ShowDialog(); }
        finally { settingsWindow = null; }
    }

    private bool SaveAgenda(IReadOnlyList<AgendaDate> next, TextBlock notice)
    {
        try
        {
            agendaStore!.Save(next);
            entries = next;
            notice.Text = "";
            RefreshAgenda();
            AnnounceAgenda(today);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            notice.Text = "Couldn't save the calendar events. The current events were kept.";
            return false;
        }
    }

    private void AlignIsoWeeks()
    {
        if (weeks.Visibility != Visibility.Visible || weeks.Children.Count == 0 ||
            calendar.Template?.FindName("PART_CalendarItem", calendar) is not CalendarItem item ||
            item.Template?.FindName("PART_MonthView", item) is not Grid view || view.RowDefinitions.Count != 7)
            return;
        double height = view.RowDefinitions[1].ActualHeight;
        if (height <= 0) return;
        double top = Math.Max(0, view.TranslatePoint(new Point(0, view.RowDefinitions[0].ActualHeight), calendar).Y);
        if (Math.Abs(weeks.Margin.Top - top) > .25) weeks.Margin = new Thickness(0, top, 6, 0);
        foreach (TextBlock week in weeks.Children)
            if (Math.Abs(week.Height - height) > .25) week.Height = height;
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
        var firstDay = mondayFirst ? DayOfWeek.Monday : CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        calendar.FirstDayOfWeek = firstDay;
        weeks.Children.Clear();
        weeks.RowDefinitions.Clear();
        weeks.Visibility = calendar.DisplayMode == CalendarMode.Month ? Visibility.Visible : Visibility.Collapsed;
        if (weeks.Visibility != Visibility.Visible) return;
        DateOnly start = LocalTime.MonthStart(DateOnly.FromDateTime(calendar.DisplayDate), firstDay);
        for (int row = 0; row < 6; row++)
        {
            var day = start.AddDays(row * 7);
            // Give each display row the ISO week containing its Thursday even when Sunday is first.
            var thursday = day.AddDays((7 + (int)DayOfWeek.Thursday - (int)day.DayOfWeek) % 7);
            weeks.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            string iso = LocalTime.IsoWeek(thursday);
            var text = new TextBlock { Text = iso[5..], Height = 19, FontSize = 10, TextAlignment = TextAlignment.Center, ToolTip = iso };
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
        timerPurpose = new string(timerName.Text.Where(c => !char.IsControl(c)).Take(48).ToArray()).Trim();
        if (timerPurpose.Length == 0) timerPurpose = null;
        hasRun = true;
        timerSoonSent = timerFinishedSent = false;
        timerInputError = null;
        countdown.Start(TimeSpan.FromMinutes(value), elapsed.Elapsed);
        CompanionMessage?.Invoke(CompanionEvent.TimerStarted, $"{TimerDisplayName} started.");
        RefreshTimer();
    }

    private string TimerDisplayName => timerPurpose ?? timerKind;

    private void ResetTimer()
    {
        countdown.Reset();
        hasRun = false;
        timerInputError = null;
        RefreshTimer();
    }

    private void RefreshTimer() => RefreshTimer(elapsed.Elapsed);
    private void RefreshTimer(TimeSpan now)
    {
        var remaining = countdown.Remaining(now);
        if (remaining == TimeSpan.Zero && countdown.Running) countdown.Pause(now);
        if (hasRun && remaining == TimeSpan.Zero && !timerFinishedSent)
        {
            timerFinishedSent = true;
            CompanionMessage?.Invoke(CompanionEvent.TimerFinished, $"{TimerDisplayName} is done.");
        }
        else if (hasRun && countdown.Running && remaining > TimeSpan.Zero &&
                 remaining <= TimeSpan.FromSeconds(10) && !timerSoonSent)
        {
            timerSoonSent = true;
            CompanionMessage?.Invoke(CompanionEvent.TimerSoon, $"{TimerDisplayName}: almost done.");
        }
        var rounded = TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
        var formatted = $"{(int)rounded.TotalHours:00}:{rounded.Minutes:00}:{rounded.Seconds:00}";
        var state = !hasRun ? "Timer ready" : remaining == TimeSpan.Zero ? $"{TimerDisplayName} complete" :
            $"{TimerDisplayName}: {formatted}{(countdown.Running ? "" : " (paused)")}";
        timerLabel.Text = timerInputError ?? state;
        if (hasRun)
        {
            if (timerDetailsExpander.Header is TextBlock heading)
                heading.Text = state;
            else timerDetailsExpander.Header = new TextBlock { Text = state, TextWrapping = TextWrapping.Wrap };
        }
        else if (timerDetailsExpander.Header is not string)
            timerDetailsExpander.Header = "_Timer and focus";
    }

    private void AnnounceAgenda(DateOnly day)
    {
        if (CompanionMessage is not { } notify || announcedAgendaDays.Contains(day)) return;
        int count = entries.Count(entry => entry.IsOn(day));
        if (count == 0) return;
        // Bound memory when the selected time zone or system clock changes repeatedly.
        if (announcedAgendaDays.Count >= 16) announcedAgendaDays.Remove(announcedAgendaDays.Min());
        announcedAgendaDays.Add(day);
        notify(CompanionEvent.AgendaToday, count == 1 ? "You have one calendar event today." :
            $"You have {count} calendar events today.");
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
        AnnounceAgenda(day);
        RefreshTimer();
    }

    internal static void TestNamedTimerAndAgenda()
    {
        var day = DateOnly.FromDateTime(DateTime.Today);
        var widgets = new LocalTimeWidgets([new("Private fixture title", day, day)]);
        var events = new List<(CompanionEvent, string)>();
        widgets.CompanionMessage += (kind, message) => events.Add((kind, message));
        widgets.AnnounceAgenda(day);
        widgets.AnnounceAgenda(day);
        widgets.AnnounceAgenda(day.AddDays(1));
        Expect(events.Count == 1 && events[0] == (CompanionEvent.AgendaToday, "You have one calendar event today."),
            "Calendar notices deduplicate and don't include private titles.");
        widgets.timerName.Text = "Tea_break";
        widgets.Start(1, "Countdown");
        var now = widgets.elapsed.Elapsed;
        widgets.countdown.Pause(now + TimeSpan.FromSeconds(15));
        widgets.RefreshTimer(now + TimeSpan.FromSeconds(50));
        Expect(widgets.timerLabel.Text.StartsWith("Tea_break:", StringComparison.Ordinal) &&
            widgets.timerLabel.Text.EndsWith("(paused)", StringComparison.Ordinal), "Paused timers keep their assigned names.");
        widgets.countdown.Resume(now + TimeSpan.FromSeconds(50));
        widgets.RefreshTimer(now + TimeSpan.FromSeconds(86));
        widgets.RefreshTimer(now + TimeSpan.FromSeconds(88));
        widgets.RefreshTimer(now + TimeSpan.FromSeconds(96));
        widgets.RefreshTimer(now + TimeSpan.FromSeconds(98));
        Expect(widgets.timerLabel.Text == "Tea_break complete" &&
            events.Select(e => e.Item1).SequenceEqual([CompanionEvent.AgendaToday, CompanionEvent.TimerStarted,
                CompanionEvent.TimerSoon, CompanionEvent.TimerFinished]) &&
            events.Skip(1).All(e => e.Item2.Contains("Tea_break", StringComparison.Ordinal)),
            "Named timers notify at start, near completion, and completion only once.");
        widgets.ResetTimer();
        Expect(widgets.timerLabel.Text == "Timer ready", "Reset clears the active timer.");

        static void Expect(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    internal void DriveNamedTimerForSmoke(Action<string> verify)
    {
        timerName.Text = "Tea break";
        Start(1, "Countdown");
        try
        {
            var now = elapsed.Elapsed;
            RefreshTimer(now + TimeSpan.FromSeconds(52));
            verify("Tea break: almost done.");
            RefreshTimer(now + TimeSpan.FromSeconds(61));
            verify("Tea break is done.");
        }
        finally { ResetTimer(); timerName.Clear(); }
    }

    internal bool CalendarUsesSurface(Color expected)
    {
        calendar.ApplyTemplate();
        if (calendar.Template.FindName("PART_CalendarItem", calendar) is not CalendarItem item) return false;
        item.ApplyTemplate();
        return item.Template.FindName("PART_Root", item) is Border { Background: SolidColorBrush brush } && brush.Color == expected &&
            item.Template.FindName("PART_MonthView", item) is Grid month &&
            month.Children.OfType<CalendarDayButton>().Any(button => button.IsSelected &&
                button.Foreground is SolidColorBrush && button.Template is not null);
    }

    internal bool CalendarSettingsCollapsed => settingsWindow is null;

    internal bool SidebarCalendarReady => calendar.IsVisible && calendar.ActualWidth > 0 &&
        calendarCog.IsVisible && CalendarSettingsCollapsed && !timerDetailsExpander.IsExpanded;

    internal bool IsLive => clock.Text.Contains("Today:", StringComparison.Ordinal) &&
        agendaTitle.Text.Contains("-W", StringComparison.Ordinal) && timerLabel.Text == "Timer ready";
}
