using ShiftGuard.Application.Abstractions;
using ShiftGuard.Domain.Settings;

namespace ShiftGuard.Application.Settings;

public sealed record RosterSettingsRequest
{
    public required decimal MaxHoursPerDay { get; init; }

    public required decimal MaxHoursPerWeek { get; init; }

    public required decimal MinRestHoursBetweenShifts { get; init; }

    public required int MaxConsecutiveWorkingDays { get; init; }

    public required DayOfWeek WeekStartsOn { get; init; }
}

public sealed record RosterSettingsDto(
    decimal MaxHoursPerDay,
    decimal MaxHoursPerWeek,
    decimal MinRestHoursBetweenShifts,
    int MaxConsecutiveWorkingDays,
    DayOfWeek WeekStartsOn)
{
    public static RosterSettingsDto From(RosterSettings settings)
        => new(
            settings.MaxHoursPerDay,
            settings.MaxHoursPerWeek,
            settings.MinRestHoursBetweenShifts,
            settings.MaxConsecutiveWorkingDays,
            settings.WeekStartsOn);
}

public sealed class SettingsService(IRosterSettingsRepository settings, IUnitOfWork unitOfWork)
{
    public async Task<RosterSettingsDto> GetAsync(CancellationToken cancellationToken)
        => RosterSettingsDto.From(await settings.GetAsync(cancellationToken));

    /// <summary>New limits apply to future checks; existing assignments are re-judged when a week is validated.</summary>
    public Task<RosterSettingsDto> UpdateAsync(RosterSettingsRequest request, CancellationToken cancellationToken)
        => unitOfWork.InTransactionAsync(ct => UpdateCoreAsync(request, ct), cancellationToken);

    private async Task<RosterSettingsDto> UpdateCoreAsync(RosterSettingsRequest request, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        current.Update(
            request.MaxHoursPerDay,
            request.MaxHoursPerWeek,
            request.MinRestHoursBetweenShifts,
            request.MaxConsecutiveWorkingDays,
            request.WeekStartsOn);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RosterSettingsDto.From(current);
    }
}
