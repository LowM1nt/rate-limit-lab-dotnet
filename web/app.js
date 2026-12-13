// Mesma lógica do TokenBucketRateLimiter em C# (src/RateLimitLab.Core):
// balde com capacidade, recarga preguiçosa pelo tempo decorrido,
// 1 ficha por requisição e Retry-After quando o balde está vazio.
const CAPACIDADE = 10;
const RECARGA_POR_SEGUNDO = 1;

let fichas = CAPACIDADE;
let ultimaRecarga = performance.now();
let sequencia = 0;

const elFichas = document.getElementById("fichas");
const elPlacar = document.getElementById("placar");
const elBarra = document.getElementById("barra-fichas");
const elLog = document.getElementById("log");

function recarregar() {
  const agora = performance.now();
  const segundos = (agora - ultimaRecarga) / 1000;
  if (segundos > 0) {
    fichas = Math.min(CAPACIDADE, fichas + segundos * RECARGA_POR_SEGUNDO);
    ultimaRecarga = agora;
  }
}

function desenhar() {
  recarregar();
  const inteiras = Math.floor(fichas);
  elFichas.innerHTML = "";
  for (let i = 0; i < CAPACIDADE; i++) {
    const f = document.createElement("span");
    f.className = "ficha" + (i < inteiras ? " cheia" : "");
    elFichas.appendChild(f);
  }
  elPlacar.textContent = `${inteiras} restante${inteiras === 1 ? "" : "s"}`;
  elBarra.style.width = `${(fichas / CAPACIDADE) * 100}%`;
}

function registrar(ok, texto) {
  const linha = document.createElement("div");
  linha.className = "linha-log " + (ok ? "ok" : "bloqueada");
  linha.innerHTML = `<span class="ponto"></span><span>${texto}</span>`;
  elLog.prepend(linha);
  while (elLog.children.length > 8) elLog.lastChild.remove();
}

function enviar() {
  recarregar();
  sequencia += 1;
  if (fichas >= 1) {
    fichas -= 1;
    registrar(true, `#${sequencia} · 200 OK · X-RateLimit-Remaining: ${Math.floor(fichas)}`);
  } else {
    const retry = Math.ceil((1 - fichas) / RECARGA_POR_SEGUNDO);
    registrar(false, `#${sequencia} · 429 Too Many Requests · Retry-After: ${retry}s`);
  }
  desenhar();
}

document.getElementById("uma").addEventListener("click", enviar);
document.getElementById("rajada").addEventListener("click", () => {
  for (let i = 0; i < 15; i++) enviar();
});
document.getElementById("reset").addEventListener("click", () => {
  fichas = CAPACIDADE;
  ultimaRecarga = performance.now();
  elLog.innerHTML = "";
  desenhar();
});

desenhar();
setInterval(desenhar, 250); // só redesenha a recarga; a conta é preguiçosa
