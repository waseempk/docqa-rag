using System.Threading.RateLimiting;

namespace DocQa.Api.Auth;

/// <summary>
/// Five wrong passwords block that email from that address for five minutes. Other addresses are not affected, so
/// nobody can lock a colleague out by guessing. Unknown emails are blocked the same way, which gives nothing away.
/// </summary>
public sealed class LoginThrottle : IDisposable
{
    private readonly PartitionedRateLimiter<string> _failures = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ =>
            new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(5) }));

    public bool IsBlocked(HttpContext http, string email)
    {
        using var lease = _failures.AttemptAcquire(Key(http, email), 0);   // 0 only asks if any are left
        return !lease.IsAcquired;
    }

    public void RecordFailure(HttpContext http, string email) => _failures.AttemptAcquire(Key(http, email)).Dispose();

    private static string Key(HttpContext http, string email) =>
        $"{http.Connection.RemoteIpAddress}|{email.Trim().ToUpperInvariant()}";

    public void Dispose() => _failures.Dispose();
}
