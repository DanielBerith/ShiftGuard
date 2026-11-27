using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Domain.Rules;

/// <summary>Runs every registered rule and collects what was broken.</summary>
public sealed class AssignmentRuleEngine
{
    private readonly IReadOnlyList<IAssignmentRule> _rules;

    public AssignmentRuleEngine(IEnumerable<IAssignmentRule> rules)
    {
        _rules = rules.OrderBy(r => r.Code, StringComparer.Ordinal).ToList();
        if (_rules.Count == 0)
        {
            throw new ArgumentException("At least one rule is required.", nameof(rules));
        }
    }

    public IReadOnlyList<IAssignmentRule> Rules => _rules;

    /// <summary>The dates whose shifts must be loaded to check a shift that starts on <paramref name="shiftDate"/>.</summary>
    public DateRange RequiredWindow(DateOnly shiftDate, RosterSettings settings)
        => _rules.Select(r => r.RequiredWindow(shiftDate, settings)).Aggregate((a, b) => a.Union(b));

    /// <summary>The dates whose shifts must be loaded to check every shift starting within <paramref name="dates"/>.</summary>
    public DateRange RequiredWindow(DateRange dates, RosterSettings settings)
        => RequiredWindow(dates.Start, settings).Union(RequiredWindow(dates.End, settings));

    public IReadOnlyList<RuleViolation> Evaluate(AssignmentContext context)
        => _rules.SelectMany(rule => rule.Evaluate(context)).ToList();
}
