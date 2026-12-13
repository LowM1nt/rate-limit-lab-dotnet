using RateLimitLab.Core;

var builder = WebApplication.CreateBuilder(args);

// 10 fichas de rajada, recarregando 1 por segundo, por IP.
builder.Services.AddSingleton(new TokenBucketRateLimiter(capacity: 10, refillPerSecond: 1));

var app = builder.Build();

// Middleware: aplica o limite só em /api/* e devolve os cabeçalhos
// padrão de rate limit. Quem estoura recebe 429 + Retry-After.
app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api"))
    {
        await next();
        return;
    }

    var limiter = context.RequestServices.GetRequiredService<TokenBucketRateLimiter>();
    var key = context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
    var decision = limiter.TryAcquire(key);

    context.Response.Headers["X-RateLimit-Limit"] = decision.Limit.ToString();
    context.Response.Headers["X-RateLimit-Remaining"] = decision.Remaining.ToString();

    if (!decision.Allowed)
    {
        var retrySeconds = Math.Max(1, (int)Math.Ceiling(decision.RetryAfter.TotalSeconds));
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = retrySeconds.ToString();
        await context.Response.WriteAsJsonAsync(new
        {
            erro = "Muitas requisições. Tenta de novo em instantes.",
            retryAfterSegundos = retrySeconds,
        });
        return;
    }

    await next();
});

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/api/ping", () => Results.Ok(new
{
    mensagem = "pong",
    horarioUtc = DateTimeOffset.UtcNow,
}));

app.Run();
