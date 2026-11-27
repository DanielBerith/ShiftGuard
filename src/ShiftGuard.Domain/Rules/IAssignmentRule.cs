using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Domain.Rules;

/// <summary>
/// One labour rule. To add a rule, implement this interface in the Domain assembly; it is picked
/// up automatically by the application layer's registration.
/// </summary>
public interface IAssignmentRule
{
    /// <summary>Stable identifier, see <see cref="RuleCodes"/>.</summary>
    string Code { get; }

    /// <summary>
    /// The dates whose shifts this rule must see to judge a shift that starts on <paramref name="shiftDate"/>.
    /// The application loads the union of all rules' windows before evaluating.
    /// </summary>
    DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings);

    IEnumerable<RuleViolation> Evaluate(AssignmentContext context);
}
