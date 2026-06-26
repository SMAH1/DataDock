using System.Collections.Concurrent;

namespace DataDock.Services;

/// <summary>
/// Simple in-memory rate limiter (per IP).
/// Default: max 5 attempts per 60 seconds.
/// </summary>
public sealed class RateLimiter
{
    private readonly int _maxAttempts;
    private readonly TimeSpan _window;

    // IP → list of attempt timestamps
    private readonly ConcurrentDictionary<string, List<DateTime>> _attempts = new();

    public RateLimiter(int maxAttempts = 5, int windowSeconds = 60)
    {
        _maxAttempts = maxAttempts;
        _window = TimeSpan.FromSeconds(windowSeconds);
    }

    /// <summary>
    /// Returns true if the IP is rate-limited (too many recent attempts).
    /// Always records the attempt even when limited.
    /// </summary>
    public bool IsLimited(string ip)
    {
        var now = DateTime.UtcNow;
        var list = _attempts.GetOrAdd(ip, _ => []);

        lock (list)
        {
            // Prune old entries
            list.RemoveAll(t => now - t > _window);

            if (list.Count >= _maxAttempts)
                return true;

            list.Add(now);
            return false;
        }
    }

    /// <summary>Clears the attempt history for an IP (call on successful login).</summary>
    public void Reset(string ip) => _attempts.TryRemove(ip, out _);
}
