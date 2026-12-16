using System.Collections.Concurrent;

namespace RateLimitLab.Core;

/// <summary>Resultado de uma tentativa de consumo no rate limiter.</summary>
public sealed record RateLimitDecision(
    bool Allowed,
    int Limit,
    int Remaining,
    TimeSpan RetryAfter);

/// <summary>
/// Rate limiter "token bucket" por chave (ex.: IP, usuário ou API key).
///
/// Como funciona: cada chave tem um balde com até <c>capacity</c> fichas.
/// Cada requisição consome 1 ficha; as fichas voltam numa taxa constante
/// (<c>refillPerSecond</c>). Isso permite rajadas curtas até a capacidade,
/// mas limita a média no longo prazo — diferente da janela fixa, que pode
/// deixar passar o dobro do limite na virada da janela.
///
/// Thread-safe: o estado de cada balde é protegido por lock, então várias
/// requisições simultâneas da mesma chave não consomem a mesma ficha.
/// O relógio é injetável (<see cref="TimeProvider"/>) para os testes
/// controlarem o tempo sem esperar de verdade.
/// </summary>
public sealed class TokenBucketRateLimiter
{
    private sealed class Bucket
    {
        public double Tokens;
        public DateTimeOffset LastRefill;
        public readonly object Gate = new();
    }

    private readonly ConcurrentDictionary<string, Bucket> _buckets = new();
    private readonly int _capacity;
    private readonly double _refillPerSecond;
    private readonly TimeProvider _clock;

    public TokenBucketRateLimiter(int capacity, double refillPerSecond, TimeProvider? clock = null)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity), "A capacidade precisa ser positiva.");
        if (!double.IsFinite(refillPerSecond) || refillPerSecond <= 0)
            throw new ArgumentOutOfRangeException(nameof(refillPerSecond), "A recarga precisa ser positiva.");

        _capacity = capacity;
        _refillPerSecond = refillPerSecond;
        _clock = clock ?? TimeProvider.System;
    }

    public int Capacity => _capacity;

    /// <summary>Tenta consumir 1 ficha da chave. Nunca lança por falta de ficha.</summary>
    public RateLimitDecision TryAcquire(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var now = _clock.GetUtcNow();
        var bucket = _buckets.GetOrAdd(key, _ => new Bucket
        {
            Tokens = _capacity,
            LastRefill = now,
        });

        lock (bucket.Gate)
        {
            // Recarga preguiçosa: só calcula quando a chave aparece de novo,
            // sem timer em background.
            var elapsed = (now - bucket.LastRefill).TotalSeconds;
            if (elapsed > 0)
            {
                bucket.Tokens = Math.Min(_capacity, bucket.Tokens + elapsed * _refillPerSecond);
                bucket.LastRefill = now;
            }

            if (bucket.Tokens >= 1)
            {
                bucket.Tokens -= 1;
                return new RateLimitDecision(
                    Allowed: true,
                    Limit: _capacity,
                    Remaining: (int)Math.Floor(bucket.Tokens),
                    RetryAfter: TimeSpan.Zero);
            }

            // Tempo até juntar a próxima ficha inteira.
            var missing = 1 - bucket.Tokens;
            var retryAfter = TimeSpan.FromSeconds(missing / _refillPerSecond);
            return new RateLimitDecision(
                Allowed: false,
                Limit: _capacity,
                Remaining: 0,
                RetryAfter: retryAfter);
        }
    }
}
