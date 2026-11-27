using ShiftGuard.Domain.Common;

namespace ShiftGuard.Domain.Settings;

/// <summary>
/// The limits the rules check against. Stored in the database (one row for now; add a site key
/// when multiple sites arrive) rather than hard-coded.
/// </summary>
public sealed class RosterSettings
{
    public const int SingletonId = 1;

    // Upper bounds keep the data the rules must load bounded (see each rule's RequiredWindow).
    public const decimal MaxRestHoursLimit = 72m;
    public const int MaxConsecutiveDaysLimit = 31;

    // For EF Core.
    private RosterSettings()
    {
    }

    public int Id { get; private set; }

    public decimal MaxHoursPerDay { get; private set; }

    public decimal MaxHoursPerWeek { get; private set; }

    public decimal MinRestHoursBetweenShifts { get; private set; }

    public int MaxConsecutiveWorkingDays { get; private set; }

    /// <summary>The first day of a roster week. Validation, publishing and weekly hours all use it.</summary>
    public DayOfWeek WeekStartsOn { get; private set; }

    /// <summary>
    /// Seed values: 12h per day, 48h per week, 11h rest between shifts (EU Working Time Directive daily
    /// rest), at most 6 consecutive working days, weeks starting on Monday.
    /// </summary>
    public static RosterSettings CreateDefault()
        => Create(maxHoursPerDay: 12m, maxHoursPerWeek: 48m, minRestHoursBetweenShifts: 11m, maxConsecutiveWorkingDays: 6, DayOfWeek.Monday);

    public static RosterSettings Create(
        decimal maxHoursPerDay,
        decimal maxHoursPerWeek,
        decimal minRestHoursBetweenShifts,
        int maxConsecutiveWorkingDays,
        DayOfWeek weekStartsOn)
    {
        var settings = new RosterSettings { Id = SingletonId };
        settings.Update(maxHoursPerDay, maxHoursPerWeek, minRestHoursBetweenShifts, maxConsecutiveWorkingDays, weekStartsOn);
        return settings;
    }

    public void Update(
        decimal maxHoursPerDay,
        decimal maxHoursPerWeek,
        decimal minRestHoursBetweenShifts,
        int maxConsecutiveWorkingDays,
        DayOfWeek weekStartsOn)
    {
        var errors = new List<string>();

        if (maxHoursPerDay is <= 0 or > 24)
        {
            errors.Add("Maximum hours per day must be more than 0 and at most 24.");
        }

        if (maxHoursPerWeek is <= 0 or > 168)
        {
            errors.Add("Maximum hours per week must be more than 0 and at most 168.");
        }

        if (maxHoursPerDay > maxHoursPerWeek)
        {
            errors.Add("Maximum hours per day cannot be more than maximum hours per week.");
        }

        if (minRestHoursBetweenShifts is < 0 or > MaxRestHoursLimit)
        {
            errors.Add($"Minimum rest between shifts must be between 0 and {MaxRestHoursLimit} hours.");
        }

        if (maxConsecutiveWorkingDays is < 1 or > MaxConsecutiveDaysLimit)
        {
            errors.Add($"Maximum consecutive working days must be between 1 and {MaxConsecutiveDaysLimit}.");
        }

        if (!Enum.IsDefined(weekStartsOn))
        {
            errors.Add("Week start must be a day of the week.");
        }

        if (errors.Count > 0)
        {
            throw new DomainException("settings.invalid", string.Join(" ", errors));
        }

        MaxHoursPerDay = maxHoursPerDay;
        MaxHoursPerWeek = maxHoursPerWeek;
        MinRestHoursBetweenShifts = minRestHoursBetweenShifts;
        MaxConsecutiveWorkingDays = maxConsecutiveWorkingDays;
        WeekStartsOn = weekStartsOn;
    }
}
