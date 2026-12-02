import { api } from "./api.js?v=10";
import { inicializarLayout } from "./layout.js?v=10";
import {
  ajustarFonteCards, escapar, esconderMensagem, exibirToast,
  exportarCsv, formatarDataHora, mostrarMensagem,
} from "./utils.js?v=10";

inicializarLayout({ telaAtiva: "auditoria" });

const ROTULOS_CATEGORIA = {
  Alertas: "Alertas",
  Servicos: "Serviços",
  Usuarios: "Usuários",
  Agente: "Agente",
  Autenticacao: "Autenticação",
};

const ROTULOS_ACAO = {
  ALERTA_EXCLUIDO: "Alerta excluído",
  ALERTAS_LIMPOS: "Alertas limpos",
  ALERTA_RECONHECIDO: "Alerta reconhecido",
  ALERTAS_RECONHECIDOS: "Alertas reconhecidos",
  SERVICO_CRIADO: "Serviço cadastrado",
  SERVICO_ATUALIZADO: "Serviço atualizado",
  SERVICO_MONITORAMENTO_ALTERADO: "Monitoramento alterado",
  SERVICO_EXCLUIDO: "Serviço excluído",
  AGENTE_TOKEN_ROTACIONADO: "Token rotacionado",
  USUARIO_CRIADO: "Usuário criado",
  USUARIO_ATIVO_ALTERADO: "Status de conta alterado",
  USUARIO_PERFIL_ALTERADO: "Perfil alterado",
  USUARIO_SENHA_REDEFINIDA: "Senha redefinida",
  LOGIN_REALIZADO: "Login realizado",
};

const el = {
  mensagem: document.getElementById("mensagem"),
  total: document.getElementById("aud-total"),
  alertas: document.getElementById("aud-alertas"),
  servicos: document.getElementById("aud-servicos"),
  hoje: document.getElementById("aud-hoje"),
  filtroBusca: document.getElementById("filtro-auditoria-busca"),
  filtroCategoria: document.getElementById("filtro-auditoria-categoria"),
  tabela: document.getElementById("tabela-auditoria"),
  btnAtualizar: document.getElementById("btn-atualizar-auditoria"),
  btnExportar: document.getElementById("btn-exportar-auditoria"),
};

let registrosAtuais = [];
let debounceTimer = null;

function classeAcao(acao = "") {
  if (acao.includes("EXCLUIDO") || acao.includes("LIMPOS")) return "offline";
  if (acao.includes("CRIADO") || acao.includes("LOGIN")) return "online";
  if (acao.includes("ALTERADO") || acao.includes("ROTACIONADO") || acao.includes("REDEFINIDA")) return "atencao";
  return "desconhecido";
}

function renderizarTabela(registros) {
  registrosAtuais = registros;

  if (!registros || registros.length === 0) {
    el.tabela.innerHTML = '<tr><td colspan="6" class="vazio">Nenhum registro de auditoria encontrado.</td></tr>';
    return;
  }

  el.tabela.innerHTML = registros.map((r) => `
    <tr>
      <td class="suave">${formatarDataHora(r.criadoEm)}</td>
      <td>
        <strong>${escapar(r.usuarioNome)}</strong><br>
        <span class="mono suave">@${escapar(r.usuarioLogin)}</span>
      </td>
      <td><span class="badge-categoria">${escapar(ROTULOS_CATEGORIA[r.categoria] ?? r.categoria)}</span></td>
      <td><span class="status ${classeAcao(r.acao)}">${escapar(ROTULOS_ACAO[r.acao] ?? r.acao)}</span></td>
      <td>${escapar(r.entidadeNome ?? "--")}</td>
      <td class="celula-detalhes">${escapar(r.detalhes)}</td>
    </tr>`).join("");
}

async function carregar() {
  try {
    const params = new URLSearchParams();
    const categoria = el.filtroCategoria.value;
    const busca = el.filtroBusca.value.trim();
    if (categoria) params.set("categoria", categoria);
    if (busca) params.set("busca", busca);
    params.set("limite", "200");

    const dados = await api.listarAuditoria(`?${params.toString()}`);
    esconderMensagem(el.mensagem);

    el.total.textContent = dados.totalRegistros ?? 0;
    el.alertas.textContent = dados.alertasExcluidos ?? 0;
    el.servicos.textContent = dados.servicosCadastrados ?? 0;
    el.hoje.textContent = dados.eventosHoje ?? 0;

    renderizarTabela(dados.registros ?? []);
    requestAnimationFrame(ajustarFonteCards);
  } catch (erro) {
    mostrarMensagem(el.mensagem, erro.message);
  }
}

el.btnAtualizar.addEventListener("click", async () => {
  el.btnAtualizar.disabled = true;
  el.btnAtualizar.textContent = "ATUALIZANDO...";
  await carregar();
  el.btnAtualizar.disabled = false;
  el.btnAtualizar.textContent = "ATUALIZAR";
});

el.btnExportar.addEventListener("click", () => {
  if (!registrosAtuais || registrosAtuais.length === 0) {
    exibirToast("Não há registros de auditoria para exportar.", "erro");
    return;
  }

  exportarCsv(
    `monitor-auditoria-${new Date().toISOString().slice(0, 10)}.csv`,
    ["Data/Hora", "Usuario", "Login", "Categoria", "Acao", "Alvo", "Detalhes", "IP"],
    registrosAtuais.map((r) => [
      formatarDataHora(r.criadoEm),
      r.usuarioNome,
      r.usuarioLogin,
      ROTULOS_CATEGORIA[r.categoria] ?? r.categoria,
      ROTULOS_ACAO[r.acao] ?? r.acao,
      r.entidadeNome ?? "",
      r.detalhes,
      r.ipOrigem ?? "",
    ]),
  );
  exibirToast(`Auditoria exportada (${registrosAtuais.length} registros).`);
});

el.filtroCategoria.addEventListener("change", carregar);
el.filtroBusca.addEventListener("input", () => {
  clearTimeout(debounceTimer);
  debounceTimer = setTimeout(carregar, 250);
});

carregar();
