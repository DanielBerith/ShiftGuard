using ShiftGuard.Application.Common;

namespace ShiftGuard.UnitTests.Application;

public class ResultTests
{
    [Fact]
    public void A_value_converts_into_a_successful_result()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void An_error_converts_into_a_failed_result_whose_value_cannot_be_read()
    {
        Result<int> result = Error.NotFound("thing.not_found", "No such thing.");

        Assert.False(result.IsSuccess);
        Assert.Equal("thing.not_found", result.Error!.Code);
        var thrown = Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Contains("thing.not_found", thrown.Message);
    }

    [Fact]
    public void Results_without_a_value_work_the_same_way()
    {
        Result failed = Error.Conflict("thing.locked", "Locked.");

        Assert.True(Result.Success().IsSuccess);
        Assert.False(failed.IsSuccess);
        Assert.Equal(ErrorKind.Conflict, failed.Error!.Kind);
    }

    [Fact]
    public void Interface_typed_values_use_the_explicit_factory()
    {
        var result = Result.Success<IReadOnlyList<int>>([1, 2, 3]);

        Assert.Equal([1, 2, 3], result.Value);
    }

    [Fact]
    public void Error_factories_set_the_kind_and_start_without_extensions()
    {
        Assert.Equal(ErrorKind.Validation, Error.Validation("a", "b").Kind);
        Assert.Equal(ErrorKind.NotFound, Error.NotFound("a", "b").Kind);
        Assert.Equal(ErrorKind.Conflict, Error.Conflict("a", "b").Kind);
        Assert.Empty(Error.Validation("a", "b").Extensions);
    }

    [Fact]
    public void Broken_rules_carry_the_violations_for_the_client()
    {
        var violation = new ShiftGuard.Domain.Rules.RuleViolation("role-match", "Wrong role.", Guid.NewGuid(), [Guid.NewGuid()]);

        var error = Errors.RulesBroken("assignment.breaks_rules", "Rules broken.", [violation]);

        Assert.Equal(ErrorKind.RuleViolation, error.Kind);
        var listed = Assert.Single(ResultAssert.Violations(error));
        Assert.Equal((violation.Rule, violation.Message, violation.EmployeeId), (listed.Rule, listed.Message, listed.EmployeeId));
    }
}
