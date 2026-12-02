/** Funções utilitárias e componentes não-bloqueantes (Toast & Modal Sheet Apple HIG). */

const ROTULOS_STATUS = {
  Online: "Online",
  Offline: "Offline",
  Atencao: "Atenção",
  Desconhecido: "Aguardando",
};

/** Escapa texto antes de inserir em HTML (evita XSS com dados vindos da API). */
export function escapar(valor) {
  return String(valor ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}

/** Badge colorido de status (🟢 / 🔴 / 🟡 / cinza). */
export function badgeStatus(status) {
  const classe = (status || "Desconhecido").toLowerCase();
  return `<span class="status ${classe}" role="status">${ROTULOS_STATUS[status] ?? status}</span>`;
}

export function formatarMs(ms) {
  return ms == null ? "--" : `${ms} ms`;
}

/** Interpreta datas ISO garantindo UTC caso o sufixo 'Z' ou offset esteja ausente. */
function parseDataUtc(iso) {
  if (!iso) return null;
  const texto = String(iso);
  const temFuso = /[zZ]$|[+-]\d{2}:\d{2}$/.test(texto);
  return new Date(temFuso ? texto : `${texto}Z`);
}

export function formatarDataHora(iso) {
  const data = parseDataUtc(iso);
  return data ? data.toLocaleString("pt-BR") : "--";
}

/** "há 12s", "há 3 min"... */
export function tempoRelativo(iso) {
  const data = parseDataUtc(iso);
  if (!data) return "nunca";
  const segundos = Math.max(0, Math.round((Date.now() - data.getTime()) / 1000));
  if (segundos < 5) return "agora";
  if (segundos < 60) return `há ${segundos}s`;
  if (segundos < 3600) return `há ${Math.floor(segundos / 60)} min`;
  if (segundos < 86400) return `há ${Math.floor(segundos / 3600)} h`;
  return formatarDataHora(iso);
}

export function formatarIntervalo(segundos) {
  if (segundos < 60) return `${segundos}s`;
  if (segundos < 3600) return `${Math.round(segundos / 60)} min`;
  return `${Math.round(segundos / 3600)} h`;
}

export function obterParametroUrl(nome) {
  return new URLSearchParams(window.location.search).get(nome);
}

/** Exibe uma mensagem num elemento .alerta (tipo: "erro" | "sucesso"). */
export function mostrarMensagem(elemento, texto, tipo = "erro") {
  elemento.textContent = texto;
  elemento.className = `alerta ${tipo}`;
}

export function esconderMensagem(elemento) {
  elemento.className = "alerta oculto";
}

/**
 * Exibe um Toast flutuante não-bloqueante no canto da tela (substitui window.alert).
 */
export function exibirToast(texto, tipo = "sucesso") {
  let container = document.getElementById("toast-container-global");
  if (!container) {
    container = document.createElement("div");
    container.id = "toast-container-global";
    container.className = "toast-container";
    container.setAttribute("aria-live", "polite");
    document.body.appendChild(container);
  }

  const toast = document.createElement("div");
  toast.className = `toast-apple ${tipo}`;
  toast.textContent = texto;
  container.appendChild(toast);

  setTimeout(() => {
    toast.remove();
  }, 3800);
}

/**
 * Exibe um Modal Sheet translúcido de confirmação (substitui window.confirm).
 * Retorna uma Promise<boolean>.
 */
export function confirmarModal({
  titulo = "Confirmar ação",
  mensagem = "Deseja continuar?",
  textoConfirmar = "Confirmar",
  perigo = true,
} = {}) {
  return new Promise((resolve) => {
    const backdrop = document.createElement("div");
    backdrop.className = "modal-backdrop";
    backdrop.innerHTML = `
      <div class="modal-sheet" role="dialog" aria-modal="true" aria-labelledby="modal-titulo">
        <h3 id="modal-titulo">${escapar(titulo)}</h3>
        <p>${escapar(mensagem)}</p>
        <div class="acoes">
          <button type="button" class="botao" data-acao="cancelar">Cancelar</button>
          <button type="button" class="botao ${perigo ? "perigo" : "primario"}" data-acao="confirmar">${escapar(textoConfirmar)}</button>
        </div>
      </div>
    `;

    const fechar = (confirmado) => {
      backdrop.remove();
      resolve(confirmado);
    };

    backdrop.querySelector('[data-acao="cancelar"]').addEventListener("click", () => fechar(false));
    backdrop.querySelector('[data-acao="confirmar"]').addEventListener("click", () => fechar(true));
    backdrop.addEventListener("click", (e) => {
      if (e.target === backdrop) fechar(false);
    });

    document.body.appendChild(backdrop);
    backdrop.querySelector('[data-acao="confirmar"]').focus();
  });
}

/**
 * Reduz dinamicamente a fonte de valores/textos dentro dos cards de tamanho fixo
 * quando o conteúdo for muito extenso para caber na largura do card.
 */
export function ajustarFonteCards() {
  const seletores = [
    { sel: ".card.resumo .valor", maxPx: 26, minPx: 11 },
    { sel: ".card.resumo .rotulo", maxPx: 11.5, minPx: 8.5 },
    { sel: ".card-atalho .atalho-titulo", maxPx: 14, minPx: 10 },
    { sel: ".card-atalho .atalho-desc", maxPx: 12, minPx: 9 },
    { sel: ".detalhes dd", maxPx: 14, minPx: 9.5 },
    { sel: ".detalhes dt", maxPx: 12, minPx: 9 },
  ];

  seletores.forEach(({ sel, maxPx, minPx }) => {
    document.querySelectorAll(sel).forEach((el) => {
      if (el.querySelector(".status")) return;

      el.style.fontSize = `${maxPx}px`;
      let tamanho = maxPx;
      while (el.scrollWidth > el.clientWidth && tamanho > minPx) {
        tamanho -= 0.5;
        el.style.fontSize = `${tamanho}px`;
      }
    });
  });
}

window.addEventListener("resize", () => requestAnimationFrame(ajustarFonteCards));

/**
 * Gera e baixa um arquivo CSV UTF-8 com BOM (compatível com Excel em PT-BR).
 */
export function exportarCsv(nomeArquivo, cabecalhos, linhas) {
  const escaparCelula = (v) => {
    const texto = String(v ?? "").replaceAll('"', '""');
    return /[;"\n\r]/.test(texto) ? `"${texto}"` : texto;
  };

  const conteudo = [
    cabecalhos.map(escaparCelula).join(";"),
    ...linhas.map((linha) => linha.map(escaparCelula).join(";")),
  ].join("\r\n");

  const blob = new Blob(["\uFEFF" + conteudo], { type: "text/csv;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = nomeArquivo;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}

