using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Application.Common;
using ShiftGuard.Domain.Auditing;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Rosters;
using ShiftGuard.Domain.Shifts;
using ShiftGuard.Infrastructure.Persistence;
using static ShiftGuard.IntegrationTests.Persistence.TestData;

namespace ShiftGuard.IntegrationTests.Persistence;

public class UnitOfWorkTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task An_assignment_and_its_audit_entry_are_saved_together()
    {
        await using var db = await TestDatabase.CreateAsync();
        var employee = Employee();
        var shift = Shift("2026-11-30", "08:00", "16:00");
        await db.AddAsync(employee, shift);

        await db.InScopeAsync(async sp =>
        {
            var loaded = (await sp.GetRequiredService<IShiftRepository>().GetByIdAsync(shift.Id, None))!;
            loaded.AssignTo((await sp.GetRequiredService<IEmployeeRepository>().GetByIdAsync(employee.Id, None))!, Now);
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync(None);
            Assert.Empty(loaded.DomainEvents);
        });

        var (saved, audit) = await ReadBackAsync(db);
        Assert.Equal(employee.Id, Assert.Single(saved).AssignedEmployeeId);
        var entry = Assert.Single(audit);
        Assert.Equal((AuditActions.ShiftAssigned, shift.Id), (entry.Action, entry.EntityId));
    }

    [Fact]
    public async Task Events_are_dispatched_only_once()
    {
        await using var db = await TestDatabase.CreateAsync();
        var employee = Employee();
        var shift = Shift("2026-11-30", "08:00", "16:00");
        await db.AddAsync(employee, shift);

        await db.InScopeAsync(async sp =>
        {
            var unitOfWork = sp.GetRequiredService<IUnitOfWork>();
            var loaded = (await sp.GetRequiredService<IShiftRepository>().GetByIdAsync(shift.Id, None))!;
            loaded.AssignTo((await sp.GetRequiredService<IEmployeeRepository>().GetByIdAsync(employee.Id, None))!, Now);
            await unitOfWork.SaveChangesAsync(None);
            await unitOfWork.SaveChangesAsync(None);
        });

        Assert.Single((await ReadBackAsync(db)).Audit);
    }

    [Fact]
    public async Task A_successful_operation_is_committed()
    {
        await using var db = await TestDatabase.CreateAsync();

        await db.InScopeAsync(sp => Transaction(sp, () => Result.Success()));

        Assert.Single(await EmployeesAsync(db));
    }

    [Fact]
    public async Task A_failed_result_rolls_back_everything_already_saved_in_the_transaction()
    {
        await using var db = await TestDatabase.CreateAsync();

        var result = await db.InScopeAsync(sp => Transaction(sp, () => Error.Conflict("test.failed", "Failed on purpose.")));

        Assert.False(result.IsSuccess);
        Assert.Empty(await EmployeesAsync(db));
    }

    [Fact]
    public async Task An_exception_rolls_back_the_transaction()
    {
        await using var db = await TestDatabase.CreateAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => db.InScopeAsync(sp => Transaction(sp, () => throw new InvalidOperationException("Boom."))));

        Assert.Empty(await EmployeesAsync(db));
    }

    [Fact]
    public async Task A_nested_operation_joins_the_outer_transaction()
    {
        await using var db = await TestDatabase.CreateAsync();

        await db.InScopeAsync(sp => sp.GetRequiredService<IUnitOfWork>().InTransactionAsync(
            async ct =>
            {
                var inner = await Transaction(sp, () => Result.Success());
                Assert.True(inner.IsSuccess);
                return (Result)Error.Conflict("test.outer_failed", "The outer operation fails after the inner one succeeded.");
            },
            None));

        Assert.Empty(await EmployeesAsync(db));
    }

    [Fact]
    public async Task Handlers_that_keep_raising_events_are_stopped_and_nothing_is_saved()
    {
        await using var db = await TestDatabase.CreateAsync(configure: services =>
            services.AddScoped<IDomainEventHandler<ShiftAssignmentChanged>, PingPongHandler>());
        var employee = Employee();
        var shift = Shift("2026-11-30", "08:00", "16:00");
        await db.AddAsync(employee, shift);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => db.InScopeAsync(async sp =>
        {
            var loaded = (await sp.GetRequiredService<IShiftRepository>().GetByIdAsync(shift.Id, None))!;
            loaded.AssignTo((await sp.GetRequiredService<IEmployeeRepository>().GetByIdAsync(employee.Id, None))!, Now);
            await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync(None);
        }));

        Assert.Contains("dispatch rounds", error.Message);
        var (saved, audit) = await ReadBackAsync(db);
        Assert.Null(Assert.Single(saved).AssignedEmployeeId);
        Assert.Empty(audit);
    }

    [Fact]
    public async Task Every_handler_for_an_event_runs_in_registration_order()
    {
        var calls = new List<string>();
        await using var db = await TestDatabase.CreateAsync(configure: services =>
        {
            services.AddSingleton(calls);
            services.AddScoped<IDomainEventHandler<RosterPublished>, FirstRecorder>();
            services.AddScoped<IDomainEventHandler<RosterPublished>, SecondRecorder>();
        });
        var published = new RosterPublished(Guid.NewGuid(), D("2026-11-30"), D("2026-12-06"), [], [], null, Now);

        await db.InScopeAsync(async sp =>
        {
            var dispatcher = sp.GetRequiredService<IDomainEventDispatcher>();
            await dispatcher.DispatchAsync(published, None);
            await dispatcher.DispatchAsync(new NobodyListens(Now), None);
        });

        Assert.Equal(["first", "second"], calls);
    }

    private static Task<Result> Transaction(IServiceProvider sp, Func<Result> outcome)
        => sp.GetRequiredService<IUnitOfWork>().InTransactionAsync(
            async ct =>
            {
                sp.GetRequiredService<IEmployeeRepository>().Add(Employee());
                await sp.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
                return outcome();
            },
            None);

    private static Task<List<Domain.Employees.Employee>> EmployeesAsync(TestDatabase db)
        => db.InScopeAsync(sp => sp.GetRequiredService<ShiftGuardDbContext>().Employees.ToListAsync());

    private static Task<(List<Shift> Shifts, List<AuditEntry> Audit)> ReadBackAsync(TestDatabase db)
        => db.InScopeAsync(async sp =>
        {
            var context = sp.GetRequiredService<ShiftGuardDbContext>();
            return (await context.Shifts.ToListAsync(), await context.AuditEntries.ToListAsync());
        });

    /// <summary>Undoes every assignment change, which raises another change: an endless cycle.</summary>
    private sealed class PingPongHandler(IShiftRepository shifts, IEmployeeRepository employees) : IDomainEventHandler<ShiftAssignmentChanged>
    {
        public async Task HandleAsync(ShiftAssignmentChanged domainEvent, CancellationToken cancellationToken)
        {
            var shift = (await shifts.GetByIdAsync(domainEvent.ShiftId, cancellationToken))!;
            if (shift.IsAssigned)
            {
                shift.Unassign(domainEvent.OccurredAt);
            }
            else
            {
                shift.AssignTo((await employees.GetByIdAsync(domainEvent.PreviousEmployeeId!.Value, cancellationToken))!, domainEvent.OccurredAt);
            }
        }
    }

    private sealed class FirstRecorder(List<string> calls) : IDomainEventHandler<RosterPublished>
    {
        public Task HandleAsync(RosterPublished domainEvent, CancellationToken cancellationToken)
        {
            calls.Add("first");
            return Task.CompletedTask;
        }
    }

    private sealed class SecondRecorder(List<string> calls) : IDomainEventHandler<RosterPublished>
    {
        public Task HandleAsync(RosterPublished domainEvent, CancellationToken cancellationToken)
        {
            calls.Add("second");
            return Task.CompletedTask;
        }
    }

    private sealed record NobodyListens(DateTimeOffset OccurredAt) : IDomainEvent;
}
