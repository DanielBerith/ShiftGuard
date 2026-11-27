using ShiftGuard.Domain.Employees;
using ShiftGuard.Domain.Rules;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Rules;

public class RoleMatchRuleTests
{
    private readonly RoleMatchRule _rule = new();

    [Fact]
    public void Matching_role_is_fine()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-11-30", "08:00", "16:00", Nurse), employee: Staff(role: Nurse)));

        Assert.Empty(violations);
    }

    [Fact]
    public void Roles_are_compared_case_insensitively()
    {
        var violations = _rule.Evaluate(Context(Slot("2026-11-30", "08:00", "16:00", RoleName.From("nurse")), employee: Staff(role: RoleName.From("NURSE"))));

        Assert.Empty(violations);
    }

    [Fact]
    public void Different_role_is_rejected_naming_both_roles()
    {
        var shift = Slot("2026-11-30", "22:00", "06:00", Doctor);

        var violation = Assert.Single(_rule.Evaluate(Context(shift, employee: Staff("Employee A", Nurse))));

        Assert.Equal(RuleCodes.RoleMatch, violation.Rule);
        Assert.Equal([shift.ShiftId], violation.ShiftIds);
        Assert.Equal("Employee A's role is Nurse, but Mon 2026-11-30 22:00-06:00 (+1) requires Doctor.", violation.Message);
    }
}
