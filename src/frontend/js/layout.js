import {
  ehAdmin, encerrarSessao, exigirAutenticacao,
  PERMISSOES_POR_PERFIL, podeAcessarTela,
} from "./auth.js?v=10";
import { escapar, exibirToast } from "./utils.js?v=10";

/** Ícones vetoriais minimalistas monocromáticos. */
const ICONES = {
  home: `<svg class="icone-svg" viewBox="0 0 24 24" aria-hidden="true"><path d="M4 10.5 12 4l8 6.5V20H4z"/><path d="M9.5 20v-6h5v6"/></svg>`,
  plus: `<svg class="icone-svg" viewBox="0 0 24 24" aria-hidden="true"><path d="M12 5v14M5 12h14"/></svg>`,
  users: `<svg class="icone-svg" viewBox="0 0 24 24" aria-hidden="true"><circle cx="9" cy="8" r="3.5"/><path d="M3 19a6 6 0 0 1 12 0"/><circle cx="17" cy="9" r="2.5"/><path d="M16 19a5 5 0 0 1 5-4.5"/></svg>`,
  audit: `<svg class="icone-svg" viewBox="0 0 24 24" aria-hidden="true"><rect x="4" y="3" width="16" height="18" rx="2"/><path d="M8 8h8M8 12h8M8 16h5"/></svg>`,
  docs: `<svg class="icone-svg" viewBox="0 0 24 24" aria-hidden="true"><path d="M8 7 3 12l5 5M16 7l5 5-5 5M13.5 5l-3 14"/></svg>`,
  lock: `<svg class="icone-svg pequeno" viewBox="0 0 24 24" aria-hidden="true"><rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/></svg>`,
  logout: `<svg class="icone-svg" viewBox="0 0 24 24" aria-hidden="true"><path d="M10 4H5v16h5"/><path d="M14 8l4 4-4 4"/><path d="M18 12H9"/></svg>`,
};

/**
 * Injeta a Sidebar lateral retrátil com identidade visual Monitor no desktop
 * e barra inferior no mobile.
 */
export function inicializarLayout({ telaAtiva, abaAtiva = telaAtiva }) {
  const sessao = exigirAutenticacao(telaAtiva);
  if (!sessao) return null;

  const containerSidebar = document.getElementById("sidebar-app");
  if (!containerSidebar) return sessao;

  const admin = ehAdmin(sessao);
  const infoPerfil = PERMISSOES_POR_PERFIL[sessao.perfil] ?? PERMISSOES_POR_PERFIL.Usuario;
  const iniciais = obterIniciais(sessao.nome);
  const podeCadastrar = podeAcessarTela("servico-form", sessao);

  const itensMenu = [
    {
      id: "dashboard",
      icone: ICONES.home,
      rotulo: "Dashboard",
      href: "dashboard.html",
      liberado: true,
    },
    {
      id: "servico-form",
      icone: ICONES.plus,
      rotulo: "Cadastrar Serviço",
      href: podeCadastrar ? "servico-form.html" : "#",
      liberado: podeCadastrar,
      restritoAdmin: true,
    },
    {
      id: "usuarios",
      icone: ICONES.users,
      rotulo: "Usuários",
      href: admin ? "usuarios.html" : "#",
      liberado: admin,
      restritoAdmin: true,
    },
    {
      id: "auditoria",
      icone: ICONES.audit,
      rotulo: "Auditoria",
      href: admin ? "auditoria.html" : "#",
      liberado: admin,
      restritoAdmin: true,
    },
    {
      id: "api-docs",
      icone: ICONES.docs,
      rotulo: "API Docs",
      href: "/scalar",
      externo: true,
      liberado: admin,
      restritoAdmin: true,
    },
  ];

  containerSidebar.setAttribute("aria-label", "Navegação principal");
  containerSidebar.innerHTML = `
    <div class="sidebar-topo">
      <a class="marca-sidebar" href="dashboard.html" title="Monitor">
        <span class="marca-sidebar-recolhida">
          <img src="../assets/favicon.png?v=10" alt="Monitor" class="logo-sidebar-icone">
        </span>
        <span class="marca-sidebar-expandida">
          <img src="../assets/logo-principal.png?v=10" alt="Monitor - Infrastructure Monitoring Platform" class="logo-sidebar-principal">
        </span>
      </a>
    </div>

    <nav class="sidebar-nav">
      ${itensMenu.map((item) => {
        const ativo = abaAtiva === item.id ? "ativo" : "";
        const bloqueado = !item.liberado ? "bloqueado" : "";
        const alvo = item.externo ? 'target="_blank" rel="noopener"' : "";
        const tagRestrito = item.restritoAdmin && !admin
          ? `<span class="tag-permissao restrito" title="Exclusivo ADMIN">${ICONES.lock}</span>`
          : "";

        return `
          <a href="${item.liberado ? item.href : "#"}"
             class="sidebar-link ${ativo} ${bloqueado}"
             data-menu-id="${item.id}"
             data-liberado="${item.liberado}"
             title="${escapar(item.rotulo)}"
             ${ativo ? 'aria-current="page"' : ""}
             ${alvo}>
            <span class="sidebar-slot-icone">${item.icone}</span>
            <span class="sidebar-texto sidebar-colapsavel">${item.rotulo}</span>
            <span class="sidebar-colapsavel">${tagRestrito}</span>
          </a>`;
      }).join("")}
    </nav>

    <div class="sidebar-rodape">
      <div class="usuario-card" title="${escapar(sessao.nome)} (${infoPerfil.rotulo})">
        <span class="sidebar-slot-icone">
          <span class="usuario-avatar ${admin ? "admin" : "usuario"}">${escapar(iniciais)}</span>
        </span>
        <div class="usuario-info sidebar-colapsavel">
          <div class="usuario-nome">${escapar(sessao.nome)}</div>
          <span class="badge-perfil ${admin ? "admin" : "usuario"}">${infoPerfil.rotulo}</span>
        </div>
      </div>

      <button type="button" class="botao btn-logout" id="btn-logout" title="Sair da conta">
        <span class="sidebar-slot-icone">${ICONES.logout}</span>
        <span class="sidebar-colapsavel">SAIR</span>
      </button>
    </div>
  `;

  containerSidebar.querySelectorAll('.sidebar-link[data-liberado="false"]').forEach((link) => {
    link.addEventListener("click", (e) => {
      e.preventDefault();
      exibirToast("Acesso restrito ao perfil ADMIN.", "erro");
    });
  });

  document.getElementById("btn-logout")?.addEventListener("click", encerrarSessao);

  return sessao;
}

export function atualizarContadorAlertasSidebar() {
  // Mantida por compatibilidade.
}

function obterIniciais(nome = "") {
  const partes = nome.trim().split(/\s+/);
  if (partes.length === 0) return "US";
  if (partes.length === 1) return partes[0].slice(0, 2).toUpperCase();
  return (partes[0][0] + partes[1][0]).toUpperCase();
}
