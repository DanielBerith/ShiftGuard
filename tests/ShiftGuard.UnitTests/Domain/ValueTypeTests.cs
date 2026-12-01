using System.Globalization;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Domain;

public class DateRangeTests
{
    [Fact]
    public void End_before_start_is_rejected()
    {
        var error = Assert.Throws<DomainException>(() => new DateRange(Date("2026-12-01"), Date("2026-11-30")));

        Assert.Equal("date_range.invalid", error.Code);
        Assert.Contains("2026-11-30", error.Message);
    }

    [Fact]
    public void Ranges_are_inclusive_at_both_ends()
    {
        var week = new DateRange(Date("2026-11-30"), Date("2026-12-06"));

        Assert.Equal(7, week.DayCount);
        Assert.True(week.Contains(Date("2026-11-30")));
        Assert.True(week.Contains(Date("2026-12-06")));
        Assert.False(week.Contains(Date("2026-11-29")));
        Assert.False(week.Contains(Date("2026-12-07")));
    }

    [Fact]
    public void A_single_day_range_contains_only_that_day()
    {
        var day = DateRange.SingleDay(Date("2026-12-31"));

        Assert.Equal((1, true, false), (day.DayCount, day.Contains(Date("2026-12-31")), day.Contains(Date("2027-01-01"))));
    }

    [Fact]
    public void Around_extends_either_side_across_month_and_year_ends()
    {
        var range = DateRange.Around(Date("2026-12-31"), daysBefore: 31, daysAfter: 1);

        Assert.Equal((Date("2026-11-30"), Date("2027-01-01")), (range.Start, range.End));
    }

    [Fact]
    public void Union_covers_both_ranges_even_with_a_gap_between_them()
    {
        var first = new DateRange(Date("2026-11-30"), Date("2026-12-01"));
        var second = new DateRange(Date("2026-12-05"), Date("2026-12-06"));

        Assert.Equal(new DateRange(Date("2026-11-30"), Date("2026-12-06")), first.Union(second));
        Assert.Equal(first.Union(second), second.Union(first));
    }

    [Fact]
    public void Ranges_with_the_same_dates_are_equal_and_print_as_iso_dates()
    {
        var range = new DateRange(Date("2026-11-30"), Date("2026-12-06"));

        Assert.Equal(new DateRange(Date("2026-11-30"), Date("2026-12-06")), range);
        Assert.Equal("2026-11-30..2026-12-06", range.ToString());
    }
}

public class RoleNameTests
{
    [Fact]
    public void Surrounding_whitespace_is_removed()
    {
        Assert.Equal("Care Assistant", RoleName.From("  Care Assistant ").Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_role_is_required(string? value)
    {
        Assert.Equal("role.required", Assert.Throws<DomainException>(() => RoleName.From(value)).Code);
    }

    [Fact]
    public void Roles_longer_than_the_maximum_are_rejected()
    {
        Assert.Equal("Role".PadRight(RoleName.MaxLength, 'x'), RoleName.From("Role".PadRight(RoleName.MaxLength, 'x')).Value);
        Assert.Equal("role.too_long", Assert.Throws<DomainException>(() => RoleName.From(new string('x', RoleName.MaxLength + 1))).Code);
    }

    [Fact]
    public void Equality_ignores_case_and_keeps_the_original_spelling()
    {
        var (upper, lower) = (RoleName.From("NURSE"), RoleName.From("nurse"));

        Assert.True(upper == lower);
        Assert.False(upper != lower);
        Assert.True(upper.Equals((object)lower));
        Assert.Equal(upper.GetHashCode(), lower.GetHashCode());
        Assert.Equal("NURSE", upper.ToString());
        Assert.Single(new HashSet<RoleName> { upper, lower });
    }

    [Fact]
    public void Different_roles_and_null_are_not_equal()
    {
        var nurse = RoleName.From("Nurse");

        Assert.NotEqual(nurse, RoleName.From("Doctor"));
        Assert.False(nurse == null);
        Assert.False(nurse.Equals(null));
        Assert.True((RoleName?)null == null);
    }
}

public class EmployeeTests
{
    [Fact]
    public void New_employees_get_a_fresh_id_and_trimmed_name()
    {
        var first = Employee.Create("  Employee A ", Nurse, 37.5m);
        var second = Employee.Create("Employee B", Nurse, 37.5m);

        Assert.Equal("Employee A", first.Name);
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(168)]
    public void Contracted_hours_from_zero_to_a_full_week_are_allowed(int hours)
    {
        Assert.Equal(hours, Employee.Create("Employee A", Nurse, hours).ContractedWeeklyHours);
    }

    [Fact]
    public void Names_longer_than_the_maximum_are_rejected()
    {
        var error = Assert.Throws<DomainException>(() => Employee.Create(new string('x', Employee.MaxNameLength + 1), Nurse, 38m));

        Assert.Equal("employee.name_too_long", error.Code);
    }

    [Fact]
    public void A_failed_update_leaves_the_employee_unchanged()
    {
        var employee = Employee.Create("Employee A", Nurse, 38m);

        Assert.Throws<DomainException>(() => employee.Update("Employee B", Doctor, -1m));

        Assert.Equal(("Employee A", "Nurse", 38m), (employee.Name, employee.Role.Value, employee.ContractedWeeklyHours));
    }
}

public class RuleViolationTests
{
    [Fact]
    public void Shift_ids_are_listed_once_in_chronological_order()
    {
        var (later, earlier) = (Slot("2026-12-01", "08:00", "16:00"), Slot("2026-11-30", "22:00", "06:00"));

        var violation = RuleViolation.Create("test", "message", Staff(), [later, earlier, later]);

        Assert.Equal([earlier.ShiftId, later.ShiftId], violation.ShiftIds);
    }

    [Fact]
    public void The_same_problem_has_the_same_key_whichever_way_round_it_was_found()
    {
        var employee = Staff();
        var (a, b) = (Slot("2026-11-30", "06:00", "14:00"), Slot("2026-11-30", "12:00", "20:00"));

        var fromA = new RuleViolation(RuleCodes.NoOverlap, "a overlaps b", employee.Id, [a.ShiftId, b.ShiftId]);
        var fromB = new RuleViolation(RuleCodes.NoOverlap, "b overlaps a", employee.Id, [b.ShiftId, a.ShiftId]);
        var otherRule = new RuleViolation(RuleCodes.MinimumRest, "rest", employee.Id, [a.ShiftId, b.ShiftId]);

        Assert.Equal(fromA.DeduplicationKey, fromB.DeduplicationKey);
        Assert.NotEqual(fromA.DeduplicationKey, otherRule.DeduplicationKey);
    }
}

public class AssignmentContextTests
{
    [Fact]
    public void The_shift_being_checked_is_never_counted_among_the_others()
    {
        var shift = Slot("2026-11-30", "08:00", "16:00");
        var other = Slot("2026-12-01", "08:00", "16:00");
        var movedVersionOfShift = new ShiftGuard.Domain.Shifts.ShiftSlot(shift.ShiftId, Date("2026-11-30"), Time("09:00"), Time("17:00"), Nurse);

        var context = Context(movedVersionOfShift, [shift, other]);

        Assert.Equal([other.ShiftId], context.OtherShifts.Select(s => s.ShiftId));
    }
}

public class DisplayFormatTests
{
    [Fact]
    public void Formatting_does_not_depend_on_the_server_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("7.5h", DisplayFormat.Hours(7.5m));
            Assert.Equal("Mon 2026-11-30", DisplayFormat.Day(Date("2026-11-30")));
            Assert.Equal("06:05", DisplayFormat.Time(Time("06:05")));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData(12, "12h")]
    [InlineData(0.25, "0.25h")]
    [InlineData(8.333333, "8.33h")]
    public void Hours_are_shown_with_at_most_two_decimals(double hours, string expected)
    {
        Assert.Equal(expected, DisplayFormat.Hours((decimal)hours));
    }
}
