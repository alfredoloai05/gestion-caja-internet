namespace Caja.Tests;

public sealed class FailedLoginsTests
{
    private static readonly DateTime FirstAttempt = new(2026, 12, 2, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void FifthFailureLocksForFifteenMinutesFromThatFailure()
    {
        var state = new FailedLogins();
        for (var index = 0; index < 4; index++)
        {
            var attemptAt = FirstAttempt.AddMinutes(index);
            state = state.RecordFailure(attemptAt);
            Assert.Equal(index + 1, state.Count);
            Assert.Null(state.LockedUntil);
            Assert.False(state.IsLocked(attemptAt));
        }

        var fifthAttempt = FirstAttempt.AddMinutes(4);
        state = state.RecordFailure(fifthAttempt);
        Assert.Equal(5, state.Count);
        Assert.Equal(fifthAttempt.AddMinutes(15), state.LockedUntil);
        Assert.True(state.IsLocked(fifthAttempt));
    }

    [Fact]
    public void FurtherFailuresDuringLockLeaveCountAndDeadlineIntact()
    {
        var deadline = FirstAttempt.AddMinutes(15);
        var locked = new FailedLogins(5, deadline);

        Assert.True(locked.IsLocked(deadline.AddTicks(-1)));
        Assert.Equal(locked, locked.RecordFailure(deadline.AddTicks(-1)));
    }

    [Fact]
    public void FirstFailureAtExpiryStartsANewSequence()
    {
        var deadline = FirstAttempt.AddMinutes(15);
        var expired = new FailedLogins(5, deadline);

        Assert.False(expired.IsLocked(deadline));
        Assert.Equal(new FailedLogins(1, null), expired.RecordFailure(deadline));
    }
}
