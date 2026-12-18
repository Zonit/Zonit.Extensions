using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Zonit.Extensions.Converters;

namespace Zonit.Extensions.Tests.ValueObjects;

public class ScheduleTests
{
    // Europe/Warsaw: CET (+01:00) / CEST (+02:00).
    // 2026-03-29 02:00 -> 03:00 (spring forward), 2026-10-25 03:00 -> 02:00 (fall back).
    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    private static readonly TimeSpan Cet = TimeSpan.FromHours(1);
    private static readonly TimeSpan Cest = TimeSpan.FromHours(2);

    private static DateTimeOffset At(int month, int day, int hour, int minute, TimeSpan offset, int second = 0)
        => new(2026, month, day, hour, minute, second, offset);

    // ===== GetNextOccurrence across DST =====

    [Fact]
    public void Daily_rule_keeps_wall_clock_time_across_spring_forward()
    {
        var daily = Schedule.EveryDay(9);

        Assert.Equal(At(3, 29, 9, 0, Cest), daily.GetNextOccurrence(At(3, 28, 10, 0, Cet), Warsaw));
    }

    [Fact]
    public void Daily_rule_keeps_wall_clock_time_across_fall_back()
    {
        var daily = Schedule.EveryDay(9);

        Assert.Equal(At(10, 25, 9, 0, Cet), daily.GetNextOccurrence(At(10, 24, 10, 0, Cest), Warsaw));
    }

    [Fact]
    public void Chained_occurrences_stay_at_the_same_local_hour_for_a_week_across_the_change()
    {
        var daily = Schedule.EveryDay(9, 30);
        var after = At(3, 26, 12, 0, Cet);

        for (var i = 0; i < 7; i++)
        {
            var next = daily.GetNextOccurrence(after, Warsaw)!.Value;
            var local = TimeZoneInfo.ConvertTime(next, Warsaw);

            Assert.Equal(9, local.Hour);
            Assert.Equal(30, local.Minute);
            Assert.Equal(Warsaw.GetUtcOffset(next), next.Offset);
            after = next;
        }
    }

    [Fact]
    public void Time_inside_the_spring_forward_gap_fires_one_gap_later_that_day()
    {
        var daily = Schedule.EveryDay(2, 30);

        var first = daily.GetNextOccurrence(At(3, 29, 0, 0, Cet), Warsaw);
        Assert.Equal(At(3, 29, 3, 30, Cest), first);

        Assert.Equal(At(3, 30, 2, 30, Cest), daily.GetNextOccurrence(first!.Value, Warsaw));
    }

    [Fact]
    public void Repeated_time_fires_once_for_a_daily_rule()
    {
        var daily = Schedule.EveryDay(2, 30);

        var first = daily.GetNextOccurrence(At(10, 25, 0, 0, Cest), Warsaw);
        Assert.Equal(At(10, 25, 2, 30, Cest), first);

        Assert.Equal(At(10, 26, 2, 30, Cet), daily.GetNextOccurrence(first!.Value, Warsaw));

        // Asked from inside the second pass (02:15 +01:00, after the first 02:30 ran): not again today.
        Assert.Equal(At(10, 26, 2, 30, Cet), daily.GetNextOccurrence(At(10, 25, 2, 15, Cet), Warsaw));
    }

    [Fact]
    public void Every_minute_rule_keeps_firing_through_the_repeated_hour()
    {
        var everyMinute = Schedule.EveryMinute();

        Assert.Equal(At(10, 25, 2, 41, Cest), everyMinute.GetNextOccurrence(At(10, 25, 2, 40, Cest, 30), Warsaw));
        Assert.Equal(At(10, 25, 2, 0, Cet), everyMinute.GetNextOccurrence(At(10, 25, 2, 59, Cest), Warsaw));
        Assert.Equal(At(10, 25, 2, 1, Cet), everyMinute.GetNextOccurrence(At(10, 25, 2, 0, Cet), Warsaw));
        Assert.Equal(At(10, 25, 3, 0, Cet), everyMinute.GetNextOccurrence(At(10, 25, 2, 59, Cet), Warsaw));
    }

    [Fact]
    public void Hourly_rule_in_the_first_pass_finds_the_repeat_behind_it()
    {
        var hourlyAt10 = Schedule.EveryHour(atMinute: 10);

        // 02:40 (+02:00) is 00:40Z; 02:10 (+01:00) is 01:10Z — the next :10 in real time.
        Assert.Equal(At(10, 25, 2, 10, Cet), hourlyAt10.GetNextOccurrence(At(10, 25, 2, 40, Cest), Warsaw));
    }

    [Fact]
    public void Utc_and_fixed_zones_are_unchanged()
    {
        Assert.Equal(
            new DateTimeOffset(2026, 3, 29, 9, 0, 0, TimeSpan.Zero),
            Schedule.EveryDay(9).GetNextOccurrence(new DateTimeOffset(2026, 3, 28, 10, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc));
    }

    // ===== TypeConverter =====

    public static TheoryData<Schedule> Schedules => new()
    {
        Schedule.EveryDay(9, 30),
        Schedule.EveryWeek(DayOfWeek.Monday, 8),
        Schedule.EveryMonth(15, 6, 45),
        Schedule.EveryMonth(-1, 23, 59),
        Schedule.EveryYear(12, 24, 18),
        Schedule.EveryMinute(),
        new Schedule { Hour = 3 },
        new Schedule { Second = 5, DayOfWeek = DayOfWeek.Sunday },
        Schedule.EveryMinutes(5),
        Schedule.Every(TimeSpan.FromMilliseconds(1500)),
        Schedule.Now(),
        Schedule.EveryDay(7).WithMaxExecutions(3),
        new Schedule { IsNow = true, Hour = 6, Minute = 0, Second = 0 },
        Schedule.Empty,
    };

    [Theory]
    [MemberData(nameof(Schedules))]
    public void TypeConverter_string_round_trips(Schedule schedule)
    {
        var converter = TypeDescriptor.GetConverter(typeof(Schedule));

        var text = converter.ConvertToInvariantString(schedule);

        Assert.Equal(schedule, converter.ConvertFromInvariantString(text!));
    }

    [Fact]
    public void TypeConverter_writes_cron_when_cron_can_express_it()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Schedule));

        Assert.Equal("0 30 9 * * *", converter.ConvertToInvariantString(Schedule.EveryDay(9, 30)));
        Assert.Equal("0 0 8 * * 1", converter.ConvertToInvariantString(Schedule.EveryWeek(DayOfWeek.Monday, 8)));
        Assert.Equal("", converter.ConvertToInvariantString(Schedule.Empty));

        // Not expressible as cron: the base64 storage form, the same text JSON writes.
        var interval = Schedule.EveryMinutes(5);
        Assert.Equal(
            JsonSerializer.Serialize(interval).Trim('"'),
            converter.ConvertToInvariantString(interval));
    }

    [Fact]
    public void TypeConverter_reads_cron_base64_and_blank()
    {
        var converter = TypeDescriptor.GetConverter(typeof(Schedule));

        Assert.Equal(Schedule.EveryDay(9, 30), converter.ConvertFromInvariantString("30 9 * * *"));
        Assert.Equal(Schedule.EveryDay(9, 30), converter.ConvertFromInvariantString("0 30 9 * * *"));
        Assert.Equal(Schedule.Empty, converter.ConvertFromInvariantString("  "));

        var max = Schedule.EveryDay(7).WithMaxExecutions(3);
        Assert.Equal(max, converter.ConvertFromInvariantString(Convert.ToBase64String(max.ToBytes())));
    }

    [Theory]
    [InlineData("Hour=9, Minute=30, Second=0")]
    [InlineData("*/5 * * * *")]
    [InlineData("AQBe0LIA")]
    [InlineData("not a schedule")]
    public void TypeConverter_rejects_other_text_with_FormatException(string text)
    {
        var converter = TypeDescriptor.GetConverter(typeof(Schedule));

        Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString(text));
    }

    [Fact]
    public void ToString_is_still_the_readable_form()
        => Assert.Equal("Hour=9, Minute=30, Second=0", Schedule.EveryDay(9, 30).ToString());

    // ===== JSON =====

    [Fact]
    public void Json_reads_a_digits_only_cron_string_that_is_also_valid_base64()
    {
        // "10 10 10 1 1" minus spaces is "10101011": valid base64 of 6 bytes, which used to read as Empty.
        var schedule = JsonSerializer.Deserialize<Schedule>("\"10 10 10 1 1\"");

        Assert.Equal(new Schedule { Second = 0, Minute = 10, Hour = 10, DayOfMonth = 10, Month = 1, DayOfWeek = DayOfWeek.Monday }, schedule);
    }

    [Theory]
    [MemberData(nameof(Schedules))]
    public void Json_round_trips(Schedule schedule)
        => Assert.Equal(schedule, JsonSerializer.Deserialize<Schedule>(JsonSerializer.Serialize(schedule)));

    [Theory]
    [InlineData("""{"dayOfWeek":9}""")]
    [InlineData("""{"dayOfWeek":-1}""")]
    [InlineData("""{"hour":30}""")]
    [InlineData("""{"interval":"00:00:00"}""")]
    [InlineData("""{"interval":"not a time"}""")]
    public void Json_object_with_an_out_of_range_field_throws_JsonException(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Schedule>(json));

    [Fact]
    public void Day_of_week_outside_0_to_6_is_rejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Schedule { DayOfWeek = (DayOfWeek)9 });

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void A_non_positive_interval_is_rejected(int seconds)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Schedule { Interval = TimeSpan.FromSeconds(seconds) });
}
