namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// The field-by-field search must find exactly what the previous search (one second, or one minute
/// when <see cref="Schedule.Second"/> is set, at a time) found — DST handling included. The old
/// search is kept here verbatim as the oracle.
/// </summary>
public class ScheduleSearchOracleTests
{
    private static readonly string[] ZoneIds =
        ["Europe/Warsaw", "America/New_York", "Australia/Lord_Howe", "UTC", "Asia/Kathmandu"];

    private static readonly Schedule[] Schedules =
    [
        Schedule.EveryMinute(),
        Schedule.EveryHour(),
        Schedule.EveryHour(atMinute: 30),
        Schedule.EveryDay(2, 30),
        Schedule.EveryDay(9),
        Schedule.EveryDay(23, 59),
        Schedule.EveryWeek(DayOfWeek.Sunday, 2, 15),
        Schedule.EveryWeek(DayOfWeek.Friday, 17),
        Schedule.EveryMonth(1, 3),
        Schedule.EveryMonth(31, 12),
        Schedule.EveryMonth(-1, 2, 30),
        Schedule.EveryYear(2, 29, 6),
        Schedule.EveryYear(10, 26, 2, 30),
        Schedule.EveryYear(3, 29, 2, 30),
        new() { Minute = 10, Second = 5 },
        new() { Hour = 2, Second = 30 },
        new() { DayOfMonth = 13, DayOfWeek = DayOfWeek.Friday, Hour = 0, Minute = 0, Second = 0 },
        new() { Month = 4, DayOfWeek = DayOfWeek.Monday, Hour = 8, Minute = 0, Second = 0 },
        new() { Hour = 2 },                         // every second of hour 2, no Second field
        new() { Minute = 0 },                       // every second of minute 0 of every hour
        new() { DayOfMonth = 30, Month = 2, Second = 0 }, // never matches
    ];

    // Around the 2026 and 2027 changes of the zones above, plus ordinary moments.
    private static readonly DateTimeOffset[] Afters =
    [
        new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero),
        new(2026, 3, 8, 6, 59, 59, TimeSpan.Zero),    // New York spring forward
        new(2026, 3, 29, 0, 30, 0, TimeSpan.Zero),    // Warsaw spring forward
        new(2026, 4, 4, 14, 45, 0, TimeSpan.Zero),    // Lord Howe fall back
        new(2026, 10, 3, 15, 10, 0, TimeSpan.Zero),   // Lord Howe spring forward
        new(2026, 10, 25, 0, 40, 30, TimeSpan.Zero),  // Warsaw fall back, first pass
        new(2026, 10, 25, 1, 15, 0, TimeSpan.Zero),   // Warsaw fall back, second pass
        new(2026, 11, 1, 5, 30, 0, TimeSpan.Zero),    // New York fall back
        new(2026, 12, 31, 23, 59, 59, TimeSpan.Zero),
        new(2027, 2, 28, 22, 0, 0, TimeSpan.Zero),
    ];

    public static IEnumerable<object[]> Cases()
    {
        for (var s = 0; s < Schedules.Length; s++)
            foreach (var zone in ZoneIds)
                yield return [s, zone];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Finds_what_the_old_search_found(int scheduleIndex, string zoneId)
    {
        var schedule = Schedules[scheduleIndex];
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);

        // The old search steps a minute at a time, so a rule that fires months apart costs it ~40k
        // steps per day searched: keep the oracle runs for those few.
        var sparse = schedule.Month.HasValue || schedule is { DayOfMonth: not null, DayOfWeek: not null };
        var afters = sparse ? Afters[..2] : Afters;
        var walks = sparse ? 1 : 4;

        foreach (var after in afters)
        {
            var expected = OldSearch.Next(schedule, after, zone);
            var actual = schedule.GetNextOccurrence(after, zone);

            Assert.True(expected == actual && expected?.Offset == actual?.Offset,
                $"{zoneId}, after {after:O}: old {expected:O}, new {actual:O}");

            // Walk a few occurrences on, so the repeated-hour and gap paths are crossed too.
            var from = actual;
            for (var i = 0; i < walks && from is { } previous; i++)
            {
                var oldNext = OldSearch.Next(schedule, previous, zone);
                var newNext = schedule.GetNextOccurrence(previous, zone);
                Assert.True(oldNext == newNext && oldNext?.Offset == newNext?.Offset,
                    $"{zoneId}, after {previous:O}: old {oldNext:O}, new {newNext:O}");
                from = newNext;
            }
        }
    }

    /// <summary>Schedule's calendar search as of 10.0.0-preview.30, unchanged.</summary>
    private static class OldSearch
    {
        public static DateTimeOffset? Next(Schedule s, DateTimeOffset after, TimeZoneInfo timeZone)
        {
            var localAfter = TimeZoneInfo.ConvertTime(after, timeZone);
            var wallAfter = localAfter.DateTime;

            var candidate = new DateTime(
                wallAfter.Year, wallAfter.Month, wallAfter.Day,
                wallAfter.Hour, wallAfter.Minute, wallAfter.Second).AddSeconds(1);

            var maxDate = wallAfter.AddYears(4);

            DateTimeOffset? next = null;
            while (candidate < maxDate)
            {
                if (Matches(s, candidate) && Resolve(candidate, after, timeZone, !s.Hour.HasValue) is { } occurrence)
                {
                    next = occurrence;
                    break;
                }

                candidate = Advance(s, candidate);
            }

            if (FirstMatchInRepeatedHour(s, localAfter, after, timeZone) is { } repeated
                && (next is null || repeated < next))
            {
                next = repeated;
            }

            return next;
        }

        private static DateTimeOffset? Resolve(DateTime wall, DateTimeOffset after, TimeZoneInfo timeZone, bool bothPasses)
        {
            if (timeZone.IsInvalidTime(wall))
            {
                var probe = wall;
                do
                {
                    probe = probe.AddMinutes(-15);
                }
                while (timeZone.IsInvalidTime(probe));

                var shifted = TimeZoneInfo.ConvertTime(new DateTimeOffset(wall, timeZone.GetUtcOffset(probe)), timeZone);
                return shifted > after ? shifted : null;
            }

            if (timeZone.IsAmbiguousTime(wall))
            {
                var offsets = timeZone.GetAmbiguousTimeOffsets(wall);
                if (!bothPasses)
                {
                    var first = new DateTimeOffset(wall, offsets.Max());
                    return first > after ? first : null;
                }

                DateTimeOffset? earliest = null;
                foreach (var offset in offsets)
                {
                    var instant = new DateTimeOffset(wall, offset);
                    if (instant > after && (earliest is null || instant < earliest))
                        earliest = instant;
                }

                return earliest;
            }

            var occurrence = new DateTimeOffset(wall, timeZone.GetUtcOffset(wall));
            return occurrence > after ? occurrence : null;
        }

        private static DateTimeOffset? FirstMatchInRepeatedHour(Schedule s, DateTimeOffset localAfter, DateTimeOffset after, TimeZoneInfo timeZone)
        {
            if (s.Hour.HasValue || !timeZone.IsAmbiguousTime(localAfter))
                return null;

            var offsets = timeZone.GetAmbiguousTimeOffsets(localAfter);
            var firstPass = offsets.Max();
            var secondPass = offsets.Min();
            if (localAfter.Offset != firstPass)
                return null;

            var wallAfter = localAfter.DateTime;
            var candidate = new DateTime(
                wallAfter.Year, wallAfter.Month, wallAfter.Day,
                wallAfter.Hour, wallAfter.Minute, wallAfter.Second).Add(secondPass - firstPass).AddSeconds(1);

            while (candidate <= wallAfter)
            {
                if (Matches(s, candidate) && timeZone.IsAmbiguousTime(candidate))
                {
                    var instant = new DateTimeOffset(candidate, secondPass);
                    if (instant > after)
                        return instant;
                }

                candidate = Advance(s, candidate);
            }

            return null;
        }

        private static bool Matches(Schedule s, DateTime dt)
        {
            if (s.Month.HasValue && dt.Month != s.Month.Value)
                return false;

            if (s.DayOfMonth.HasValue)
            {
                var targetDay = s.DayOfMonth.Value;
                if (targetDay == -1)
                {
                    if (dt.Day != DateTime.DaysInMonth(dt.Year, dt.Month))
                        return false;
                }
                else if (dt.Day != targetDay)
                {
                    return false;
                }
            }

            if (s.DayOfWeek.HasValue && dt.DayOfWeek != s.DayOfWeek.Value)
                return false;
            if (s.Hour.HasValue && dt.Hour != s.Hour.Value)
                return false;
            if (s.Minute.HasValue && dt.Minute != s.Minute.Value)
                return false;
            if (s.Second.HasValue && dt.Second != s.Second.Value)
                return false;

            return true;
        }

        private static DateTime Advance(Schedule s, DateTime dt)
        {
            if (s.Second.HasValue && dt.Second != s.Second.Value)
            {
                var targetSecond = s.Second.Value;
                return dt.Second < targetSecond
                    ? new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, targetSecond)
                    : new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, 0).AddMinutes(1).AddSeconds(targetSecond);
            }

            return dt.AddSeconds(1);
        }
    }
}
