import { api } from "./api.js?v=9";
import { podeExecutarAcao } from "./auth.js?v=9";
import { CONFIG } from "./config.js?v=9";
import { inicializarLayout } from "./layout.js?v=9";
import {
  ajustarFonteCards, badgeStatus, confirmarModal, escapar, esconderMensagem,
  exibirToast, exportarCsv, formatarDataHora, formatarIntervalo, formatarMs,
  mostrarMensagem, obterParametroUrl, tempoRelativo,
} from "./utils.js?v=9";

const sessao = inicializarLayout({ telaAtiva: "servico-detalhe", abaAtiva: "dashboard" });
const id = obterParametroUrl("id");

const el = {
  mensagem: document.getElementById("mensagem"),
  nome: document.getElementById("nome"),
  url: document.getElementById("url"),
  statusAtual: document.getElementById("status-atual"),
  ultimaResposta: document.getElementById("ultima-resposta"),
  rotuloDisponibilidade: document.getElementById("rotulo-disponibilidade"),
  disponibilidade: document.getElementById("disponibilidade"),
  rotuloTempoMedio: document.getElementById("rotulo-tempo-medio"),
  tempoMedio: document.getElementById("tempo-medio"),
  graficoLatencia: document.getElementById("grafico-latencia"),
  barraUptime: document.getElementById("barra-uptime"),
  resumoGrafico: document.getElementById("resumo-grafico"),
  seletorPeriodo: document.getElementById("seletor-periodo"),
  detalhes: document.getElementById("detalhes"),
  historico: document.getElementById("tabela-historico"),
  btnVerificar: document.getElementById("btn-verificar"),
  btnAtivo: document.getElementById("btn-ativo"),
  btnEditar: document.getElementById("btn-editar"),
  btnExcluir: document.getElementById("btn-excluir"),
  telemetriaMeta: document.getElementById("telemetria-meta"),
  badgeAgente: document.getElementById("badge-agente"),
  metricaCpu: document.getElementById("metrica-cpu"),
  barraCpu: document.getElementById("barra-cpu"),
  detalheCpu: document.getElementById("detalhe-cpu"),
  metricaGpu: document.getElementById("metrica-gpu"),
  barraGpu: document.getElementById("barra-gpu"),
  detalheGpu: document.getElementById("detalhe-gpu"),
  metricaRam: document.getElementById("metrica-ram"),
  barraRam: document.getElementById("barra-ram"),
  detalheRam: document.getElementById("detalhe-ram"),
  metricaDisco: document.getElementById("metrica-disco"),
  barraDisco: document.getElementById("barra-disco"),
  detalheDisco: document.getElementById("detalhe-disco"),
  boxAgenteAdmin: document.getElementById("box-agente-admin"),
  agenteTokenValor: document.getElementById("agente-token-valor"),
  agenteComandoPreview: document.getElementById("agente-comando-preview"),
  btnBaixarAgenteJson: document.getElementById("btn-baixar-agente-json"),
  btnCopiarLinux: document.getElementById("btn-copiar-linux"),
  btnCopiarWindows: document.getElementById("btn-copiar-windows"),
  btnRotacionarToken: document.getElementById("btn-rotacionar-token"),
  btnExportarVerificacoes: document.getElementById("btn-exportar-verificacoes-csv"),
  btnExportarTelemetria: document.getElementById("btn-exportar-telemetria-csv"),
};

let servicoAtual = null;
let periodoAtual = "24h";
let agenteTokenAtual = null;

function renderizarServico(s) {
  servicoAtual = s;
  document.title = `${s.nome} · Monitor`;
  el.nome.textContent = s.nome;
  el.url.textContent = s.url;
  el.statusAtual.innerHTML = s.ativo ? badgeStatus(s.statusAtual) : '<span class="suave">Pausado</span>';
  el.ultimaResposta.textContent = formatarMs(s.ultimoTempoRespostaMs);
  el.btnAtivo.textContent = s.ativo ? "Pausar" : "Retomar";
  el.btnEditar.href = `servico-form.html?id=${s.id}`;

  const itens = [
    ["Protocolo", s.tipo.toUpperCase()],
    ["Endereço", s.endereco],
    ["Porta", s.porta ?? "Padrão"],
    ["Endpoint", s.endpoint],
    ["Intervalo", formatarIntervalo(s.intervaloSegundos)],
    ["Monitoramento", s.ativo ? "Ativo" : "Pausado"],
    ["Última verificação", tempoRelativo(s.ultimaVerificacaoEm)],
    ["Próxima verificação", s.proximaVerificacaoEm ? formatarDataHora(s.proximaVerificacaoEm) : "--"],
    ["Cadastrado em", formatarDataHora(s.criadoEm)],
  ];
  el.detalhes.innerHTML = itens
    .map(([rotulo, valor]) => `<div><dt>${rotulo}</dt><dd>${escapar(valor)}</dd></div>`)
    .join("");
}

function renderizarMetricas(m) {
  el.rotuloDisponibilidade.textContent = `Disponibilidade (${periodoAtual})`;
  el.rotuloTempoMedio.textContent = `Resposta média (${periodoAtual})`;
  el.disponibilidade.textContent = m.disponibilidadePercentual == null ? "--" : `${m.disponibilidadePercentual}%`;
  el.tempoMedio.textContent = m.tempoMedioRespostaMs == null ? "--" : `${Math.round(m.tempoMedioRespostaMs)} ms`;

  const faixa = m.tempoMinimoRespostaMs != null && m.tempoMaximoRespostaMs != null
    ? ` · Mín: ${m.tempoMinimoRespostaMs} ms / Máx: ${m.tempoMaximoRespostaMs} ms (${m.totalVerificacoes} checagens em ${periodoAtual})`
    : ` (${m.totalVerificacoes} checagens em ${periodoAtual})`;
  el.resumoGrafico.textContent = `Últimas verificações${faixa}`;
}

function renderizarGrafico(verificacoes) {
  const cronologico = [...verificacoes].reverse();

  if (cronologico.length === 0) {
    el.barraUptime.innerHTML = "";
    el.graficoLatencia.innerHTML = '<div class="vazio">Sem dados suficientes para exibir o gráfico.</div>';
    return;
  }

  el.barraUptime.innerHTML = cronologico.map((v) => {
    const classe = (v.status || "Desconhecido").toLowerCase();
    const titulo = `${formatarDataHora(v.verificadoEm)} — ${v.status} (${formatarMs(v.tempoRespostaMs)})`;
    return `<div class="bloco ${classe}" title="${escapar(titulo)}"></div>`;
  }).join("");

  const comTempo = cronologico.filter((v) => v.tempoRespostaMs != null);
  if (comTempo.length === 0) {
    el.graficoLatencia.innerHTML = '<div class="vazio">Nenhuma resposta com tempo registrado nas últimas verificações.</div>';
    return;
  }

  const largura = 760;
  const altura = 150;
  const maxMs = Math.max(...comTempo.map((v) => v.tempoRespostaMs), 50);

  const pontos = cronologico.map((v, idx) => {
    const x = cronologico.length === 1 ? largura / 2 : (idx / (cronologico.length - 1)) * largura;
    const ms = v.tempoRespostaMs ?? maxMs;
    const y = altura - Math.min(1, ms / maxMs) * (altura - 24) - 10;
    return { x: Math.round(x * 10) / 10, y: Math.round(y * 10) / 10, v };
  });

  const polyline = pontos.map((p) => `${p.x},${p.y}`).join(" ");
  const area = `0,${altura} ${polyline} ${largura},${altura}`;

  const circulos = pontos.map((p) => {
    const cor = p.v.status === "Offline" ? "#ff453a" : p.v.status === "Atencao" ? "#ffd60a" : "#0a84ff";
    const dica = `${formatarDataHora(p.v.verificadoEm)}: ${p.v.status} (${formatarMs(p.v.tempoRespostaMs)})`;
    return `<circle cx="${p.x}" cy="${p.y}" r="3.8" fill="${cor}"><title>${escapar(dica)}</title></circle>`;
  }).join("");

  el.graficoLatencia.innerHTML = `
    <svg class="grafico-svg" viewBox="0 0 ${largura} ${altura}" preserveAspectRatio="none">
      <defs>
        <linearGradient id="gradLatencia" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stop-color="#0a84ff" stop-opacity="0.35"/>
          <stop offset="100%" stop-color="#0a84ff" stop-opacity="0.0"/>
        </linearGradient>
      </defs>
      <line x1="0" y1="14" x2="${largura}" y2="14" stroke="rgba(255,255,255,0.1)" stroke-dasharray="4 4"/>
      <text x="4" y="11" fill="#8e9bae" font-size="10">${maxMs} ms</text>
      <polygon points="${area}" fill="url(#gradLatencia)"/>
      <polyline fill="none" stroke="#0a84ff" stroke-width="2" points="${polyline}"/>
      ${circulos}
    </svg>`;
}

function renderizarHistorico(verificacoes) {
  if (verificacoes.length === 0) {
    el.historico.innerHTML = '<tr><td colspan="5" class="vazio">Nenhuma verificação registrada ainda.</td></tr>';
    return;
  }
  el.historico.innerHTML = verificacoes.map((v) => `
    <tr>
      <td>${formatarDataHora(v.verificadoEm)}</td>
      <td>${badgeStatus(v.status)}</td>
      <td class="mono">${formatarMs(v.tempoRespostaMs)}</td>
      <td class="mono">${v.codigoHttp ?? "--"}</td>
      <td class="suave">${escapar(v.mensagemErro ?? "")}</td>
    </tr>`).join("");
}

function classeMedidor(pct) {
  if (pct >= 90) return "critico";
  if (pct >= 75) return "atencao";
  return "";
}

function renderizarTelemetria(t) {
  if (!t || !t.ultimaLeitura) {
    el.badgeAgente.className = "status desconhecido";
    el.badgeAgente.textContent = "Sem agente";
    el.telemetriaMeta.textContent = "Nenhuma leitura de CPU/RAM/Disco recebida ainda. Execute o Mini-Agente na VM.";
    return;
  }

  const m = t.ultimaLeitura;
  el.badgeAgente.className = `status ${t.agenteAtivo ? "online" : "atencao"}`;
  el.badgeAgente.textContent = t.agenteAtivo ? "Agente ativo" : "Sem envio recente";

  const infoHost = [m.hostname, m.sistemaOperacional].filter(Boolean).join(" · ");
  el.telemetriaMeta.textContent =
    `${infoHost ? `${infoHost} · ` : ""}Última leitura ${tempoRelativo(m.coletadoEm)} (${formatarDataHora(m.coletadoEm)})`;

  el.metricaCpu.textContent = `${m.cpuPercentual}%`;
  el.barraCpu.style.width = `${Math.min(100, m.cpuPercentual)}%`;
  el.barraCpu.className = `preenchimento ${classeMedidor(m.cpuPercentual)}`;
  el.detalheCpu.textContent = m.cpuPercentual >= 90 ? "Uso crítico de processador" : "Carga normal do processador";

  if (m.gpuPercentual != null) {
    el.metricaGpu.textContent = `${m.gpuPercentual}%`;
    el.barraGpu.style.width = `${Math.min(100, m.gpuPercentual)}%`;
    el.barraGpu.className = `preenchimento ${classeMedidor(m.gpuPercentual)}`;
    el.detalheGpu.textContent = m.gpuNome || "Placa de vídeo ativa";
  } else {
    el.metricaGpu.textContent = "N/D";
    el.barraGpu.style.width = "0%";
    el.barraGpu.className = "preenchimento";
    el.detalheGpu.textContent = m.gpuNome || "Use Monitor.Agent.exe para GPU";
  }

  el.metricaRam.textContent = `${m.ramPercentual}%`;
  el.barraRam.style.width = `${Math.min(100, m.ramPercentual)}%`;
  el.barraRam.className = `preenchimento ${classeMedidor(m.ramPercentual)}`;
  el.detalheRam.textContent = m.ramUsadaMb != null && m.ramTotalMb != null
    ? `${Math.round(m.ramUsadaMb)} MB / ${Math.round(m.ramTotalMb)} MB`
    : "Memória em uso";

  el.metricaDisco.textContent = `${m.discoPercentual}%`;
  el.barraDisco.style.width = `${Math.min(100, m.discoPercentual)}%`;
  el.barraDisco.className = `preenchimento ${classeMedidor(m.discoPercentual)}`;
  el.detalheDisco.textContent = m.discoUsadoGb != null && m.discoTotalGb != null
    ? `${m.discoUsadoGb} GB / ${m.discoTotalGb} GB`
    : "Espaço ocupado";
}

function atualizarPainelAgente(token) {
  agenteTokenAtual = token;
  el.boxAgenteAdmin.classList.remove("oculto");
  el.agenteTokenValor.textContent = token;
  const origem = CONFIG.API_URL || window.location.origin;
  el.agenteComandoPreview.textContent =
    `MONITOR_API="${origem}" MONITOR_TOKEN="${token}" ./infra/scripts/agente-monitor.sh`;
}

async function carregarTokenAgenteSeAdmin() {
  if (!podeExecutarAcao("editar-servico", sessao) || agenteTokenAtual) return;
  try {
    const resp = await api.agenteToken(id);
    atualizarPainelAgente(resp.agenteToken);
  } catch {
    // Ignora silenciosamente caso o perfil não seja Admin
  }
}

async function carregar() {
  try {
    const [servico, metricas, verificacoes, telemetria] = await Promise.all([
      api.obterServico(id),
      api.metricas(id, periodoAtual),
      api.verificacoes(id, 40),
      api.telemetria(id, 40),
    ]);
    esconderMensagem(el.mensagem);
    renderizarServico(servico);
    renderizarMetricas(metricas);
    renderizarGrafico(verificacoes);
    renderizarTelemetria(telemetria);
    renderizarHistorico(verificacoes);
    carregarTokenAgenteSeAdmin();
    requestAnimationFrame(ajustarFonteCards);
  } catch (erro) {
    mostrarMensagem(el.mensagem, erro.message);
  }
}

async function executarAcao(botao, acao) {
  botao.disabled = true;
  try {
    const msgSucesso = await acao();
    await carregar();
    if (typeof msgSucesso === "string") exibirToast(msgSucesso, "sucesso");
  } catch (erro) {
    mostrarMensagem(el.mensagem, erro.message);
  } finally {
    botao.disabled = false;
  }
}

el.seletorPeriodo.querySelectorAll("[data-periodo]").forEach((btn) => {
  btn.addEventListener("click", () => {
    periodoAtual = btn.dataset.periodo;
    el.seletorPeriodo.querySelectorAll("[data-periodo]").forEach((b) => b.classList.remove("ativo"));
    btn.classList.add("ativo");
    carregar();
  });
});

el.btnVerificar.addEventListener("click", () =>
  executarAcao(el.btnVerificar, async () => {
    const v = await api.verificarAgora(id);
    return `Verificação concluída: ${v.status} (${formatarMs(v.tempoRespostaMs)})`;
  }));

el.btnAtivo.addEventListener("click", () =>
  executarAcao(el.btnAtivo, async () => {
    const novoEstado = !servicoAtual?.ativo;
    await api.alterarMonitoramento(id, novoEstado);
    return novoEstado ? "Monitoramento retomado." : "Monitoramento pausado.";
  }));

el.btnExcluir.addEventListener("click", async () => {
  const confirmado = await confirmarModal({
    titulo: "Excluir serviço",
    mensagem: `Deseja excluir "${servicoAtual?.nome}" e todo o seu histórico de verificações?`,
    textoConfirmar: "Excluir permanentemente",
    perigo: true,
  });
  if (!confirmado) return;

  try {
    await api.removerServico(id);
    window.location.href = "dashboard.html";
  } catch (erro) {
    mostrarMensagem(el.mensagem, erro.message);
  }
});

el.btnBaixarAgenteJson.addEventListener("click", () => {
  if (!agenteTokenAtual) return;
  const origem = CONFIG.API_URL || window.location.origin;
  const json = JSON.stringify({
    ApiUrl: origem,
    Token: agenteTokenAtual,
    IntervaloSegundos: Math.min(30, servicoAtual?.intervaloSegundos ?? 10),
  }, null, 2);
  const blob = new Blob([json], { type: "application/json;charset=utf-8;" });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = "agente.json";
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
  exibirToast("agente.json baixado! Coloque na mesma pasta do Monitor.Agent.exe.");
});

el.btnCopiarLinux.addEventListener("click", async () => {
  if (!agenteTokenAtual) return;
  const origem = CONFIG.API_URL || window.location.origin;
  const cmd = `MONITOR_API="${origem}" MONITOR_TOKEN="${agenteTokenAtual}" ./infra/scripts/agente-monitor.sh`;
  await navigator.clipboard.writeText(cmd);
  exibirToast("Comando Linux copiado para a área de transferência!");
});

el.btnCopiarWindows.addEventListener("click", async () => {
  if (!agenteTokenAtual) return;
  const origem = CONFIG.API_URL || window.location.origin;
  const cmd = `.\\infra\\scripts\\agente-monitor.ps1 -ApiUrl "${origem}" -Token "${agenteTokenAtual}"`;
  await navigator.clipboard.writeText(cmd);
  exibirToast("Comando PowerShell copiado para a área de transferência!");
});

el.btnRotacionarToken.addEventListener("click", async () => {
  const confirmado = await confirmarModal({
    titulo: "Rotacionar token do agente",
    mensagem: "O token atual deixará de funcionar imediatamente na VM. Deseja gerar um novo?",
    textoConfirmar: "Gerar novo token",
    perigo: true,
  });
  if (!confirmado) return;
  const resp = await api.rotacionarAgenteToken(id);
  atualizarPainelAgente(resp.agenteToken);
  exibirToast("Novo token do agente gerado com sucesso!");
});

el.btnExportarVerificacoes.addEventListener("click", async () => {
  el.btnExportarVerificacoes.disabled = true;
  try {
    const lista = await api.verificacoes(id, 1000);
    if (!lista || lista.length === 0) {
      exibirToast("Não há verificações para exportar.", "erro");
      return;
    }
    const slug = (servicoAtual?.nome ?? `servico-${id}`).toLowerCase().replace(/[^a-z0-9]+/g, "-");
    exportarCsv(
      `monitor-verificacoes-${slug}.csv`,
      ["Data/Hora", "Status", "TempoRespostaMs", "CodigoHttp", "MensagemErro"],
      lista.map((v) => [
        formatarDataHora(v.verificadoEm),
        v.status,
        v.tempoRespostaMs ?? "",
        v.codigoHttp ?? "",
        v.mensagemErro ?? "",
      ]),
    );
    exibirToast(`Relatório exportado (${lista.length} verificações).`);
  } catch (erro) {
    exibirToast(erro.message, "erro");
  } finally {
    el.btnExportarVerificacoes.disabled = false;
  }
});

el.btnExportarTelemetria.addEventListener("click", async () => {
  el.btnExportarTelemetria.disabled = true;
  try {
    const resp = await api.telemetria(id, 200);
    const lista = resp?.historico ?? [];
    if (lista.length === 0) {
      exibirToast("Não há leituras de hardware para exportar.", "erro");
      return;
    }
    const slug = (servicoAtual?.nome ?? `servico-${id}`).toLowerCase().replace(/[^a-z0-9]+/g, "-");
    exportarCsv(
      `monitor-hardware-${slug}.csv`,
      ["ColetadoEm", "Hostname", "SistemaOperacional", "Cpu%", "Gpu%", "GpuNome", "Ram%", "RamUsadaMB", "RamTotalMB", "Disco%", "DiscoUsadoGB", "DiscoTotalGB"],
      lista.map((m) => [
        formatarDataHora(m.coletadoEm),
        m.hostname ?? "",
        m.sistemaOperacional ?? "",
        m.cpuPercentual,
        m.gpuPercentual ?? "",
        m.gpuNome ?? "",
        m.ramPercentual,
        m.ramUsadaMb ?? "",
        m.ramTotalMb ?? "",
        m.discoPercentual,
        m.discoUsadoGb ?? "",
        m.discoTotalGb ?? "",
      ]),
    );
    exibirToast(`Relatório de hardware exportado (${lista.length} leituras).`);
  } catch (erro) {
    exibirToast(erro.message, "erro");
  } finally {
    el.btnExportarTelemetria.disabled = false;
  }
});

if (!podeExecutarAcao("editar-servico", sessao)) {
  el.btnAtivo.classList.add("oculto");
  el.btnEditar.classList.add("oculto");
  el.btnExcluir.classList.add("oculto");
}

if (!id) {
  mostrarMensagem(el.mensagem, "Serviço não informado. Volte ao dashboard e escolha um serviço.");
} else {
  carregar();
  setInterval(carregar, CONFIG.INTERVALO_ATUALIZACAO_MS);
}
