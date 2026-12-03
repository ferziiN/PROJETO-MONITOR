# Estrutura de Pastas — Projeto Monitor

Documentação da organização atual de diretórios do projeto, alinhada ao código implementado e ao [ROADMAP-DEV.md](./ROADMAP-DEV.md).

---

## Visão Geral

```text
ProjetoMonitor/
│
├── README.md
├── ProjetoMonitor.sln
├── .github/workflows/ci.yml
├── docs/
├── imgs/
├── src/
│   ├── agent/
│   │   └── Monitor.Agent/
│   ├── backend/
│   │   ├── Monitor.API/
│   │   └── Monitor.Tests/
│   └── frontend/
└── infra/
    ├── docker/
    ├── nginx/
    └── scripts/
```

---

## docs/

Documentação técnica, planejamento e guias do projeto.

- `GUIA-DE-USO.md` — Manual prático de instalação e operação em ambiente local (SQLite) e produção (Docker/PostgreSQL/Nginx), incluindo uso do `Monitor.Agent.exe`
- `ESCOPO-PROJETO.md` — Documento de escopo inicial e marcos do projeto
- `ROADMAP-DEV.md` — Roadmap prático de sprints, entregas realizadas e evoluções futuras
- `MATRIZ-5W2H.md` — Análise 5W2H e decisões técnicas registradas após o Pitch
- `ANALISE-MONITORAMENTO-COMPLETO.md` — Estudo de viabilidade que originou o módulo de telemetria de hardware
- `GUIA-TESTES-VM.md` — Passo a passo prático para validar o sistema em VM (Docker, Nginx, PostgreSQL, JWT, agentes e Auditoria)
- `GUIA-FUNCIONALIDADES-MONITOR.pdf` — Guia visual anterior ao rebranding (referência ilustrada)
- `Documentacao_Inicial_Monitor.pdf` — Proposta acadêmica inicial do projeto
- `ESTRUTURA-PASTAS.md` — Este arquivo

---

## imgs/

Arquivos originais de identidade visual fornecidos para o projeto:
- `logo-principal.jpg` — Logotipo principal (utilizado em versão otimizada no login e sidebar expandida)
- `logo-mininalista.jpg` — Logotipo minimalista de origem (símbolo extraído sem o texto para o favicon e sidebar recolhida)

---

## src/

Código-fonte completo da aplicação, dividido em **back-end**, **testes**, **agente executável** e **front-end**.

---

### src/backend/Monitor.API/ — Back-end ASP.NET Core (.NET 10)

Projeto principal da API REST, desenvolvido em C# com ASP.NET Core, Entity Framework Core, SQLite (dev) e PostgreSQL (produção).

| Pasta | Descrição |
|---|---|
| `Controllers/` | Endpoints da API REST (`ServicosController`, `DashboardController`, `AlertasController`, `AuditoriaController`, `AuthController`, `MetricasController`, `UsuariosController`) |
| `Models/` | Entidades de domínio (`Servico`, `Verificacao`, `MetricaServidor`, `Alerta`, `Usuario`, `RegistroAuditoria`, `Enums`) |
| `DTOs/` | Data Transfer Objects (`Servicos`, `Verificacoes`, `Alertas`, `Auditoria`, `Auth`, `Metricas`, `Usuarios`, `Dashboard` e `MapeamentoExtensions`) |
| `Services/` | Regras de negócio (`ServicoService`, `DashboardService`, `AuditoriaService`), motor em `Services/Monitoramento/` (`MonitoramentoWorker`, `MonitoramentoService`, `VerificadorHttp`, `MonitoramentoOptions`) e JWT em `Services/Auth/` (`TokenService`, `JwtOptions`) |
| `Data/` | `MonitorDbContext` do Entity Framework Core com conversor global UTC |
| `Data/Configurations/` | Mapeamentos Fluent API (`Servico`, `Verificacao`, `MetricaServidor`, `Alerta`, `Usuario`, `RegistroAuditoria`) |
| `Migrations/` | 6 migrations do Entity Framework Core (`InitialCreate`, `AddAlertas`, `AddUsuarios`, `AddTelemetriaHardware`, `AddAgenteGpuEHeartbeat`, `AddAuditoria`) |
| `Infra/` | Extensões de DI/pipeline (`ConfiguracaoExtensions`) e `BancoDeDadosHealthCheck` |

---

### src/backend/Monitor.Tests/ — Testes Automatizados (xUnit)

Projeto com **35 testes automatizados** (unitários e de integração com `SQLite :memory:`), executados via `dotnet test` e automaticamente no CI (`.github/workflows/ci.yml`).

- `VerificadorHttpTests.cs`
- `MonitoramentoServiceTests.cs`
- `ServicoServiceTests.cs`
- `TokenServiceTests.cs`
- `MetricasControllerTests.cs`
- `UsuariosControllerTests.cs`
- `AuditoriaEAlertasTests.cs`
- `Helpers/BancoTesteHelper.cs`

---

### src/agent/Monitor.Agent/ — Agente Executável Windows (.NET 10)

Aplicação console compilável em executável único autônomo (`Monitor.Agent.exe`, gerado em `dist/`, ignorado no Git) para rodar no computador/servidor do cliente sem exigir instalação do runtime .NET.

| Arquivo | Descrição |
|---|---|
| `Program.cs` | Handshake obrigatório (`POST /api/agente/conectar`), envio periódico de telemetria e interceptação nativa Win32 (`SetConsoleCtrlHandler`) para desconexão imediata (`POST /api/agente/desconectar`) |
| `ColetorHardware.cs` | Coleta nativa de CPU (`GetSystemTimes`), GPU (`nvidia-smi` / WDDM 3D + Registro), RAM (`GlobalMemoryStatusEx`) e Disco (`DriveInfo`) |
| `AgenteConfig.cs` | Leitura e criação assistida do arquivo `agente.json` (`ApiUrl`, `Token`, `IntervaloSegundos`) |
| `Monitor.Agent.csproj` | Projeto `net10.0-windows` com suporte a `PublishSingleFile` e `SelfContained` |

---

### src/frontend/ — Front-end (HTML, CSS, JS ES Modules)

Interface web da plataforma com tema escuro institucional, sidebar retrátil e barra inferior responsiva no mobile.

| Pasta / Arquivo | Descrição |
|---|---|
| `index.html` | Redirecionamento inicial conforme sessão autenticada |
| `pages/` | `login.html`, `dashboard.html`, `servico.html`, `servico-form.html`, `usuarios.html`, `auditoria.html` |
| `css/` | `base.css` — sistema de design, componentes, layout responsivo, toasts e modais |
| `js/` | `api.js`, `auth.js`, `config.js`, `layout.js`, `utils.js`, `login.js`, `dashboard.js`, `servico-detalhe.js`, `servico-form.js`, `usuarios.js`, `auditoria.js` |
| `assets/` | `favicon.png` (símbolo minimalista sem texto) e `logo-principal.png` (logotipo otimizado para login e sidebar) |

---

## infra/ — Infraestrutura e Deploy

Configurações para execução e disponibilização da aplicação em ambiente de produção.

| Pasta | Descrição |
|---|---|
| `docker/` | `Dockerfile` multi-stage da API, `docker-compose.yml` (produção/homologação) e `docker-compose.dev.yml` |
| `nginx/` | `nginx.conf` — servidor de arquivos estáticos do front-end e proxy reverso para `/api` e `/health` |
| `scripts/` | `deploy.sh` (deploy Docker/Nginx), `agente-monitor.sh` (Mini-Agente Linux) e `agente-monitor.ps1` (Mini-Agente Windows PowerShell) |

---

## Mapeamento Escopo → Estrutura

| Componente | Pasta |
|---|---|
| API .NET / ASP.NET Core | `src/backend/Monitor.API/` |
| CRUD de serviços e Auditoria | `Controllers/` + `Services/` |
| Entidades e persistência | `Models/` + `Data/` + `Migrations/` |
| Motor de monitoramento | `Services/Monitoramento/` |
| Agente Executável Windows | `src/agent/Monitor.Agent/` |
| Testes automatizados e CI | `src/backend/Monitor.Tests/` + `.github/workflows/ci.yml` |
| Dashboard e interface web | `src/frontend/` |
| Docker / Nginx / Scripts | `infra/` |
