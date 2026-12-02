import { api } from "./api.js?v=10";
import { inicializarLayout } from "./layout.js?v=10";
import {
  confirmarModal, escapar, esconderMensagem, exibirToast,
  formatarDataHora, mostrarMensagem,
} from "./utils.js?v=10";

const sessao = inicializarLayout({ telaAtiva: "usuarios" });

const el = {
  mensagem: document.getElementById("mensagem"),
  form: document.getElementById("form-usuario"),
  btnCriar: document.getElementById("btn-criar-usuario"),
  tabela: document.getElementById("tabela-usuarios"),
};

function exibirErrosCampos(erros = {}) {
  el.form.querySelectorAll("[data-erro]").forEach((span) => {
    const chave = span.dataset.erro;
    const msg = erros[chave] ?? erros[chave.charAt(0).toLowerCase() + chave.slice(1)];
    span.textContent = Array.isArray(msg) ? msg.join(" ") : (msg ?? "");
  });
}

function abrirModalNovaSenha(usuario) {
  return new Promise((resolve) => {
    const backdrop = document.createElement("div");
    backdrop.className = "modal-backdrop";
    backdrop.innerHTML = `
      <div class="modal-sheet" role="dialog" aria-modal="true" style="text-align:left">
        <h3>Redefinir senha</h3>
        <p>Informe a nova senha para <strong>${escapar(usuario.nome)}</strong> (@${escapar(usuario.login)}).</p>
        <div class="campo" style="margin-bottom:16px">
          <label for="input-nova-senha">Nova senha (mín. 6 caracteres)</label>
          <input id="input-nova-senha" type="password" minlength="6" placeholder="••••••••">
        </div>
        <div class="acoes" style="justify-content:flex-end">
          <button type="button" class="botao" data-acao="cancelar">CANCELAR</button>
          <button type="button" class="botao primario" data-acao="salvar">SALVAR SENHA</button>
        </div>
      </div>
    `;

    const input = backdrop.querySelector("#input-nova-senha");
    const fechar = (valor) => {
      backdrop.remove();
      resolve(valor);
    };

    backdrop.querySelector('[data-acao="cancelar"]').addEventListener("click", () => fechar(null));
    backdrop.querySelector('[data-acao="salvar"]').addEventListener("click", () => {
      if (input.value.length < 6) {
        exibirToast("A nova senha deve ter pelo menos 6 caracteres.", "erro");
        input.focus();
        return;
      }
      fechar(input.value);
    });
    backdrop.addEventListener("click", (e) => {
      if (e.target === backdrop) fechar(null);
    });

    document.body.appendChild(backdrop);
    input.focus();
  });
}

function renderizarTabela(usuarios) {
  if (usuarios.length === 0) {
    el.tabela.innerHTML = '<tr><td colspan="6" class="vazio">Nenhum usuário encontrado.</td></tr>';
    return;
  }

  el.tabela.innerHTML = usuarios.map((u) => {
    const proprio = sessao && u.id === sessao.id;
    const isAdmin = u.perfil === "Admin";
    return `
      <tr class="${u.ativo ? "" : "inativo"}">
        <td><strong>${escapar(u.nome)}</strong>${proprio ? ' <span class="suave">(você)</span>' : ""}</td>
        <td class="mono">@${escapar(u.login)}</td>
        <td><span class="badge-perfil ${isAdmin ? "admin" : "usuario"}">${isAdmin ? "ADMIN" : "USUÁRIO"}</span></td>
        <td><span class="status ${u.ativo ? "online" : "offline"}">${u.ativo ? "Ativo" : "Inativo"}</span></td>
        <td class="suave">${formatarDataHora(u.criadoEm)}</td>
        <td>
          <div class="acoes">
            ${proprio ? "" : `<button type="button" class="botao pequeno" data-perfil="${u.id}" data-novo="${isAdmin ? "Usuario" : "Admin"}">${isAdmin ? "TORNAR USUÁRIO" : "TORNAR ADMIN"}</button>`}
            ${proprio ? "" : `<button type="button" class="botao pequeno ${u.ativo ? "perigo" : ""}" data-ativo="${u.id}" data-novo="${!u.ativo}">${u.ativo ? "DESATIVAR" : "ATIVAR"}</button>`}
            <button type="button" class="botao pequeno" data-senha="${u.id}">REDEFINIR SENHA</button>
          </div>
        </td>
      </tr>`;
  }).join("");

  el.tabela.querySelectorAll("[data-ativo]").forEach((btn) => {
    btn.addEventListener("click", async () => {
      const id = Number(btn.dataset.ativo);
      const novoAtivo = btn.dataset.novo === "true";
      const ok = await confirmarModal({
        titulo: novoAtivo ? "Ativar conta" : "Desativar conta",
        mensagem: novoAtivo ? "Permitir que este usuário volte a fazer login?" : "Bloquear o acesso deste usuário à plataforma?",
        textoConfirmar: novoAtivo ? "ATIVAR" : "DESATIVAR",
        perigo: !novoAtivo,
      });
      if (!ok) return;
      try {
        await api.alterarAtivoUsuario(id, novoAtivo);
        exibirToast(novoAtivo ? "Usuário ativado." : "Usuário desativado.");
        await carregar();
      } catch (erro) {
        exibirToast(erro.message, "erro");
      }
    });
  });

  el.tabela.querySelectorAll("[data-perfil]").forEach((btn) => {
    btn.addEventListener("click", async () => {
      const id = Number(btn.dataset.perfil);
      const novoPerfil = btn.dataset.novo;
      try {
        await api.alterarPerfilUsuario(id, novoPerfil);
        exibirToast(`Perfil alterado para ${novoPerfil.toUpperCase()}.`);
        await carregar();
      } catch (erro) {
        exibirToast(erro.message, "erro");
      }
    });
  });

  el.tabela.querySelectorAll("[data-senha]").forEach((btn) => {
    btn.addEventListener("click", async () => {
      const id = Number(btn.dataset.senha);
      const usuario = usuarios.find((u) => u.id === id);
      const novaSenha = await abrirModalNovaSenha(usuario);
      if (!novaSenha) return;
      try {
        await api.redefinirSenhaUsuario(id, novaSenha);
        exibirToast(`Senha de @${usuario.login} atualizada com sucesso!`);
      } catch (erro) {
        exibirToast(erro.message, "erro");
      }
    });
  });
}

async function carregar() {
  try {
    const usuarios = await api.listarUsuarios();
    esconderMensagem(el.mensagem);
    renderizarTabela(usuarios);
  } catch (erro) {
    mostrarMensagem(el.mensagem, erro.message);
  }
}

el.form.addEventListener("submit", async (e) => {
  e.preventDefault();
  esconderMensagem(el.mensagem);
  exibirErrosCampos({});

  const f = el.form.elements;
  const dados = {
    nome: f.nome.value.trim(),
    login: f.login.value.trim(),
    senha: f.senha.value,
    perfil: f.perfil.value,
  };

  el.btnCriar.disabled = true;
  try {
    await api.criarUsuario(dados);
    el.form.reset();
    exibirToast(`Usuário @${dados.login.toLowerCase()} criado com sucesso!`);
    await carregar();
  } catch (erro) {
    exibirErrosCampos(erro.errosCampos ?? {});
    mostrarMensagem(el.mensagem, erro.message);
  } finally {
    el.btnCriar.disabled = false;
  }
});

carregar();
