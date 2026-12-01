using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Common;
using ShiftGuard.Domain.Shifts;

namespace ShiftGuard.IntegrationTests.Api;

/// <summary>
/// Checking the rules and saving the assignment must behave as one step even when requests arrive together.
/// Without that, every parallel request sees "no other shifts" and all of them pass the overlap check.
/// </summary>
public class ConcurrencyApiTests
{
    [Fact]
    public async Task Parallel_assignments_that_conflict_with_each_other_cannot_all_succeed()
    {
        // Hold every request just after it has read the employee's shifts for the rule check, until all of
        // them have read (or a short timeout passes). This forces the worst interleaving on every run
        // instead of relying on timing luck.
        var gate = new CheckGate(participants: 8, maxWait: TimeSpan.FromMilliseconds(250));
        await using var api = new ShiftGuardApiFactory(configureServices: services => PauseAfterRuleCheckReads(services, gate));
        using var client = api.CreateClient();
        var nurse = await client.CreateEmployeeAsync("Test Nurse A");

        // Eight shifts on one day that all overlap each other (08-16, 09-17, ... 15-23).
        var shifts = new List<Guid>();
        for (var hour = 8; hour < 16; hour++)
        {
            shifts.Add((await client.CreateShiftAsync("2026-11-30", $"{hour:00}:00", $"{hour + 8:00}:00")).Id);
        }

        gate.Open();
        var responses = await Task.WhenAll(shifts.Select(id => Task.Run(() => client.AssignAsync(id, nurse.Id))));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        var saved = await client.ShiftsAsync("2026-11-30", "2026-11-30");
        Assert.Single(saved, s => s.AssignedEmployeeId == nurse.Id);
        Assert.Single(await client.AuditAsync());
    }

    [Fact]
    public async Task Parallel_assignments_that_do_not_conflict_all_succeed()
    {
        await using var api = new ShiftGuardApiFactory();
        using var client = api.CreateClient();

        var pairs = new List<(Guid Shift, Guid Employee)>();
        for (var i = 0; i < 8; i++)
        {
            var employee = await client.CreateEmployeeAsync($"Test Nurse {i}");
            var shift = await client.CreateShiftAsync("2026-11-30", "08:00", "16:00");
            pairs.Add((shift.Id, employee.Id));
        }

        // Task.Run: SQLite I/O is synchronous, so without it each in-memory request would finish before the next started.
        var responses = await Task.WhenAll(pairs.Select(p => Task.Run(() => client.AssignAsync(p.Shift, p.Employee))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.All(await client.ShiftsAsync("2026-11-30", "2026-11-30"), s => Assert.NotNull(s.AssignedEmployeeId));
    }

    private static void PauseAfterRuleCheckReads(IServiceCollection services, CheckGate gate)
    {
        var original = services.Single(d => d.ServiceType == typeof(IShiftRepository));
        var implementation = original.ImplementationType!;
        services.Remove(original);
        services.Add(new ServiceDescriptor(implementation, implementation, original.Lifetime));
        services.Add(new ServiceDescriptor(
            typeof(IShiftRepository),
            provider => new PausingShiftRepository((IShiftRepository)provider.GetRequiredService(implementation), gate),
            original.Lifetime));
    }

    /// <summary>Lets the first N arrivals through together, or each one alone after <c>maxWait</c>.</summary>
    private sealed class CheckGate(int participants, TimeSpan maxWait)
    {
        private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrived;
        private volatile bool _open;

        public void Open() => _open = true;

        public async Task ArriveAsync()
        {
            if (!_open)
            {
                return;
            }

            if (Interlocked.Increment(ref _arrived) >= participants)
            {
                _allArrived.TrySetResult();
            }

            await Task.WhenAny(_allArrived.Task, Task.Delay(maxWait));
        }
    }

    private sealed class PausingShiftRepository(IShiftRepository inner, CheckGate gate) : IShiftRepository
    {
        public async Task<IReadOnlyList<Shift>> ListAssignedToEmployeeAsync(Guid employeeId, DateRange dates, CancellationToken cancellationToken)
        {
            var shifts = await inner.ListAssignedToEmployeeAsync(employeeId, dates, cancellationToken);
            await gate.ArriveAsync();
            return shifts;
        }

        public Task<Shift?> GetByIdAsync(Guid id, CancellationToken cancellationToken) => inner.GetByIdAsync(id, cancellationToken);

        public Task<IReadOnlyList<Shift>> ListByDateRangeAsync(DateRange dates, CancellationToken cancellationToken)
            => inner.ListByDateRangeAsync(dates, cancellationToken);

        public void Add(Shift shift) => inner.Add(shift);

        public void Remove(Shift shift) => inner.Remove(shift);
    }
}
