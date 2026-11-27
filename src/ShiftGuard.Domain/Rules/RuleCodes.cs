namespace ShiftGuard.Domain.Rules;

/// <summary>Stable identifiers for rules. Clients can switch on these; messages may change.</summary>
public static class RuleCodes
{
    public const string NoOverlap = "no-overlapping-shifts";
    public const string RoleMatch = "role-match";
    public const string MaxDailyHours = "max-daily-hours";
    public const string MaxWeeklyHours = "max-weekly-hours";
    public const string MinimumRest = "minimum-rest";
    public const string MaxConsecutiveDays = "max-consecutive-days";
}
