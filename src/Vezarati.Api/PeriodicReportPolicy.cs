namespace Vezarati.Api.Models;

internal static class PeriodicReportPolicy
{
    // Repeat submissions keep their own report, attachments and review history.
    public static string BaseKey(string key) => key.Split(":repeat:", StringSplitOptions.None)[0];
    public static string RepeatKey(string key) => BaseKey(key) + ":repeat:" + Guid.NewGuid().ToString("N");
    public static bool IsRecent(DateTimeOffset submittedAt, DateTimeOffset now) => submittedAt > now.AddMonths(-1);
}
