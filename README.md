# Monitor — Plataforma de Monitoramento de Infraestrutura

> Projeto A3 voltado ao acompanhamento e centralização do estado de servidores, serviços web e telemetria de hardware (CPU, GPU, RAM e Disco).

---

## Visão Geral e Funcionalidades Implementadas

- **Monitoramento HTTP/HTTPS em segundo plano:** verificações periódicas assíncronas (`MonitoramentoWorker`) com classificação automática (*Online*, *Offline*, *Atenção*), tempo de resposta em ms, cálculo de uptime e gráfico SVG nativo.
- **Agente Executável Windows (`Monitor.Agent.exe`) e Scripts (`.sh`/`.ps1`):** coleta leve de **CPU, GPU, Memória RAM, Disco e latência de rede** via arquitetura *push* autenticada por `X-Agent-Token`, com desconexão imediata ao fechar e detecção por *heartbeat*.
- **Central de Alertas e Auditoria (Admin):** alertas automáticos de queda, lentidão, recuperação e sobrecarga de hardware (`CPU/RAM >= 90%`, `GPU/Disco >= 95%`), exclusão/limpeza com ícone de lixeira e trilha completa de **Auditoria** (`registros_auditoria`) com exportação CSV.
- **Autenticação e Controle de Acesso (RBAC):** login com **JWT (HMAC-SHA256)**, senhas protegidas por **PBKDF2**, *rate limiting* contra força bruta e separação entre perfis **ADMIN** e **USUÁRIO**.
- **Qualidade e Infraestrutura:** banco híbrido (**SQLite** local out-of-the-box em desenvolvimento / **PostgreSQL** com 6 migrations EF Core em produção), `Dockerfile`, `docker-compose.yml`, proxy reverso `Nginx`, **35 testes automatizados (xUnit)** e CI no **GitHub Actions**.

### Como Executar Localmente (.NET 10 SDK)

```powershell
git clone https://github.com/ferziiN/PROJETO-MONITOR.git
cd PROJETO-MONITOR
dotnet run --project src/backend/Monitor.API/Monitor.API.csproj --urls "http://*:5094"
```

- **Aplicação Web:** `http://localhost:5094/`
- **Documentação interativa da API (Scalar):** `http://localhost:5094/scalar`
- **Health Check:** `http://localhost:5094/health`
- **Testes automatizados:** `dotnet test ProjetoMonitor.sln`

### Documentação do Projeto

- [Guia de Uso (Local e Produção)](./docs/GUIA-DE-USO.md) — como instalar, rodar localmente ou em produção (Docker/PostgreSQL/Nginx) e conectar o agente
- [Estrutura de Pastas](./docs/ESTRUTURA-PASTAS.md) — organização de código, testes, agente e infraestrutura
- [Roadmap de Desenvolvimento](./docs/ROADMAP-DEV.md) — sprints, entregas concluídas e evoluções futuras
- [Guia de Testes em VM](./docs/GUIA-TESTES-VM.md) — validação com Docker, Nginx, PostgreSQL e agentes
- [Escopo do Projeto](./docs/ESCOPO-PROJETO.md) · [Matriz 5W2H](./docs/MATRIZ-5W2H.md) · [Análise de Telemetria](./docs/ANALISE-MONITORAMENTO-COMPLETO.md)

---

## ETAPA 1: Entendimento do Problema e Contexto

### Quem é o Usuário
* **Perfil:** Gestor/Administrador de TI da empresa responsável pelo gerenciamento dos servidores e pela estabilidade dos serviços.

### Qual Problema o Projeto Resolve
* **Problema:** A falta de visibilidade centralizada sobre a disponibilidade e o consumo de recursos (CPU, GPU, RAM e disco) em múltiplos servidores.
* **Solução:** Uma plataforma web que automatiza a checagem de integridade das máquinas e serviços, eliminando verificações manuais isoladas e reduzindo o tempo de identificação de indisponibilidades.

### Quem são os Interessados (Stakeholders)
* Empresas de infraestrutura e provedores de hospedagem/venda de servidores (público-alvo principal).
* Empresas em geral que mantêm infraestruturas locais ou em nuvem com serviços críticos em produção.
* Equipes de TI, suporte técnico e administradores de sistemas (SysAdmins).

### Por que o Projeto Gera Valor
* Substitui rotinas manuais e descentralizadas de avaliação de desempenho.
* Centraliza o status e a telemetria de múltiplos servidores em um único painel (dashboard).
* Permite rápida tomada de decisão ao identificar falhas de disponibilidade e gargalos de hardware antes que afetem os clientes finais.

---

## ETAPA 2: Entendimento do Usuário e Requisitos

### Persona

* **Nome:** Carlos Eduardo, 35 anos
* **Cargo:** Gestor de Infraestrutura e TI em uma empresa de serviços e hospedagem de servidores.
* **Objetivos:**
  * Manter alta taxa de disponibilidade (uptime) dos clientes.
  * Ter um painel consolidado para saber instantaneamente quais máquinas estão operando normalmente.
* **Dores:**
  * Perder tempo checando servidores individualmente.
  * Descobrir que uma máquina ou serviço caiu apenas após reclamação de clientes.
  * Dificuldade em visualizar métricas de saúde dos recursos em um único local.

### Jornada do Usuário

1. **Acesso:** Carlos acessa a plataforma via navegador web e autentica-se com seu perfil de administrador.
2. **Cadastro:** Cadastra um novo servidor informando nome, IP/domínio, protocolo, porta, endpoint e intervalo de checagem (e opcionalmente um token pré-definido para o agente).
3. **Monitoramento:** O sistema realiza verificações periódicas automáticas de conectividade/disponibilidade e recebe telemetria em tempo real via agente executável.
4. **Visualização:** Carlos acompanha a saúde da frota pelo Dashboard (status *Online*, *Offline* ou *Atenção*, gráficos de latência e medidores de CPU, GPU, RAM e Disco).
5. **Ação e Auditoria:** Identificando uma falha ou alerta preventivo, atua rapidamente na causa raiz e acompanha o histórico completo de ações na tela de Auditoria.

### Requisitos Funcionais (RF) e Não Funcionais (RNF)

#### Requisitos Funcionais (RF)
* **[RF01] Cadastro de Servidores:** O sistema deve permitir criar, editar, listar, pausar e remover servidores informando nome, endereço IP/domínio, porta, endpoint e intervalo de checagem.
* **[RF02] Verificação de Disponibilidade:** O sistema deve executar requisições periódicas de rede (e/ou receber *heartbeats* via agente) para aferir se os servidores/serviços estão respondendo.
* **[RF03] Classificação de Status:** O sistema deve atualizar o estado da máquina para *Online*, *Offline* ou *Atenção*.
* **[RF04] Dashboard Centralizado:** A interface deve exibir indicadores consolidados, alertas recentes e uma tabela filtrável com nome do servidor, endereço, status atual, resposta e última verificação.
* **[RF05] Histórico de Checagens e Telemetria:** O sistema deve armazenar registros de disponibilidade, tempo de resposta, métricas de hardware (CPU, GPU, RAM e Disco) e trilha de auditoria administrativa.

#### Requisitos Não Funcionais (RNF)
* **[RNF01] Desempenho:** As checagens periódicas em segundo plano e a coleta do agente não devem degradar o tempo de resposta da interface web nem do servidor monitorado.
* **[RNF02] Confiabilidade:** O sistema deve persistir os históricos de verificação, alertas e auditoria de forma segura em banco de dados relacional.
* **[RNF03] Usabilidade:** O dashboard deve ter interface limpa e intuitiva, facilitando a identificação visual rápida de status críticos.
* **[RNF04] Arquitetura Escalável:** A aplicação deve ser desenvolvida de forma modular (API REST desacoplada do Front-end e Agente executável independente).

### Modelagem de Casos de Uso

| ID | Caso de Uso | Ator Principal | Descrição Resumida |
| :--- | :--- | :--- | :--- |
| **UC01** | Cadastrar Servidor | Gestor de TI (Admin) | Permite registrar um novo host/serviço no sistema para monitoramento HTTP/HTTPS ou via agente executável. |
| **UC02** | Consultar Dashboard | Gestor de TI / Operador | Permite visualizar a visão geral de todos os servidores cadastrados, alertas e status em tempo real. |
| **UC03** | Executar Varredura Periódica | Sistema (Automático) | O motor do back-end realiza chamadas periódicas aos servidores e monitora *heartbeats* de agentes conectados. |
| **UC04** | Visualizar Histórico e Hardware | Gestor de TI / Operador | Permite consultar gráficos de latência, uptime, CPU, GPU, RAM, Disco e exportar relatórios CSV. |
| **UC05** | Gerenciar Usuários e Auditoria | Gestor de TI (Admin) | Permite administrar contas/perfis, limpar alertas e auditar todas as ações executadas na plataforma. |

---

## ETAPA 3: Áreas de TI Envolvidas

* **[ATE01] Desenvolvimento:** criação e manutenção da API REST, front-end e agente executável.
* **[ATE02] Infraestrutura:** gerenciamento dos servidores e serviços monitorados.
* **[ATE03] Redes:** verificação de conectividade, portas, latência e comunicação *push* entre agente e API.
* **[ATE04] Banco de Dados:** armazenamento de cadastros, históricos, telemetria, alertas e auditoria.
* **[ATE05] Segurança da Informação:** autenticação JWT, hash PBKDF2, RBAC, *rate limiting* e auditoria.
* **[ATE06] Cloud / Containers:** empacotamento em Docker, proxy reverso Nginx e monitoramento em nuvem.
* **[ATE07] Suporte Técnico:** identificação e tratamento ágil de falhas e sobrecargas.
* **[ATE08] Gestão de TI:** acompanhamento de indicadores (KPIs), relatórios CSV e tomada de decisões.
