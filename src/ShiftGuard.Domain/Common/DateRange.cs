namespace ShiftGuard.Domain.Common;

/// <summary>An inclusive range of calendar dates.</summary>
public readonly record struct DateRange
{
    public DateRange(DateOnly start, DateOnly end)
    {
        if (end < start)
        {
            throw new DomainException(
                "date_range.invalid",
                $"End date {DisplayFormat.IsoDate(end)} is before start date {DisplayFormat.IsoDate(start)}.");
        }

        Start = start;
        End = end;
    }

    public DateOnly Start { get; }

    public DateOnly End { get; }

    public int DayCount => End.DayNumber - Start.DayNumber + 1;

    public static DateRange SingleDay(DateOnly date) => new(date, date);

    public static DateRange Around(DateOnly date, int daysBefore, int daysAfter)
        => new(date.AddDays(-daysBefore), date.AddDays(daysAfter));

    public bool Contains(DateOnly date) => date >= Start && date <= End;

    public DateRange Union(DateRange other)
        => new(Start < other.Start ? Start : other.Start, End > other.End ? End : other.End);

    public override string ToString() => $"{DisplayFormat.IsoDate(Start)}..{DisplayFormat.IsoDate(End)}";
}
