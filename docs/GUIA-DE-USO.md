# Guia de Uso — Projeto Monitor (Local e Produção)

Manual prático para instalar, configurar e operar o **Projeto Monitor** tanto em **ambiente local (desenvolvimento/testes)** quanto em **produção (Docker + PostgreSQL + Nginx)**, incluindo o uso do agente executável **`Monitor.Agent.exe`**.

---

## 1. Visão Geral

O **Monitor** oferece monitoramento unificado de infraestrutura em dois modos simultâneos:
- **Monitoramento Sintético (HTTP/HTTPS):** o back-end verifica periodicamente sites e APIs, medindo disponibilidade, código HTTP e tempo de resposta (ms).
- **Monitoramento Completo via Agente (`Monitor.Agent.exe` / scripts):** coleta em tempo real **CPU, GPU, Memória RAM, Disco e latência de rede**, com status **Online/Offline imediato** ao abrir ou fechar o agente e alertas preventivos de hardware.

### Contas iniciais criadas automaticamente

| Perfil | Usuário | Senha inicial | Permissões |
| :--- | :--- | :--- | :--- |
| **Administrador** | `admin` | `admin123` | Acesso total (serviços, usuários, limpeza de alertas, tokens e Auditoria) |
| **Usuário** | `usuario` | `usuario123` | Visualização de dashboard, detalhes, gráficos e verificação manual |

> **Segurança em produção:** altere as senhas padrão pela tela **Usuários** logo após o primeiro acesso.

---

## 2. Executando em Ambiente Local (Desenvolvimento / Testes)

Em ambiente local, a aplicação usa **SQLite** automaticamente (`src/backend/Monitor.API/monitor-dev.db`), sem precisar instalar banco de dados.

### Pré-requisitos
- **Git:** https://git-scm.com/downloads
- **.NET 10 SDK:** https://dotnet.microsoft.com/download/dotnet/10.0

### Passo a passo
1. **Clone o repositório:**
   ```powershell
   git clone https://github.com/ferziiN/PROJETO-MONITOR.git
   cd PROJETO-MONITOR
   ```
2. **Inicie a API + Front-end integrado:**
   ```powershell
   dotnet run --project src/backend/Monitor.API/Monitor.API.csproj --urls "http://*:5094"
   ```
3. **Acesse no navegador:**
   - **Interface Web:** `http://localhost:5094/`
   - **Documentação da API (Scalar):** `http://localhost:5094/scalar`
   - **Health Check:** `http://localhost:5094/health`

### Comandos úteis em ambiente local
- **Rodar os 35 testes automatizados (xUnit):**
  ```powershell
  dotnet test ProjetoMonitor.sln
  ```
- **Zerar o banco local:** pare a API (`Ctrl + C`), remova `src/backend/Monitor.API/monitor-dev.db` e execute `dotnet run` novamente.
- **Expor temporariamente para outra rede (túnel HTTPS gratuito com `cloudflared`):**
  ```powershell
  curl.exe -fSL -o cloudflared.exe "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe"
  .\cloudflared.exe tunnel --url http://127.0.0.1:5094
  ```
  Use a URL `https://....trycloudflare.com` gerada no campo `ApiUrl` do `agente.json` para conectar máquinas fora da sua rede local.

---

## 3. Executando em Produção (Docker + PostgreSQL + Nginx)

Em produção, o Monitor roda em **3 containers Docker** (`monitor-postgres`, `monitor-api` e `monitor-nginx`) com persistência em volume e aplicação automática das **6 migrations** do Entity Framework Core.

### Pré-requisitos no servidor Linux (Ubuntu / Debian)
- **Docker** e **Docker Compose** instalados (`docker --version` e `docker compose version`).
- Portas `80` (e `443`, se usar HTTPS) liberadas no firewall do servidor.

### Passo a passo de deploy
1. **Clone o repositório no servidor:**
   ```bash
   git clone https://github.com/ferziiN/PROJETO-MONITOR.git ProjetoMonitor
   cd ProjetoMonitor
   chmod +x infra/scripts/deploy.sh infra/scripts/agente-monitor.sh
   ```
2. **Defina uma chave JWT forte (mínimo 32 caracteres) e execute o deploy:**
   ```bash
   JWT_SECRET="SubstituaPorUmaChaveAleatoriaForteComMaisDe32Caracteres!" ./infra/scripts/deploy.sh
   ```
   *(Opcionalmente, também é possível subir diretamente com `JWT_SECRET="..." docker compose -f infra/docker/docker-compose.yml up -d --build`.)*
3. **Valide o funcionamento:**
   ```bash
   curl -i http://localhost/health
   ```
   - Resposta esperada: `HTTP/1.1 200 OK` com corpo `Healthy`.
   - Acesse pelo navegador em **`http://<IP_OU_DOMINIO_DO_SERVIDOR>/`**.

### Boas práticas em produção
- **HTTPS (TLS):** configure um proxy com certificado SSL (ex.: Certbot/Let's Encrypt ou Cloudflare) apontando para a porta `80` do Nginx.
- **Troca de senhas:** faça login como `admin` e redefina as senhas padrão em **Usuários**.
- **Comandos operacionais:**
  ```bash
  # Status dos containers
  docker compose -f infra/docker/docker-compose.yml ps

  # Logs em tempo real da API ou do Nginx
  docker logs -f monitor-api
  docker logs -f monitor-nginx

  # Parar containers (mantendo dados do banco)
  docker compose -f infra/docker/docker-compose.yml down
  ```

---

## 4. Conectando Máquinas com o Agente (`Monitor.Agent.exe` e Scripts)

### 4.1. Agente Executável Windows (`Monitor.Agent.exe`) — Recomendado
Não exige instalação de .NET nem scripts no computador monitorado.

1. **Gerar o executável único (uma única vez, na máquina de build):**
   ```powershell
   dotnet publish src/agent/Monitor.Agent/Monitor.Agent.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
   ```
   Isso gera `dist/Monitor.Agent.exe`.
2. **Cadastrar o computador no Monitor:**
   - Faça login como **ADMIN** e clique em **`NOVO SERVIÇO`**.
   - Informe nome, protocolo (`HTTP`), endereço (hostname ou IP), intervalo e salve. *(Opcionalmente, você pode informar um **Token do Agente** pré-definido no cadastro.)*
3. **Baixar o `agente.json`:**
   - Acesse os **Detalhes** do serviço cadastrado (pela URL real do servidor, ex.: `https://monitor.seudominio.com` ou `http://<IP>:5094`) e clique em **`BAIXAR AGENTE.JSON`**.
4. **Executar no PC/servidor do cliente:**
   - Coloque **`Monitor.Agent.exe`** e **`agente.json`** na **mesma pasta** e execute o `.exe`.
   - O agente realiza o handshake (`POST /api/agente/conectar`), marca o servidor como **Online** e passa a enviar **CPU, GPU, RAM, Disco e latência** periodicamente.
   - Ao fechar a janela do `.exe` (ou desligar o Windows), ele notifica `POST /api/agente/desconectar` e o servidor muda imediatamente para **Offline** com alerta automático. Em caso de queda abrupta de energia/internet, o *heartbeat* expira e marca **Offline** automaticamente.

### 4.2. Scripts Alternativos (Linux e PowerShell)
- **Linux (`infra/scripts/agente-monitor.sh`):** clique em **`COPIAR LINUX`** na tela de Detalhes e execute no servidor Linux.
- **Windows PowerShell (`infra/scripts/agente-monitor.ps1`):** clique em **`COPIAR WINDOWS`** na tela de Detalhes e execute no PowerShell.

---

## 5. Operação Diária na Plataforma

- **Dashboard:** acompanhe KPIs (Monitorados, Online, Offline, Atenção, Resposta média e Alertas ativos), filtre serviços por nome/URL ou status e execute **`VARREDURA IMEDIATA`** quando necessário.
- **Detalhes do Serviço:** visualize gráfico de latência, barra de uptime (`1H`, `24H`, `7D`, `30D`), medidores de **CPU, GPU, RAM e Disco**, gerenciamento do token do agente e **`EXPORTAR CSV`** (verificações e hardware).
- **Central de Alertas Recentes:** reconheça alertas pendentes (**`CONFIRMAR`** / **`RECONHECER PENDENTES`**) ou remova alertas usando o **ícone de lixeira** (individual ou limpar todos).
- **Auditoria (exclusivo `ADMIN`):** consulte quem realizou logins, cadastrou/editou/excluiu serviços, alterou usuários ou excluiu alertas, com filtro por categoria/busca e **`EXPORTAR CSV`**.
- **Usuários (exclusivo `ADMIN`):** crie novas contas, alterne perfis (`ADMIN` / `USUÁRIO`), ative/desative contas e redefina senhas.
