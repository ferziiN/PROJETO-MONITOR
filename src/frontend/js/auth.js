import { api } from "./api.js?v=10";

const CHAVE_SESSAO = "monitor.sessao";

/**
 * Matriz de UI para exibir/ocultar controles conforme o perfil autenticado.
 * A autorização efetiva é validada no back-end via JWT + [Authorize(Roles = "Admin")].
 */
export const PERMISSOES_POR_PERFIL = {
  Admin: {
    rotulo: "ADMIN",
    descricao: "Acesso total a todas as telas, configurações e cadastros",
    telas: ["*"],
    acoes: ["*"],
  },
  Usuario: {
    rotulo: "USUÁRIO",
    descricao: "Acesso de visualização e acompanhamento (operações de escrita restritas ao Admin)",
    telas: ["dashboard", "servicos", "alertas", "servico-detalhe"],
    acoes: ["verificar-agora"],
  },
};

export function obterSessao() {
  try {
    const raw = localStorage.getItem(CHAVE_SESSAO);
    if (!raw) return null;

    const sessao = JSON.parse(raw);
    if (!sessao?.token) return null;

    // Verifica expiração local do JWT antes de usar a sessão
    if (sessao.expiraEm && new Date(sessao.expiraEm).getTime() <= Date.now()) {
      localStorage.removeItem(CHAVE_SESSAO);
      return null;
    }

    return sessao;
  } catch {
    return null;
  }
}

export function salvarSessao(dados) {
  localStorage.setItem(CHAVE_SESSAO, JSON.stringify(dados));
}

export function encerrarSessao() {
  localStorage.removeItem(CHAVE_SESSAO);
  window.location.href = "login.html";
}

export function ehAdmin(sessao = obterSessao()) {
  return sessao?.perfil === "Admin";
}

export function podeAcessarTela(idTela, sessao = obterSessao()) {
  if (!sessao) return false;
  if (sessao.perfil === "Admin") return true;
  const regras = PERMISSOES_POR_PERFIL[sessao.perfil] ?? PERMISSOES_POR_PERFIL.Usuario;
  return regras.telas.includes("*") || regras.telas.includes(idTela);
}

export function podeExecutarAcao(idAcao, sessao = obterSessao()) {
  if (!sessao) return false;
  if (sessao.perfil === "Admin") return true;
  const regras = PERMISSOES_POR_PERFIL[sessao.perfil] ?? PERMISSOES_POR_PERFIL.Usuario;
  return regras.acoes.includes("*") || regras.acoes.includes(idAcao);
}

/**
 * Garante que o usuário possui sessão válida e autorização para a tela atual.
 */
export function exigirAutenticacao(idTela) {
  const sessao = obterSessao();
  if (!sessao) {
    window.location.replace("login.html");
    return null;
  }

  if (idTela && !podeAcessarTela(idTela, sessao)) {
    window.location.replace("dashboard.html?acessoNegado=1");
    return null;
  }

  return sessao;
}

/**
 * Autentica exclusivamente contra `POST /api/auth/login` na API (sem fallback offline).
 */
export async function realizarLogin(login, senha) {
  const resposta = await api.login({ login: login.trim().toLowerCase(), senha });
  salvarSessao(resposta);
  return resposta;
}
