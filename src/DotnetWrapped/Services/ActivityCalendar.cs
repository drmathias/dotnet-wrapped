using System.Globalization;

namespace DotnetWrapped.Services;

public sealed record ActivityCalendar(int Year, IReadOnlyList<DayStat> Days);

public sealed record HeatmapCell(DateOnly Date, int Commits, int Week, int DayOfWeek, int Level);

public sealed record HeatmapMonthLabel(int Week, string Label);

public sealed class HeatmapGrid
{
    private readonly HeatmapCell?[,] cells;

    internal HeatmapGrid(
        int year,
        int weekCount,
        HeatmapCell?[,] cells,
        IReadOnlyList<HeatmapCell> allCells,
        IReadOnlyList<HeatmapMonthLabel> months)
    {
        Year = year;
        WeekCount = weekCount;
        this.cells = cells;
        Cells = allCells;
        Months = months;
    }

    public int Year { get; }

    public int WeekCount { get; }

    public IReadOnlyList<HeatmapCell> Cells { get; }

    public IReadOnlyList<HeatmapMonthLabel> Months { get; }

    public HeatmapCell? this[int week, int dayOfWeek] => cells[week, dayOfWeek];
}

public static class HeatmapGridBuilder
{
    public static HeatmapGrid Build(ActivityCalendar calendar)
    {
        var year = calendar.Year;
        var firstDay = new DateOnly(year, 1, 1);
        var daysInYear = DateTime.IsLeapYear(year) ? 366 : 365;
        var startOffset = (int)firstDay.DayOfWeek;
        var weekCount = (startOffset + daysInYear + 6) / 7;

        var commitsByDate = new Dictionary<DateOnly, int>();
        foreach (var day in calendar.Days)
        {
            if (day.Date.Year == year && day.Commits > 0)
            {
                commitsByDate[day.Date] = commitsByDate.GetValueOrDefault(day.Date) + day.Commits;
            }
        }

        var maximum = commitsByDate.Count == 0 ? 0 : commitsByDate.Values.Max();
        var cells = new HeatmapCell?[weekCount, 7];
        var allCells = new List<HeatmapCell>(daysInYear);

        for (var index = 0; index < daysInYear; index++)
        {
            var date = firstDay.AddDays(index);
            var week = (startOffset + index) / 7;
            var dayOfWeek = (int)date.DayOfWeek;
            var commits = commitsByDate.GetValueOrDefault(date);
            var cell = new HeatmapCell(date, commits, week, dayOfWeek, LevelFor(commits, maximum));
            cells[week, dayOfWeek] = cell;
            allCells.Add(cell);
        }

        var months = new List<HeatmapMonthLabel>(12);
        for (var month = 1; month <= 12; month++)
        {
            var firstOfMonth = new DateOnly(year, month, 1);
            var week = (startOffset + firstOfMonth.DayOfYear - 1) / 7;
            months.Add(new HeatmapMonthLabel(week, firstOfMonth.ToString("MMM", CultureInfo.InvariantCulture)));
        }

        return new HeatmapGrid(year, weekCount, cells, allCells, months);
    }

    private static int LevelFor(int commits, int maximum)
    {
        if (commits <= 0 || maximum <= 0)
        {
            return 0;
        }

        if (commits >= maximum)
        {
            return 4;
        }

        var scaled = Math.Log(commits + 1) / Math.Log(maximum + 1);
        return scaled <= 0.25 ? 1 : scaled <= 0.5 ? 2 : scaled <= 0.75 ? 3 : 4;
    }
}
