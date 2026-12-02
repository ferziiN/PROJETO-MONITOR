import { CONFIG } from "./config.js?v=10";

const CHAVE_SESSAO = "monitor.sessao";

/**
 * Erro lançado quando a API responde com status de erro.
 * `detalhes` contém o ProblemDetails retornado (title, detail, errors...).
 */
export class ErroApi extends Error {
  constructor(status, detalhes) {
    super(detalhes?.detail || detalhes?.title || `Erro HTTP ${status}`);
    this.status = status;
    this.detalhes = detalhes;
    /** Erros de validação por campo: { Nome: ["..."], Endereco: ["..."] } */
    this.errosCampos = detalhes?.errors ?? {};
  }
}

function obterTokenAtual() {
  try {
    const raw = localStorage.getItem(CHAVE_SESSAO);
    return raw ? JSON.parse(raw)?.token ?? null : null;
  } catch {
    return null;
  }
}

async function requisitar(caminho, { metodo = "GET", corpo, autenticado = true } = {}) {
  const headers = {};
  if (corpo) headers["Content-Type"] = "application/json";

  if (autenticado) {
    const token = obterTokenAtual();
    if (token) headers.Authorization = `Bearer ${token}`;
  }

  let resposta;
  try {
    resposta = await fetch(`${CONFIG.API_URL}${caminho}`, {
      method: metodo,
      headers: Object.keys(headers).length > 0 ? headers : undefined,
      body: corpo ? JSON.stringify(corpo) : undefined,
    });
  } catch {
    throw new ErroApi(0, { title: "Não foi possível conectar à API. Ela está em execução?" });
  }

  // Sessão expirada ou token inválido: limpa o armazenamento e redireciona ao login.
  if (resposta.status === 401 && autenticado) {
    localStorage.removeItem(CHAVE_SESSAO);
    if (!window.location.pathname.endsWith("/login.html")) {
      window.location.replace("login.html?sessaoExpirada=1");
    }
    throw new ErroApi(401, { title: "Sessão expirada. Faça login novamente." });
  }

  if (resposta.status === 403) {
    throw new ErroApi(403, {
      title: "Acesso negado",
      detail: "Seu perfil não possui permissão para executar esta operação (requer perfil ADMIN).",
    });
  }

  if (resposta.status === 429) {
    throw new ErroApi(429, {
      title: "Muitas tentativas",
      detail: "Aguarde um minuto antes de tentar fazer login novamente.",
    });
  }

  if (resposta.status === 204) return null;

  const texto = await resposta.text();
  let dados = null;
  try {
    dados = texto ? JSON.parse(texto) : null;
  } catch {
    dados = { title: texto };
  }

  if (!resposta.ok) throw new ErroApi(resposta.status, dados);
  return dados;
}

/** Cliente da API REST do Monitor (envia JWT automaticamente via Authorization: Bearer). */
export const api = {
  login: (credenciais) => requisitar("/api/auth/login", { metodo: "POST", corpo: credenciais, autenticado: false }),
  me: () => requisitar("/api/auth/me"),
  dashboard: () => requisitar("/api/dashboard"),

  listarServicos: () => requisitar("/api/servicos"),
  obterServico: (id) => requisitar(`/api/servicos/${id}`),
  criarServico: (dados) => requisitar("/api/servicos", { metodo: "POST", corpo: dados }),
  atualizarServico: (id, dados) => requisitar(`/api/servicos/${id}`, { metodo: "PUT", corpo: dados }),
  alterarMonitoramento: (id, ativo) =>
    requisitar(`/api/servicos/${id}/ativo`, { metodo: "PATCH", corpo: { ativo } }),
  removerServico: (id) => requisitar(`/api/servicos/${id}`, { metodo: "DELETE" }),

  statusServico: (id) => requisitar(`/api/servicos/${id}/status`),
  verificacoes: (id, limite = 50) => requisitar(`/api/servicos/${id}/verificacoes?limite=${limite}`),
  metricas: (id, periodo = "24h") => requisitar(`/api/servicos/${id}/metricas?periodo=${periodo}`),
  telemetria: (id, limite = 40) => requisitar(`/api/servicos/${id}/telemetria?limite=${limite}`),
  agenteToken: (id) => requisitar(`/api/servicos/${id}/agente-token`),
  rotacionarAgenteToken: (id) => requisitar(`/api/servicos/${id}/agente-token/rotacionar`, { metodo: "POST" }),
  verificarAgora: (id) => requisitar(`/api/servicos/${id}/verificar`, { metodo: "POST" }),

  listarAlertas: (params = "") => requisitar(`/api/alertas${params}`),
  reconhecerAlerta: (id) => requisitar(`/api/alertas/${id}/reconhecer`, { metodo: "PATCH" }),
  reconhecerTodosAlertas: (servicoId) =>
    requisitar(`/api/alertas/reconhecer-todos${servicoId ? `?servicoId=${servicoId}` : ""}`, { metodo: "POST" }),
  excluirAlerta: (id) => requisitar(`/api/alertas/${id}`, { metodo: "DELETE" }),
  limparAlertas: (servicoId) =>
    requisitar(`/api/alertas${servicoId ? `?servicoId=${servicoId}` : ""}`, { metodo: "DELETE" }),

  listarAuditoria: (params = "") => requisitar(`/api/auditoria${params}`),

  listarUsuarios: () => requisitar("/api/usuarios"),
  criarUsuario: (dados) => requisitar("/api/usuarios", { metodo: "POST", corpo: dados }),
  alterarAtivoUsuario: (id, ativo) =>
    requisitar(`/api/usuarios/${id}/ativo`, { metodo: "PATCH", corpo: { ativo } }),
  alterarPerfilUsuario: (id, perfil) =>
    requisitar(`/api/usuarios/${id}/perfil`, { metodo: "PATCH", corpo: { perfil } }),
  redefinirSenhaUsuario: (id, novaSenha) =>
    requisitar(`/api/usuarios/${id}/senha`, { metodo: "PATCH", corpo: { novaSenha } }),
};
