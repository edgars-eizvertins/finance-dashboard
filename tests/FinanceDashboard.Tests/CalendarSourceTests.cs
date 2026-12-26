using FinanceDashboard.Sources;

namespace FinanceDashboard.Tests;

public class CalendarSourceTests
{
    private static IEnumerable<string> Dates(IEnumerable<CalendarEvent> events, int year) =>
        events.Where(e => e.Date.Year == year).Select(e => e.Date.ToString("yyyy-MM-dd"));

    [Fact]
    public void Ecb_decisions_are_the_days_with_a_press_conference()
    {
        var events = EcbCalendarSource.Parse(Sample.Read("ecb-calendar.html"), Sample.SavedOn);

        // The October 2027 meeting in Sofia has no "(Day 2)" label on the page.
        Assert.Equal(
            ["2027-02-04", "2027-03-18", "2027-04-29", "2027-06-10", "2027-07-22", "2027-09-09", "2027-10-28", "2027-12-16"],
            Dates(events, 2027));

        // The first day of the October 2028 meeting has no "(Day 1)" label.
        Assert.Contains("2028-10-12", Dates(events, 2028));
        Assert.DoesNotContain("2028-10-11", Dates(events, 2028));
    }

    [Fact]
    public void Fed_decisions_are_the_last_days_and_leave_out_the_strategy_meeting()
    {
        var events = FedCalendarSource.Parse(Sample.Read("fed-calendar.html"), Sample.SavedOn);

        // 26-27 October 2027 is a strategy meeting without a rate decision.
        Assert.Equal(
            ["2027-01-27", "2027-03-17", "2027-04-28", "2027-06-09", "2027-07-28", "2027-09-15", "2027-11-17"],
            Dates(events, 2027));
        Assert.Equal(7, events.Count);
    }

    [Fact]
    public void Fed_meeting_over_a_month_end_is_decided_in_the_second_month()
    {
        var events = FedCalendarSource.Parse(Sample.Read("fed-calendar.html"), new DateOnly(2024, 1, 1));

        Assert.Contains("2024-05-01", Dates(events, 2024)); // "Apr/May", "30-1"
        Assert.DoesNotContain("2025-08-22", Dates(events, 2025)); // "22 (notation vote)"
        Assert.Equal(8, Dates(events, 2025).Count());
    }

    [Fact]
    public void Fed_date_in_an_unknown_form_is_an_error_instead_of_a_missing_meeting()
    {
        const string html = """
            2027 FOMC Meetings <div class="fomc-meeting__month"><strong>March</strong></div><div class="fomc-meeting__date">to be decided</div>
            """;

        Assert.Throws<FormatException>(() => FedCalendarSource.Parse(html, Sample.SavedOn));
    }

    [Fact]
    public void Eurostat_calendar_gives_the_two_inflation_releases_of_each_month()
    {
        var events = EurostatCalendarSource.Parse(Sample.Read("eurostat-calendar.json"), new DateOnly(2027, 1, 7));

        Assert.Equal(new CalendarEvent(new DateOnly(2027, 1, 19), "Euro area inflation, final (December 2026)"), events[0]);
        Assert.Equal(new CalendarEvent(new DateOnly(2027, 2, 2), "Euro area inflation, first estimate (January 2027)"), events[1]);
        Assert.Equal(6, events.Count);
    }

    [Fact]
    public void Page_without_coming_dates_is_an_error()
    {
        Assert.Throws<FormatException>(() => EcbCalendarSource.Parse("<html></html>", Sample.SavedOn));
        Assert.Throws<FormatException>(() => FedCalendarSource.Parse("<html></html>", Sample.SavedOn));
        Assert.Throws<FormatException>(() => EurostatCalendarSource.Parse("[]", Sample.SavedOn));
    }
}
