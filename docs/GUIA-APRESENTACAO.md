# Guia de Apresentação — Projeto Monitor

Este documento foi preparado para você apresentar o **Projeto Monitor** com segurança e clareza, mesmo sozinho. Aqui está tudo o que você precisa: **explicação simples do sistema**, **dicionário dos termos técnicos**, **passo a passo para rodar na sua IDE**, **dados exatos para cadastrar o PC do seu parceiro ao vivo** e **respostas prontas para perguntas da banca/professor**.

---

## 1. O que é o Projeto Monitor (Resumo de 1 minuto para abrir a apresentação)

> *"O Projeto Monitor é uma plataforma web de monitoramento de infraestrutura de TI. Ele acompanha em tempo real se servidores, sites e computadores estão **Online**, **Offline** ou com **Lentidão**, além de coletar dados reais de hardware (**CPU, GPU, Memória RAM e Disco**) através de um pequeno aplicativo executável instalado na máquina do cliente. Quando algo cai ou passa do limite saudável, o sistema gera alertas automáticos no painel e mantém um registro completo de **Auditoria** de todas as ações feitas pelos administradores."*

**Problema que resolve:** empresas e equipes de TI muitas vezes só descobrem que um servidor caiu ou travou quando o cliente reclama. O Monitor antecipa esse problema, centralizando disponibilidade, saúde de hardware, alertas e auditoria em um único painel.

### Resumo rápido de como funciona o Agente (`Monitor.Agent.exe`)
- **O que é:** executável único (`.exe`) que roda no computador/servidor do cliente sem precisar instalar nada (não precisa de .NET nem script). Ele lê um arquivo `agente.json` na mesma pasta contendo o endereço do Monitor e o Token daquela máquina.
- **Trava de segurança:** assim que abre, o `.exe` se identifica na API usando o Token (`X-Agent-Token`). Se aquele computador não estiver cadastrado no Monitor, o sistema bloqueia na hora (erro `401`) e o agente não funciona.
- **Coleta leve e simultânea:** a cada poucos segundos ele mede de forma leve (menos de 1% de CPU) a **latência da rede**, **CPU**, **GPU**, **Memória RAM** e **Disco** usando APIs nativas do próprio Windows e envia um JSON pequeno para a API do Monitor.
- **Funciona em redes diferentes:** trabalha no modelo *push* — é o agente no cliente que envia os dados para fora até a API. Por isso o cliente não precisa de IP fixo nem mexer em firewall ou roteador.
- **Detecção de queda imediata e por falha:**
  - Ao fechar o `.exe` (inclusive clicando no `X` da janela) ou desligar o PC, ele avisa a API antes de encerrar e o servidor muda para **Offline** na hora, gerando alerta na Central de Alertas.
  - Se cair a luz ou a internet sem dar tempo de avisar, o servidor percebe que parou de receber o sinal de vida (*heartbeat*) e também marca como **Offline** automaticamente.
- **Alertas preventivos:** se CPU/RAM passar de `90%` ou GPU/Disco passar de `95%`, o sistema gera um alerta preventivo automaticamente no painel.

---

## 2. Como o sistema funciona por dentro (Termos técnicos explicados em linguagem simples)

Você não precisa decorar jargões — use estas explicações simples caso alguém pergunte:

| Termo Técnico | O que significa na prática (como explicar) |
| :--- | :--- |
| **Back-end (API REST em .NET 10 / C#)** | É o "cérebro" do sistema. Fica rodando no servidor, guarda os dados no banco, verifica se os sites/servidores estão no ar e recebe os dados enviados pelos computadores monitorados. |
| **Front-end (HTML, CSS e JavaScript puro)** | É a parte visual que abrimos no navegador (Dashboard, Detalhes, Usuários, Auditoria). Foi feito sem frameworks pesados para ser leve, rápido e fácil de manter. |
| **Banco de Dados (SQLite em dev / PostgreSQL em produção)** | Onde ficam salvos os serviços, usuários, histórico de verificações, métricas de hardware, alertas e auditoria. Localmente usa **SQLite** (um arquivo único, zero instalação). Em produção já está pronto para **PostgreSQL**. |
| **Worker em Background (`MonitoramentoWorker`)** | Um "vigia" que roda automaticamente dentro do back-end em segundo plano, checando periodicamente os serviços cadastrados sem precisar ninguém clicar em nada. |
| **Agente Executável (`Monitor.Agent.exe`)** | Um programinha leve (`.exe` único, sem precisar instalar nada) que roda no PC/servidor do cliente. Ele mede CPU, GPU, RAM, Disco e latência de rede e envia para a API do Monitor. |
| **Arquitetura Push (Agente -> API)** | Em vez do Monitor tentar invadir/acessar o PC do cliente (o que seria bloqueado por roteador e firewall), é o próprio agente no cliente que **envia** os dados para fora, até a API. Por isso funciona até em redes diferentes (internet/4G). |
| **Handshake & `X-Agent-Token`** | Ao abrir o `.exe`, ele apresenta uma "chave única" (`Token`) para a API. **Se o servidor não estiver cadastrado no sistema, a API bloqueia (erro 401)** e o agente não funciona. |
| **Heartbeat e Desconexão Imediata** | Enquanto o `.exe` está aberto, ele envia "batimentos" periódicos mostrando que está vivo. Se o usuário fechar o `.exe` (mesmo clicando no `X` da janela), ele avisa a API na hora e o servidor muda imediatamente para **Offline**. Se cair a luz/internet, o back-end percebe a falta de batimentos e também marca **Offline**. |
| **JWT (JSON Web Token)** | É o "crachá digital" que o usuário recebe ao fazer login. Ele prova quem é o usuário e qual o perfil dele (`Admin` ou `Usuário`) em cada clique no painel. |
| **PBKDF2 (Hash de senha)** | As senhas **nunca** são salvas em texto puro no banco. O sistema embaralha a senha com criptografia PBKDF2 antes de salvar. |
| **RBAC (Controle por Perfil)** | Separação de permissões: **ADMIN** pode cadastrar/editar/excluir serviços, gerenciar usuários, limpar alertas e ver a Auditoria; **USUÁRIO** apenas acompanha o monitoramento e faz checagens manuais. |
| **Auditoria (`registros_auditoria`)** | Um "livro de registros" exclusivo para Administradores que grava quem fez login, quem cadastrou/editou/excluiu serviços, quem alterou contas e quem excluiu ou limpou alertas da central. |
| **Docker, Nginx e CI (GitHub Actions)** | Estrutura pronta para subir o projeto em nuvem (containers Docker + servidor Nginx) e esteira automática no GitHub que compila e roda todos os **35 testes automatizados** a cada atualização. |

---

## 3. Como instalar e rodar localmente na sua IDE (Passo a Passo)

Como o sistema ainda não foi hospedado em nuvem, você vai rodar localmente no seu computador durante a apresentação. **Não precisa instalar banco de dados** — o SQLite local sobe sozinho!

### Pré-requisitos (instale antes da apresentação)
1. **Git:** https://git-scm.com/downloads
2. **.NET 10 SDK:** https://dotnet.microsoft.com/download/dotnet/10.0
3. **IDE:** Visual Studio Code (recomendado) ou Visual Studio 2022/2026.

*(Para confirmar se está tudo instalado, abra o terminal na IDE e rode: `dotnet --version` — deve mostrar `10.0.x`.)*

### Passo 1 — Baixar o projeto do GitHub
No terminal (PowerShell ou terminal integrado do VS Code):
```powershell
git clone https://github.com/ferziiN/PROJETO-MONITOR.git
cd PROJETO-MONITOR
```
*(Se você já clonou antes, basta rodar `git pull` dentro da pasta para pegar a versão mais recente com as logos, auditoria e campo de token pré-definido!)*

### Passo 2 — Abrir a pasta na IDE
- No **VS Code:** `Arquivo -> Abrir Pasta` e selecione a pasta `PROJETO-MONITOR`.
- Abra o terminal integrado: atalho **`Ctrl + '`** (ou menu `Terminal -> Novo Terminal`).

### Passo 3 — Iniciar o sistema Monitor
Rode este comando exato no terminal da IDE:
```powershell
dotnet run --project src/backend/Monitor.API/Monitor.API.csproj --urls "http://*:5094"
```
Aguarde aparecer a mensagem:
```text
Banco local SQLite inicializado com sucesso.
Now listening on: http://[::]:5094
```
Pronto! O sistema já está no ar em:
- **No seu navegador:** `http://localhost:5094/`

> **Importante:** deixe esse terminal aberto durante toda a apresentação. Se fechar o terminal, o servidor desliga.

### Passo 4 — Conectar com o PC do seu parceiro (escolha o cenário da apresentação)

#### Cenário A — Se o PC do seu parceiro estiver em OUTRA REDE (ex.: ele em casa e você na faculdade) — **MAIS PROVÁVEL**
Você vai abrir um **túnel HTTPS gratuito do Cloudflare** em um **segundo terminal** na sua IDE (não precisa criar conta, leva 15 segundos!):

1. Abra um **segundo terminal** na IDE (clique no `+` no painel do terminal).
2. Baixe o `cloudflared` (só precisa fazer 1 vez):
   ```powershell
   curl.exe -fSL -o cloudflared.exe "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe"
   ```
3. Inicie o túnel apontando para a porta `5094`:
   ```powershell
   .\cloudflared.exe tunnel --url http://127.0.0.1:5094
   ```
4. Vai aparecer uma caixinha no terminal com um link parecido com este:
   ```text
   https://palavras-aleatorias.trycloudflare.com
   ```
5. **Envie esse link para o seu parceiro no WhatsApp** 5 minutos antes da apresentação!
   - Ele vai colar esse link no arquivo `agente.json` que já está pronto no PC dele (`dist/agente.json`).
   - Você continua apresentando normalmente pelo seu navegador em `http://localhost:5094/` (os dois acessam o mesmo sistema!).

#### Cenário B — Se os dois PCs estiverem na MESMA REDE Wi-Fi (ex.: ambos na sala)
1. Rode `ipconfig` no seu terminal e veja o seu **Endereço IPv4** (ex.: `192.168.1.50`).
2. Se o Windows Firewall perguntar se permite acesso na rede, clique em **Permitir acesso** (ou libere a porta TCP `5094`).
3. Passe `http://SEU_IP:5094` para o seu parceiro colocar no `agente.json` dele.

---

## 4. Credenciais para entrar na apresentação

Como removemos as "colas" da tela de login para deixá-la limpa e profissional, anote aqui:

| Perfil | Usuário | Senha | O que consegue fazer |
| :--- | :--- | :--- | :--- |
| **Administrador** | `admin` | `admin123` | Acesso total: cadastrar serviços, usuários, limpar alertas e ver Auditoria |
| **Usuário comum** | `usuario` | `usuario123` | Apenas visualiza o painel e detalhes (menu administrativo fica bloqueado) |

---

## 5. Roteiro da Apresentação Ao Vivo (Passo a Passo na Tela)

### Etapa 1 — Login e Segurança (~1 min)
1. Abra `http://localhost:5094/` — vai cair na tela de login com a **logo oficial do Monitor** e o **favicon minimalista** na aba do navegador.
2. Comente que a autenticação usa **JWT** com senhas criptografadas (**PBKDF2**) e proteção contra tentativas repetidas de invasão (*Rate Limit*).
3. Entre com **`admin`** / **`admin123`**.

### Etapa 2 — Visão Geral do Dashboard (~1 min)
1. Mostre a **sidebar retrátil** (passe o mouse sobre ela para mostrar a logo principal aparecendo e os menus: *Dashboard, Cadastrar Serviço, Usuários, Auditoria e API Docs*).
2. Mostre os **cards de KPIs** no topo (Monitorados, Online, Offline, Atenção, Resposta média e Alertas ativos).
3. Mostre os 3 serviços de demonstração que já vêm cadastrados:
   - `Monitor API (Self Health)` — Online
   - `Google DNS Web` — Online
   - `Servidor Legado (Simulação Offline)` — Offline (gerando alerta na Central de Alertas Recentes)

### Etapa 3 — Demonstração Ao Vivo: Cadastrando o PC do Parceiro (~3 min)
Aqui é o ponto alto da apresentação! **O PC do seu parceiro (`DESKTOP-6A51M1A`) já está pré-configurado com o executável `Monitor.Agent.exe` e o token fixo abaixo.**

1. Clique em **`NOVO SERVIÇO`** (ou no atalho **`CADASTRAR SERVIÇO`**).
2. Preencha o formulário **exatamente com estes dados**:

| Campo no Formulário | Valor exato para preencher |
| :--- | :--- |
| **Nome \*** | `PC Parceiro (DESKTOP-6A51M1A)` |
| **Protocolo \*** | `HTTP` |
| **Endereço (IP ou domínio) \*** | `desktop-6a51m1a` |
| **Porta** | *(deixe em branco)* |
| **Endpoint** | `/` |
| **Intervalo de verificação (segundos) \*** | `10` |
| **Monitoramento ativo** | **Ligado** (verde) |
| **Token do Agente (opcional)** | `MONITOR-PC-APRESENTACAO-2026` |

3. Clique em **`SALVAR SERVIÇO`**.
4. **Avise o seu parceiro (ou peça para ele abrir o `Monitor.Agent.exe`):**
   - *(Dica de ouro: se ele tentar abrir o `.exe` ANTES de você clicar em Salvar, o `.exe` bloqueia com erro 401 provando que servidores não cadastrados não entram no sistema!)*
   - Assim que você salvar e ele abrir o `Monitor.Agent.exe` no PC dele:
     - Em poucos segundos, o status na tela de detalhes muda para **Online**.
     - Os 4 medidores de **Telemetria de Hardware** acendem ao vivo com dados reais da máquina dele: **CPU, GPU, Memória RAM e Disco**, além do gráfico de latência de rede!
5. **Teste de Queda em Tempo Real:**
   - Peça para o seu parceiro **fechar a janela do `Monitor.Agent.exe`** (clicando no `X`).
   - Em 1 a 2 segundos, atualize/aguarde o painel: o servidor muda imediatamente para **Offline**!
   - Volte ao **Dashboard** e mostre o **alerta de indisponibilidade** recém-gerado na **Central de Alertas Recentes**.

### Etapa 4 — Lixeira de Alertas e Auditoria (~1 min)
1. Na **Central de Alertas Recentes**, mostre que o administrador pode confirmar (`CONFIRMAR` / `RECONHECER PENDENTES`) ou **excluir alertas usando o ícone de lixeira** (individual ou limpar todos).
2. Clique no **ícone de lixeira** e confirme a exclusão de um alerta (ou limpe a central).
3. Abra o menu **`Auditoria`** na sidebar:
   - Mostre os KPIs (Total de registros, Alertas excluídos, Serviços cadastrados, Eventos hoje).
   - Mostre na tabela que **tudo ficou registrado com data/hora, usuário responsável e detalhes**: o seu login, o cadastro do PC do parceiro e a exclusão do alerta!
   - Mostre o filtro por categoria e o botão **`EXPORTAR CSV`** (gera relatório pronto para abrir no Excel).

### Etapa 5 — Perfis de Acesso (~30 seg)
- Abra rapidamente o menu **`Usuários`** para mostrar onde o Admin cria operadores e alterna perfis (`ADMIN` / `USUÁRIO`), e mencione que um usuário comum vê apenas o monitoramento (não consegue excluir serviços, limpar alertas nem abrir Auditoria).

---

## 6. Perguntas Prováveis da Banca / Professor (e como responder)

### 1. *"Rodar esse agente no computador do cliente não deixaria o sistema/PC lento?"*
**Resposta:**
> *"Não, ele foi projetado justamente para ter impacto praticamente zero. O `Monitor.Agent.exe` não fica fazendo loop pesado: ele coleta as leituras de CPU, GPU, RAM e Disco usando chamadas nativas leves do próprio Windows (Win32 APIs) apenas uma vez a cada 5 ou 10 segundos, e envia um pacote JSON minúsculo (cerca de 300 bytes — menor que uma mensagem de texto). Na prática, consome menos de 1% de CPU e cerca de 25 MB de memória RAM. No lado do servidor (back-end), todas as requisições são assíncronas (`async/await`) e o monitoramento HTTP tem controle de concorrência (`SemaphoreSlim` limitado a 10 checagens simultâneas) para nunca sobrecarregar o servidor."*

### 2. *"E se alguém copiar o `.exe` e rodar em um computador que não foi cadastrado?"*
**Resposta:**
> *"Ele não funciona. Logo ao abrir, o executável faz uma autenticação obrigatória (`POST /api/agente/conectar`) enviando o `X-Agent-Token` exclusivo daquela máquina. Se o token não existir no banco de dados do Monitor, a API recusa com erro `401 Unauthorized` e o agente encerra sem monitorar nada."*

### 3. *"Vocês mostraram o PC ficando Offline quando o `.exe` é fechado. E se acabar a energia ou cair a internet de repente?"*
**Resposta:**
> *"Temos duas camadas de detecção. Quando o usuário fecha o `.exe` normalmente (mesmo clicando no `X` da janela ou desligando o Windows), o agente intercepta o sinal do sistema operacional e envia um aviso imediato para a API marcar como `Offline` na hora. Já em uma queda brusca de energia ou perda de internet, o servidor percebe que parou de receber o batimento (`heartbeat`) dentro do tempo limite e marca automaticamente como `Offline`, disparando o alerta."*

### 4. *"Como funciona o monitoramento quando o PC do cliente está em outra rede (outra cidade/internet)?"*
**Resposta:**
> *"Por causa da arquitetura **push**: é o agente que sai do PC do cliente e chama a API do Monitor via HTTPS. Isso significa que o cliente não precisa de IP fixo, não precisa abrir porta no roteador nem mexer em firewall. Aqui na apresentação usamos um túnel seguro (Cloudflare) apenas porque a API está rodando local no meu notebook; em produção a API fica em um domínio fixo na nuvem."*

### 5. *"Por que vocês usaram SQLite na apresentação se na documentação fala de PostgreSQL?"*
**Resposta:**
> *"O sistema suporta os dois bancos por configuração (sem mudar código). Para apresentações e desenvolvimento local usamos **SQLite** porque basta rodar `dotnet run` e o banco já sobe automaticamente. Para produção já deixamos configuradas todas as **Migrations do Entity Framework Core para PostgreSQL**, além de `Dockerfile`, `docker-compose.yml` e proxy reverso `Nginx`."*

### 6. *"Se um administrador apagar alertas para 'esconder' um problema, ninguém fica sabendo?"*
**Resposta:**
> *"Fica sabendo sim! Justamente por isso implementamos o módulo de **Auditoria**. Toda vez que um alerta é excluído ou limpo da central — assim como qualquer cadastro/exclusão de serviço, alteração de usuário ou login — o sistema grava de forma permanente quem executou a ação, a data/hora exata e o conteúdo do alerta removido."*

### 7. *"Qual a diferença entre monitorar um site/API e monitorar um computador com o `.exe`?"*
**Resposta:**
> *"O Monitor suporta os dois modelos ao mesmo tempo: para sites e APIs web (como o `Google DNS` que está no painel), o próprio back-end faz requisições HTTP/HTTPS periódicas e mede disponibilidade e tempo de resposta. Já para servidores/PCs onde também queremos ver uso de hardware (CPU, GPU, RAM e Disco) e status instantâneo, usamos o `Monitor.Agent.exe`."*

### 8. *"O sistema possui testes automatizados?"*
**Resposta:**
> *"Sim, temos uma suíte com **35 testes automatizados em xUnit** cobrindo verificação HTTP, serviços, geração de tokens JWT, telemetria, gestão de usuários, exclusão de alertas e auditoria, todos executados automaticamente pelo **GitHub Actions (CI)** a cada push no repositório."*

---

## 7. Checklist Rápido (15 minutos antes da apresentação)

1. Rodar `git pull` no projeto e iniciar a API (`dotnet run --project src/backend/Monitor.API/Monitor.API.csproj --urls "http://*:5094"`).
2. Abrir `http://localhost:5094/` e testar o login com `admin` / `admin123`.
3. Se estiver em rede diferente do parceiro: iniciar o `cloudflared.exe tunnel --url http://127.0.0.1:5094` e mandar a URL `https://....trycloudflare.com` no WhatsApp para ele atualizar o `dist/agente.json` dele.
4. **Dica para zerar o banco antes de começar a apresentar** (se quiser começar com tudo limpinho, sem testes anteriores na Auditoria):
   - Pare a API (`Ctrl + C`), apague o arquivo `src/backend/Monitor.API/monitor-dev.db` e rode `dotnet run` novamente — em 3 segundos ele recria tudo zerado!
5. **Plano B (se a internet da sala cair durante a apresentação):**
   - O sistema todo continua funcionando 100% offline no seu notebook (`http://localhost:5094/`), e você pode rodar o próprio `Monitor.Agent.exe` no **seu** notebook apontando para `http://localhost:5094` com o token `MONITOR-PC-APRESENTACAO-2026` para demonstrar CPU, GPU, RAM, Disco, queda ao fechar e Auditoria sem depender da internet!
