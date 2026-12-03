using System.Globalization;

namespace Caja;

internal sealed record PendingUser(int Id, string Username);
internal sealed record WelcomeView(int AttendedToday, IEnumerable<PendingUser> PendingUsers);
internal sealed record SessionCounts(int ActiveSessions, int InactiveSessions, int BlockedUsers);
internal sealed record ActivityMetric(string Dimension, int Id, string Name, int Assigned, int Attended);
internal sealed record ActivityView(int Id, string Name, int Assigned, int Attended);
internal sealed record DashboardView(int ActiveSessions, int InactiveSessions, int BlockedUsers,
    IEnumerable<ActivityView> Boxes, IEnumerable<ActivityView> Cashiers, IEnumerable<ActivityView> Managers);

internal interface IIndicatorQueries
{
    Task<WelcomeView> Welcome(string role, int actorId);
    Task<(SessionCounts Sessions, IEnumerable<ActivityMetric> Metrics)> Dashboard(DateTime startUtc, DateTime endUtc);
}

internal sealed class IndicatorService(IIndicatorQueries queries)
{
    public Task<WelcomeView> Welcome(string role, int actorId) => queries.Welcome(role, actorId);

    public async Task<DashboardView> Dashboard(string? from, string? to)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TicketRules.BusinessTimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        var end = ReadDate(to, today);
        var start = ReadDate(from, end);
        if (start > end || end == DateOnly.MaxValue)
            throw new ApplicationError(ApplicationErrorKind.Invalid, "Revisa el rango de fechas.");
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(start.ToDateTime(TimeOnly.MinValue), zone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(end.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
        var (sessions, metrics) = await queries.Dashboard(startUtc, endUtc);
        var grouped = metrics.ToLookup(m => m.Dimension, m => new ActivityView(m.Id, m.Name, m.Assigned, m.Attended));
        return new(sessions.ActiveSessions, sessions.InactiveSessions, sessions.BlockedUsers,
            grouped["box"], grouped["cashier"], grouped["manager"]);
    }

    private static DateOnly ReadDate(string? value, DateOnly fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return day;
        throw new ApplicationError(ApplicationErrorKind.Invalid, "La fecha debe tener formato AAAA-MM-DD.");
    }
}
