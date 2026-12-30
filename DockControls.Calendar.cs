using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Atelier;

sealed partial class DockControls
{
    static readonly CultureInfo CalendarCulture = CultureInfo.GetCultureInfo("fr-FR");
    DateTime viewedMonth = MonthStart(DateTime.Today);
    DateTime calendarToday;
    TextBlock? calendarTitle;
    UniformGrid? calendarDays;

    partial void BuildCalendar() => DisplayCalendar();

    internal void DisplayCalendar()
    {
        content.Children.Clear();
        var clock = style.Text("", 40, true);
        var date = style.Text("", 13);
        date.Margin = new Thickness(0, 0, 0, 15);
        content.Children.Add(clock);
        content.Children.Add(date);

        var navigation = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var next = DateButton("\uE76C", "Mois suivant", () => ChangeMonth(1));
        DockPanel.SetDock(next, System.Windows.Controls.Dock.Right);
        navigation.Children.Add(next);
        var previous = DateButton("\uE76B", "Mois précédent", () => ChangeMonth(-1));
        previous.Margin = new Thickness(0, 0, 5, 0);
        DockPanel.SetDock(previous, System.Windows.Controls.Dock.Right);
        navigation.Children.Add(previous);
        calendarTitle = style.Text("", 19, true);
        calendarTitle.VerticalAlignment = VerticalAlignment.Center;
        navigation.Children.Add(calendarTitle);
        content.Children.Add(navigation);

        var names = new UniformGrid { Columns = 7, Rows = 1, Margin = new Thickness(0, 2, 0, 3) };
        foreach (var name in new[] { "Lun", "Mar", "Mer", "Jeu", "Ven", "Sam", "Dim" })
        {
            var label = style.Text(name, 11);
            label.TextAlignment = TextAlignment.Center;
            names.Children.Add(label);
        }
        content.Children.Add(names);
        calendarDays = new UniformGrid { Columns = 7, Rows = 6 };
        content.Children.Add(calendarDays);
        var today = style.Button("Aujourd’hui", () =>
        {
            viewedMonth = MonthStart(DateTime.Today);
            PopulateCalendar();
        }, true);
        today.Margin = new Thickness(0, 9, 0, 0);
        today.HorizontalAlignment = HorizontalAlignment.Right;
        content.Children.Add(today);

        void Tick()
        {
            var now = DateTime.Now;
            clock.Text = now.ToString("HH:mm", CalendarCulture);
            date.Text = CalendarCulture.TextInfo.ToTitleCase(now.ToString("dddd d MMMM yyyy", CalendarCulture));
            if (calendarToday != now.Date)
            {
                calendarToday = now.Date;
                PopulateCalendar();
            }
        }
        Tick();
        var timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Tick();
        if (IsLoaded) timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    Button DateButton(string glyph, string name, Action action)
    {
        var button = style.Button("", action);
        button.Content = MainWindow.Glyph(glyph, 13, style.Palette.Ink);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.Width = 36;
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        return button;
    }

    void ChangeMonth(int delta)
    {
        if ((viewedMonth.Year == 1 && viewedMonth.Month == 1 && delta < 0) ||
            (viewedMonth.Year == 9999 && viewedMonth.Month == 12 && delta > 0)) return;
        viewedMonth = viewedMonth.AddMonths(delta);
        PopulateCalendar();
    }

    void PopulateCalendar()
    {
        if (calendarTitle is null || calendarDays is null) return;
        string month = viewedMonth.ToString("MMMM yyyy", CalendarCulture);
        calendarTitle.Text = char.ToUpper(month[0], CalendarCulture) + month[1..];
        calendarDays.Children.Clear();
        foreach (var date in CalendarDates(viewedMonth))
        {
            bool current = date?.Month == viewedMonth.Month;
            bool today = date == calendarToday;
            var line = style.Text(date?.Day.ToString(CalendarCulture) ?? "", 12, current);
            line.HorizontalAlignment = HorizontalAlignment.Center;
            line.VerticalAlignment = VerticalAlignment.Center;
            if (!current) line.Opacity = .54;
            var chip = new Border
            {
                Child = line, Height = 28, CornerRadius = new CornerRadius(8), Margin = new Thickness(2),
                Background = today ? style.Palette.Card : Brushes.Transparent,
                BorderThickness = new Thickness(today ? 1 : 0), BorderBrush = style.Palette.Edge
            };
            if (date is { } day)
                System.Windows.Automation.AutomationProperties.SetName(chip, day.ToString("D", CalendarCulture));
            calendarDays.Children.Add(chip);
        }
    }

    internal static DateTime?[] CalendarDates(DateTime month)
    {
        var first = MonthStart(month);
        int offset = ((int)first.DayOfWeek + 6) % 7;
        return Enumerable.Range(0, 42).Select(index =>
        {
            long ticks = first.Ticks + (index - offset) * TimeSpan.TicksPerDay;
            return ticks < 0 || ticks > DateTime.MaxValue.Ticks ? (DateTime?)null : new DateTime(ticks);
        }).ToArray();
    }

    static DateTime MonthStart(DateTime date) => new(date.Year, date.Month, 1);
}
