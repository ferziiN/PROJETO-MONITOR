import { obterSessao, realizarLogin } from "./auth.js?v=10";
import { esconderMensagem, mostrarMensagem, obterParametroUrl } from "./utils.js?v=10";

if (obterSessao()) {
  window.location.replace("dashboard.html");
}

const form = document.getElementById("form-login");
const inputLogin = document.getElementById("login");
const inputSenha = document.getElementById("senha");
const btnEntrar = document.getElementById("btn-entrar");
const mensagem = document.getElementById("mensagem");

if (obterParametroUrl("sessaoExpirada") === "1") {
  mostrarMensagem(mensagem, "Sua sessão expirou ou o token é inválido. Faça login novamente.");
}

form.addEventListener("submit", async (e) => {
  e.preventDefault();
  esconderMensagem(mensagem);

  const login = inputLogin.value.trim();
  const senha = inputSenha.value;

  if (!login || !senha) {
    mostrarMensagem(mensagem, "Preencha o usuário e a senha para entrar.");
    return;
  }

  btnEntrar.disabled = true;
  btnEntrar.textContent = "AUTENTICANDO...";

  try {
    await realizarLogin(login, senha);
    window.location.href = "dashboard.html";
  } catch (erro) {
    mostrarMensagem(mensagem, erro.message || "Falha ao autenticar.");
  } finally {
    btnEntrar.disabled = false;
    btnEntrar.textContent = "ENTRAR";
  }
});
