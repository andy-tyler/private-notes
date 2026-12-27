using System.Collections.Concurrent;

namespace PrivateNotes.Poc09.Service;

/// <summary>Token-bucket rate limiter: 60 requests/minute sustained per
/// device with a burst of 120 (docs/design/sync-protocol.md "Limits").</summary>
public sealed class RateLimiter
{
    public const double Capacity = 120;
    public const double RefillPerSecond = 1.0; // 60/minute

    private readonly ConcurrentDictionary<string, Bucket> _buckets = new();
    private readonly TimeProvider _timeProvider;

    public RateLimiter(TimeProvider timeProvider) => _timeProvider = timeProvider;

    public bool TryAcquire(string key)
    {
        var bucket = _buckets.GetOrAdd(key, _ => new Bucket());
        lock (bucket)
        {
            var now = _timeProvider.GetTimestamp();
            var elapsed = _timeProvider.GetElapsedTime(bucket.LastRefill, now).TotalSeconds;
            bucket.Tokens = Math.Min(Capacity, bucket.Tokens + elapsed * RefillPerSecond);
            bucket.LastRefill = now;
            if (bucket.Tokens < 1) return false;
            bucket.Tokens -= 1;
            return true;
        }
    }

    private sealed class Bucket
    {
        public double Tokens = Capacity;
        public long LastRefill;
    }
}
