using RateLimitLab.Core;
using Xunit;

namespace RateLimitLab.Tests;

/// <summary>Relógio manual: o teste avança o tempo sem esperar de verdade.</summary>
internal sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

public class TokenBucketRateLimiterTests
{
    [Fact]
    public void Permite_rajada_ate_a_capacidade_e_depois_bloqueia()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 3, refillPerSecond: 1, new ManualClock());

        Assert.True(limiter.TryAcquire("ip-1").Allowed);
        Assert.True(limiter.TryAcquire("ip-1").Allowed);
        var terceira = limiter.TryAcquire("ip-1");
        Assert.True(terceira.Allowed);
        Assert.Equal(0, terceira.Remaining);

        var quarta = limiter.TryAcquire("ip-1");
        Assert.False(quarta.Allowed);
        Assert.Equal(3, quarta.Limit);
        Assert.Equal(TimeSpan.FromSeconds(1), quarta.RetryAfter);
    }

    [Fact]
    public void Recarrega_com_o_tempo_sem_passar_da_capacidade()
    {
        var clock = new ManualClock();
        var limiter = new TokenBucketRateLimiter(capacity: 2, refillPerSecond: 1, clock);

        limiter.TryAcquire("ip-1");
        limiter.TryAcquire("ip-1");
        Assert.False(limiter.TryAcquire("ip-1").Allowed);

        clock.Advance(TimeSpan.FromSeconds(10)); // recarregaria 10, mas o teto é 2
        Assert.True(limiter.TryAcquire("ip-1").Allowed);
        Assert.True(limiter.TryAcquire("ip-1").Allowed);
        Assert.False(limiter.TryAcquire("ip-1").Allowed);
    }

    [Fact]
    public void RetryAfter_reflete_a_recarga_parcial()
    {
        var clock = new ManualClock();
        var limiter = new TokenBucketRateLimiter(capacity: 1, refillPerSecond: 2, clock);

        Assert.True(limiter.TryAcquire("ip-1").Allowed);
        clock.Advance(TimeSpan.FromMilliseconds(250)); // meia ficha

        var bloqueada = limiter.TryAcquire("ip-1");
        Assert.False(bloqueada.Allowed);
        Assert.Equal(TimeSpan.FromMilliseconds(250), bloqueada.RetryAfter);
    }

    [Fact]
    public void Chaves_diferentes_tem_bandes_independentes()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 1, refillPerSecond: 1, new ManualClock());

        Assert.True(limiter.TryAcquire("ip-1").Allowed);
        Assert.False(limiter.TryAcquire("ip-1").Allowed);
        Assert.True(limiter.TryAcquire("ip-2").Allowed);
    }

    [Fact]
    public async Task Concorrencia_nao_consume_a_mesma_ficha_duas_vezes()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 50, refillPerSecond: 1, new ManualClock());

        var resultados = await Task.WhenAll(
            Enumerable.Range(0, 200).Select(_ => Task.Run(() => limiter.TryAcquire("ip-1"))));

        Assert.Equal(50, resultados.Count(r => r.Allowed));
        Assert.Equal(150, resultados.Count(r => !r.Allowed));
    }

    [Fact]
    public void Rejeita_recarga_nao_finita()
    {
        // NaN passaria num "<= 0" comum e envenenaria o balde em silêncio;
        // infinito recarregaria tudo na hora, anulando o limite.
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TokenBucketRateLimiter(10, double.NaN, new ManualClock()));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TokenBucketRateLimiter(10, double.PositiveInfinity, new ManualClock()));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TokenBucketRateLimiter(10, double.NegativeInfinity, new ManualClock()));
    }

    [Fact]
    public void Rejeita_chave_vazia_ou_nula()
    {
        var limiter = new TokenBucketRateLimiter(capacity: 1, refillPerSecond: 1, new ManualClock());

        Assert.ThrowsAny<ArgumentException>(() => limiter.TryAcquire(""));
        Assert.ThrowsAny<ArgumentException>(() => limiter.TryAcquire("   "));
        Assert.ThrowsAny<ArgumentException>(() => limiter.TryAcquire(null!));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(10, 0)]
    [InlineData(10, -2)]
    public void Rejeita_configuracao_invalida(int capacity, double refill)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new TokenBucketRateLimiter(capacity, refill, new ManualClock()));
    }
}
