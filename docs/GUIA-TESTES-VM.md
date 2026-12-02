# Guia Prático de Testes em Máquina Virtual (VM) — Projeto Monitor

> **Objetivo:** Orientar a equipe na validação completa do Projeto Monitor em uma Máquina Virtual (Linux ou Windows), cobrindo deploy via Docker + Nginx, segurança JWT, monitoramento HTTP/HTTPS, telemetria de hardware (CPU, GPU, RAM e Disco) via `Monitor.Agent.exe` ou scripts, alertas preventivos e Auditoria.

---

## 1. Pré-requisitos da VM

### VM Linux (Ubuntu 22.04 / 24.04 ou Debian 12 — Recomendado)
- **Recursos mínimos:** 2 vCPUs, 2 GB de RAM, 15 GB de disco.
- **Rede:** Modo **Bridge** (para receber IP na rede local) ou **NAT com redirecionamento da porta `80`**.
- **Pacotes necessários:**
  ```bash
  sudo apt update
  sudo apt install -y git curl ca-certificates
  ```
- **Docker e Docker Compose (instalação oficial rápida):**
  ```bash
  curl -fsSL https://get.docker.com | sudo sh
  sudo usermod -aG docker $USER
  newgrp docker
  docker --version && docker compose version
  ```

---

## 2. Subindo o Monitor na VM (PostgreSQL + API + Nginx)

1. **Clone o repositório na VM:**
   ```bash
   git clone https://github.com/ferziiN/PROJETO-MONITOR.git ProjetoMonitor
   cd ProjetoMonitor
   ```

2. **Dê permissão de execução aos scripts:**
   ```bash
   chmod +x infra/scripts/deploy.sh infra/scripts/agente-monitor.sh
   ```

3. **Execute o deploy automatizado definindo uma chave JWT de produção (mín. 32 caracteres):**
   ```bash
   JWT_SECRET="MonitorProducaoChaveSuperSeguraCom32Caracteres!2026" ./infra/scripts/deploy.sh
   ```
   > O script sobe os 3 containers (`monitor-postgres`, `monitor-api`, `monitor-nginx`), aplica automaticamente as **6 migrations** do EF Core no PostgreSQL (`InitialCreate`, `AddAlertas`, `AddUsuarios`, `AddTelemetriaHardware`, `AddAgenteGpuEHeartbeat` e `AddAuditoria`), cria os perfis padrão (`admin` e `usuario`) e valida o `/health`.

4. **Confirme o IP da VM e teste o acesso:**
   ```bash
   hostname -I
   curl -i http://localhost/health
   ```
   - Resposta esperada: `HTTP/1.1 200 OK` com corpo `Healthy`.
   - No navegador da sua máquina host, abra: **`http://<IP_DA_VM>/`**

---

## 3. Roteiro de Testes Funcionais e de Segurança

### Teste 1 — Autenticação JWT e Controle de Perfis (`ADMIN` vs `USUÁRIO`)
1. Acesse `http://<IP_DA_VM>/pages/login.html`.
2. Faça login como **USUÁRIO** (`usuario` / `usuario123`):
   - Verifique que o Dashboard abre normalmente e exibe a lista de serviços.
   - Confirme que os menus **Cadastrar Serviço**, **Usuários**, **Auditoria** e **API Docs** exibem cadeado (`ADMIN`) e bloqueiam acesso.
   - *(Teste de segurança no servidor)* Tente criar um serviço via `curl` usando o token do `usuario` — a API deve responder **`403 Forbidden`**.
3. Clique em **`SAIR`** e entre como **ADMIN** (`admin` / `admin123`):
   - Confirme acesso completo: **Cadastrar Serviço**, **Editar**, **Pausar/Retomar**, **Excluir**, **Reconhecer/Limpar Alertas**, **Usuários** e **Auditoria**.
4. *(Teste sem token)* Execute no terminal:
   ```bash
   curl -i http://<IP_DA_VM>/api/dashboard
   ```
   - Resposta esperada: **`401 Unauthorized`**.

---

### Teste 2 — Monitoramento HTTP/HTTPS (Disponibilidade Sintética)
1. Logado como **ADMIN**, clique em **`NOVO SERVIÇO`**.
2. Cadastre **dois serviços de teste**:
   - **Serviço Online:** Nome `VM Nginx Local`, Protocolo `HTTP`, Endereço `localhost` (ou `<IP_DA_VM>`), Porta `80`, Endpoint `/health`, Intervalo `30s`.
   - **Serviço Offline (simulação de queda):** Nome `Serviço Inativo Teste`, Protocolo `HTTP`, Endereço `localhost`, Porta `59999`, Endpoint `/status`, Intervalo `30s`.
3. Aguarde até 30 segundos no Dashboard:
   - `VM Nginx Local` deve aparecer como **Online** com latência em ms.
   - `Serviço Inativo Teste` deve aparecer como **Offline** e gerar automaticamente um alerta na **Central de Alertas Recentes**.
4. Clique em **`DETALHES`** do serviço para validar o **gráfico SVG de latência**, a **barra de blocos de uptime**, o seletor de período (`1H / 24H / 7D / 30D`) e o botão **`EXPORTAR CSV`**.

---

### Teste 3 — Telemetria de Hardware (CPU, GPU, RAM e Disco)

#### Opção A — Em uma máquina/VM Windows usando o executável `Monitor.Agent.exe` (Recomendado)
1. Na tela de **Detalhes** do serviço que representa a máquina Windows, localize o card **Telemetria de Hardware**.
2. No painel administrativo do token, clique em **`BAIXAR AGENTE.JSON`**.
3. Coloque o `Monitor.Agent.exe` (gerado a partir de `src/agent/Monitor.Agent`) e o `agente.json` na mesma pasta na máquina Windows e execute o `.exe`.
4. Verifique:
   - Ao abrir, o servidor fica **Online** imediatamente e os **4 medidores (CPU, GPU, Memória RAM e Disco)** passam a atualizar em tempo real junto com a latência de rede.
   - Ao fechar a janela do `.exe` (clicando no `X` ou `Ctrl+C`), o servidor muda imediatamente para **Offline** e gera um alerta de indisponibilidade.

#### Opção B — Na VM Linux (usando `agente-monitor.sh`)
1. Na tela de **Detalhes**, clique em **`COPIAR LINUX`**.
2. No terminal da VM Linux, teste primeiro enviando uma leitura única (`--once`):
   ```bash
   MONITOR_API="http://localhost" MONITOR_TOKEN="mon_SEU_TOKEN_AQUI" ./infra/scripts/agente-monitor.sh --once
   ```
   - Saída esperada no terminal:
     ```text
     [22:15:01] CPU=3.5% | RAM=38.2% (764/2000MB) | Disco=24.1% (3.60/15.00GB) -> HTTP 201
     ```
3. Recarregue (ou aguarde 10s) a tela de **Detalhes** no navegador:
   - O badge deve mudar para **Agente ativo**.
   - Os medidores de **CPU**, **Memória RAM** e **Disco** exibem os valores reais da VM, além do Hostname e versão do Kernel Linux.
4. Para deixar o agente enviando continuamente em segundo plano (a cada 30s):
   ```bash
   nohup env MONITOR_API="http://localhost" MONITOR_TOKEN="mon_SEU_TOKEN_AQUI" INTERVALO=30 ./infra/scripts/agente-monitor.sh > /tmp/monitor-agente.log 2>&1 &
   ```

#### Opção C — Em uma VM Windows via script PowerShell (`agente-monitor.ps1`)
1. Copie o arquivo `infra/scripts/agente-monitor.ps1` para a VM Windows (ou clique em **`COPIAR WINDOWS`**).
2. Execute no PowerShell apontando para o IP do Monitor:
   ```powershell
   .\agente-monitor.ps1 -ApiUrl "http://<IP_DO_MONITOR>" -Token "mon_SEU_TOKEN_AQUI" -Once
   ```

---

### Teste 4 — Alerta Preventivo de Hardware (Simulação de Sobrecarga)
Você pode validar o alerta preventivo (`CPU >= 90%`, `RAM >= 90%`, `GPU >= 95%` ou `Disco >= 95%`) de duas formas:

- **Via requisição direta (`curl`) simulando pico:**
  ```bash
  curl -X POST http://localhost/api/metricas \
    -H "Content-Type: application/json" \
    -H "X-Agent-Token: mon_SEU_TOKEN_AQUI" \
    -d '{"cpuPercentual":94.5,"gpuPercentual":96.0,"ramPercentual":91.2,"discoPercentual":65.0,"hostname":"vm-ubuntu-teste","sistemaOperacional":"Linux 6.8"}'
  ```
- **Ou estressando a CPU real da VM por 15 segundos:**
  ```bash
  sudo apt install -y stress-ng
  stress-ng --cpu 2 --timeout 15s
  ```
- **Resultado esperado:**
  - Os medidores acima do limite ficam **vermelhos** na tela de detalhes.
  - Um novo alerta aparece automaticamente na **Central de Alertas Recentes** do Dashboard.

---

### Teste 5 — Limpeza de Alertas e Auditoria (Exclusivo `ADMIN`)
1. Na **Central de Alertas Recentes** do Dashboard, clique no **ícone de lixeira** (de um alerta específico ou do cabeçalho para limpar todos) e confirme no modal.
2. Abra o menu **Auditoria** na barra lateral (`pages/auditoria.html`):
   - Confirme que os KPIs (Total de registros, Alertas excluídos, Serviços cadastrados e Eventos hoje) refletem as ações realizadas.
   - Confirme na tabela os registros de login, cadastro de serviço e exclusão de alertas com usuário, data/hora e detalhes.
   - Teste o filtro por categoria/busca e o botão **`EXPORTAR CSV`**.

---

## 4. Comandos Úteis de Diagnóstico na VM

| Ação | Comando |
|---|---|
| Ver status dos containers | `docker compose -f infra/docker/docker-compose.yml ps` |
| Acompanhar logs da API em tempo real | `docker logs -f monitor-api` |
| Acompanhar logs do Nginx | `docker logs -f monitor-nginx` |
| Verificar tabelas no PostgreSQL | `docker exec -it monitor-postgres psql -U monitor -d monitor -c "\dt"` |
| Parar todos os containers | `docker compose -f infra/docker/docker-compose.yml down` |
| Parar e limpar banco de dados (reset total) | `docker compose -f infra/docker/docker-compose.yml down -v` |
| Encerrar Mini-Agente Linux em background | `pkill -f agente-monitor.sh` |

---

## 5. Checklist de Aprovação do Teste na VM

- [ ] Containers `monitor-postgres`, `monitor-api` e `monitor-nginx` com status `Up (healthy)`.
- [ ] `GET /health` retornando `200 Healthy` através do Nginx na porta `80`.
- [ ] Login com `admin` e `usuario` funcionando com JWT real e bloqueio `401`/`403`.
- [ ] Cadastro de serviço, verificação automática periódica e gráfico de latência atualizando em tempo real.
- [ ] Agente enviando CPU, GPU (Windows `.exe`), RAM e Disco reais e atualizando os 4 medidores visuais.
- [ ] Alerta de indisponibilidade (`Offline`) e alerta preventivo de hardware exibidos no Dashboard.
- [ ] Exclusão/limpeza de alertas via ícone de lixeira devidamente registrada na tela de **Auditoria**.
