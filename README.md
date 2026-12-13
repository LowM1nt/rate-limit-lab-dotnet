# Rate Limit Lab — token bucket em C#/.NET

Laboratório pessoal de **rate limiting** em **C#/.NET 8**: um limitador
*token bucket* por chave (IP, usuário ou API key), thread-safe, com relógio
injetável para teste, uma **Minimal API** que devolve **429 + Retry-After**
e um simulador no navegador com a mesma lógica.

> **Demo no navegador:** https://lowm1nt.github.io/rate-limit-lab-dotnet/
> (manda uma rajada de 15 e vê o balde esvaziar e recarregar)

## Como funciona

1. **Balde** — cada chave tem até 10 fichas. Cada requisição consome 1.
2. **Recarga preguiçosa** — as fichas voltam a 1 por segundo, calculadas na
   hora da requisição pelo tempo que passou. Sem timer em background.
3. **Rajada x média** — a rajada curta passa (cliente abrindo a tela), mas a
   média fica limitada. Na janela fixa, o cliente pode mandar o dobro do
   limite na virada da janela; no token bucket, não.
4. **429 educado** — sem ficha, a API responde `429` com `Retry-After`,
   `X-RateLimit-Limit` e `X-RateLimit-Remaining`, para o cliente saber
   quando tentar de novo em vez de martelar o servidor.

## Rodar

Testes (xUnit):

```bash
dotnet test tests/RateLimitLab.Tests/RateLimitLab.Tests.csproj
```

API:

```bash
dotnet run --project src/RateLimitLab.Api
# GET /health   -> { "status": "ok" }
# GET /api/ping -> 200 até estourar o balde, depois 429 + Retry-After
```

Painel web (estático, sem build): abra `web/index.html` ou a demo no
GitHub Pages.

## Estrutura

```
src/RateLimitLab.Core/TokenBucketRateLimiter.cs   núcleo: balde, recarga, lock por chave
src/RateLimitLab.Api/Program.cs                   Minimal API + middleware de limite
tests/RateLimitLab.Tests/                         xUnit, relógio manual, teste de concorrência
web/                                              simulador (HTML/CSS/JS, padrão visual Releasy)
```

## O que aprendi

- Rate limit bom não é só bloquear: é **informar**. `Retry-After` e os
  cabeçalhos `X-RateLimit-*` transformam um erro seco num contrato com o
  cliente.
- **Relógio injetável** (`TimeProvider`) muda o jogo no teste: dá para
  avançar o tempo na mão e testar recarga parcial sem `Thread.Sleep`.
- Concorrência é onde o limitador quebra em silêncio: sem lock por balde,
  duas requisições simultâneas consomem a mesma ficha. O teste com 200
  tentativas paralelas para 50 fichas prova o comportamento.
- O ASP.NET Core já tem rate limiter embutido
  (`Microsoft.AspNetCore.RateLimiting`). Fazer um na mão foi de propósito:
  entender o algoritmo antes de usar o pronto — em produção, eu usaria o
  da plataforma (ou um gateway), não este código.

## Limitações (de propósito)

- Estado **em memória, numa instância só**. Com várias instâncias atrás de
  um balanceador, cada uma teria seu balde — o certo seria Redis ou o
  limite no gateway.
- As chaves nunca expiram do dicionário; num serviço real, precisaria de
  limpeza periódica dos baldes parados.
- Projeto de estudo, não está em produção.
