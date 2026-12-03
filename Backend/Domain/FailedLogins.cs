namespace Caja;

internal readonly record struct FailedLogins(int Count, DateTime? LockedUntil)
{
    private const int Limit = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    internal bool IsLocked(DateTime now) => LockedUntil > now;

    internal FailedLogins RecordFailure(DateTime now)
    {
        if (IsLocked(now)) return this;
        var count = LockedUntil.HasValue ? 1 : Count + 1;
        return count == Limit ? new(count, now.Add(LockDuration)) : new(count, null);
    }
}
