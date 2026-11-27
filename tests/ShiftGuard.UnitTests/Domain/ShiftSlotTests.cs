using ShiftGuard.Domain.Common;
using static ShiftGuard.UnitTests.TestData.Build;

namespace ShiftGuard.UnitTests.Domain;

public class ShiftSlotTests
{
    [Fact]
    public void Day_shift_ends_on_the_same_day()
    {
        var slot = Slot("2026-11-30", "09:00", "16:30");

        Assert.False(slot.CrossesMidnight);
        Assert.Equal(new DateTime(2026, 11, 30, 16, 30, 0), slot.EndsAt);
        Assert.Equal(7.5m, slot.Hours);
    }

    [Fact]
    public void Night_shift_ends_the_next_day_across_a_month_end()
    {
        var slot = Slot("2026-11-30", "22:00", "06:00");

        Assert.True(slot.CrossesMidnight);
        Assert.Equal(new DateTime(2026, 11, 30, 22, 0, 0), slot.StartsAt);
        Assert.Equal(new DateTime(2026, 12, 1, 6, 0, 0), slot.EndsAt);
        Assert.Equal(8m, slot.Hours);
        Assert.Equal("Mon 2026-11-30 22:00-06:00 (+1)", slot.Describe());
    }

    [Fact]
    public void Night_shift_on_new_years_eve_ends_next_year()
    {
        Assert.Equal(new DateTime(2027, 1, 1, 7, 0, 0), Slot("2026-12-31", "19:00", "07:00").EndsAt);
    }

    [Fact]
    public void Shift_ending_at_midnight_ends_at_the_start_of_the_next_day()
    {
        var slot = Slot("2026-11-30", "16:00", "00:00");

        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0), slot.EndsAt);
        Assert.Equal(8m, slot.Hours);
    }

    [Fact]
    public void Same_start_and_end_time_is_rejected()
    {
        var error = Assert.Throws<DomainException>(() => Slot("2026-11-30", "08:00", "08:00"));

        Assert.Equal("shift.zero_length", error.Code);
    }
}
