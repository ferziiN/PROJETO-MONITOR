using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Monitor.API.Data;
using Monitor.API.DTOs.Metricas;
using Monitor.API.Models;
using Monitor.API.Services;
using Monitor.API.Services.Monitoramento;

namespace Monitor.API.Controllers;

/// <summary>
/// Ciclo de vida do Agente executável (conectar/desconectar), recepção de telemetria
/// (CPU, GPU, RAM, Disco e rede) e consulta de séries temporais pelo Dashboard.
/// </summary>
[ApiController]
[Produces("application/json")]
public class MetricasController(
    MonitorDbContext db,
    IOptions<MonitoramentoOptions> opcoesMonitoramento,
    ILogger<MetricasController> logger,
    IAuditoriaService? auditoria = null) : ControllerBase
{
    public const string CabecalhoAgenteToken = "X-Agent-Token";

    private const double LimiteAlertaCpu = 90.0;
    private const double LimiteAlertaGpu = 95.0;
    private const double LimiteAlertaRam = 90.0;
    private const double LimiteAlertaDisco = 95.0;

    /// <summary>
    /// Handshake inicial do Monitor.Agent.exe: valida se o servidor está cadastrado pelo X-Agent-Token,
    /// ativa o modo agente e marca o servidor como ONLINE imediatamente.
    /// </summary>
    [HttpPost("api/agente/conectar")]
    [AllowAnonymous]
    [ProducesResponseType<ConectarAgenteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ConectarAgente(CancellationToken ct)
    {
        var (servico, erro) = await AutenticarAgenteAsync(ct);
        if (erro is not null) return erro;

        var agora = DateTime.UtcNow;
        var statusAnterior = servico!.StatusAtual;

        servico.UsaAgenteParaStatus = true;
        servico.StatusAtual = StatusServico.Online;
        servico.UltimaVerificacaoEm = agora;
        servico.UltimoHeartbeatAgenteEm = agora;
        servico.ProximaVerificacaoEm = null;

        db.Verificacoes.Add(new Verificacao
        {
            ServicoId = servico.Id,
            Status = StatusServico.Online,
            TempoRespostaMs = 1,
            CodigoHttp = 200,
            VerificadoEm = agora
        });

        if (statusAnterior is StatusServico.Offline or StatusServico.Atencao)
        {
            var pendentes = await db.Alertas
                .Where(a => a.ServicoId == servico.Id && a.ResolvidoEm == null && a.Tipo != TipoAlerta.Hardware)
                .ToListAsync(ct);

            foreach (var p in pendentes)
            {
                p.ResolvidoEm = agora;
                p.Reconhecido = true;
            }

            db.Alertas.Add(new Alerta
            {
                ServicoId = servico.Id,
                Tipo = TipoAlerta.Recuperacao,
                StatusAnterior = statusAnterior,
                StatusNovo = StatusServico.Online,
                Mensagem = $"[{servico.Nome}] Agente conectado — Servidor ONLINE.",
                Reconhecido = true,
                CriadoEm = agora,
                ResolvidoEm = agora
            });
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Agente conectado ao serviço {Nome} (ID {Id}).", servico.Nome, servico.Id);

        return Ok(new ConectarAgenteResponse(
            servico.Id,
            servico.Nome,
            Math.Clamp(servico.IntervaloSegundos, 5, 60),
            agora));
    }

    /// <summary>
    /// Encerramento gracioso do Monitor.Agent.exe: marca o servidor como OFFLINE imediatamente
    /// e gera o alerta de indisponibilidade.
    /// </summary>
    [HttpPost("api/agente/desconectar")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DesconectarAgente(CancellationToken ct)
    {
        var (servico, erro) = await AutenticarAgenteAsync(ct);
        if (erro is not null) return erro;

        var agora = DateTime.UtcNow;
        var statusAnterior = servico!.StatusAtual;

        servico.StatusAtual = StatusServico.Offline;
        servico.UltimoTempoRespostaMs = null;
        servico.UltimaVerificacaoEm = agora;
        servico.UltimoHeartbeatAgenteEm = null;

        const string motivo = "Agente encerrado no servidor monitorado.";

        db.Verificacoes.Add(new Verificacao
        {
            ServicoId = servico.Id,
            Status = StatusServico.Offline,
            TempoRespostaMs = null,
            CodigoHttp = null,
            MensagemErro = motivo,
            VerificadoEm = agora
        });

        if (statusAnterior != StatusServico.Offline)
        {
            db.Alertas.Add(new Alerta
            {
                ServicoId = servico.Id,
                Tipo = TipoAlerta.Indisponibilidade,
                StatusAnterior = statusAnterior,
                StatusNovo = StatusServico.Offline,
                Mensagem = $"[{servico.Nome}] Ficou OFFLINE — {motivo}",
                Reconhecido = false,
                CriadoEm = agora
            });
        }

        await db.SaveChangesAsync(ct);
        logger.LogWarning("Agente desconectado do serviço {Nome} (ID {Id}) -> OFFLINE.", servico.Nome, servico.Id);
        return NoContent();
    }

    /// <summary>
    /// Recebe uma leitura de CPU, GPU, RAM, Disco e latência de rede enviada pelo agente.
    /// Autenticado via header X-Agent-Token (API Key única do serviço).
    /// </summary>
    [HttpPost("api/metricas")]
    [AllowAnonymous]
    [ProducesResponseType<MetricaServidorResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Registrar([FromBody] EnviarTelemetriaRequest request, CancellationToken ct)
    {
        var (servico, erro) = await AutenticarAgenteAsync(ct);
        if (erro is not null) return erro;

        var agora = DateTime.UtcNow;
        var metrica = new MetricaServidor
        {
            ServicoId = servico!.Id,
            CpuPercentual = Math.Round(request.CpuPercentual, 1),
            GpuPercentual = request.GpuPercentual.HasValue ? Math.Round(request.GpuPercentual.Value, 1) : null,
            GpuNome = request.GpuNome?.Trim(),
            RamPercentual = Math.Round(request.RamPercentual, 1),
            DiscoPercentual = Math.Round(request.DiscoPercentual, 1),
            RamUsadaMb = request.RamUsadaMb.HasValue ? Math.Round(request.RamUsadaMb.Value, 1) : null,
            RamTotalMb = request.RamTotalMb.HasValue ? Math.Round(request.RamTotalMb.Value, 1) : null,
            DiscoUsadoGb = request.DiscoUsadoGb.HasValue ? Math.Round(request.DiscoUsadoGb.Value, 2) : null,
            DiscoTotalGb = request.DiscoTotalGb.HasValue ? Math.Round(request.DiscoTotalGb.Value, 2) : null,
            Hostname = request.Hostname?.Trim(),
            SistemaOperacional = request.SistemaOperacional?.Trim(),
            ColetadoEm = agora
        };

        db.MetricasServidor.Add(metrica);

        // Quando o serviço é gerenciado pelo Monitor.Agent.exe, o envio de telemetria também renova o status Online + latência!
        if (servico.UsaAgenteParaStatus)
        {
            var latencia = request.LatenciaRedeMs;
            var limiteAtencao = opcoesMonitoramento.Value.LimiteAtencaoMs;
            var novoStatus = latencia.HasValue && latencia.Value > limiteAtencao
                ? StatusServico.Atencao
                : StatusServico.Online;

            servico.StatusAtual = novoStatus;
            servico.UltimoTempoRespostaMs = latencia;
            servico.UltimaVerificacaoEm = agora;
            servico.UltimoHeartbeatAgenteEm = agora;

            db.Verificacoes.Add(new Verificacao
            {
                ServicoId = servico.Id,
                Status = novoStatus,
                TempoRespostaMs = latencia,
                CodigoHttp = 200,
                MensagemErro = novoStatus == StatusServico.Atencao
                    ? $"Latência do agente acima do limite ({limiteAtencao} ms)."
                    : null,
                VerificadoEm = agora
            });
        }

        // Alerta preditivo de hardware (CPU, GPU, RAM, Disco)
        await AvaliarAlertaPreventivoAsync(servico, metrica, agora, ct);

        await db.SaveChangesAsync(ct);

        logger.LogDebug(
            "Telemetria recebida de {Servico}: CPU={Cpu}%, GPU={Gpu}%, RAM={Ram}%, Disco={Disco}%",
            servico.Nome, metrica.CpuPercentual, metrica.GpuPercentual, metrica.RamPercentual, metrica.DiscoPercentual);

        return Created($"/api/servicos/{servico.Id}/telemetria", ParaResponse(metrica));
    }

    /// <summary>
    /// Retorna a última leitura e o histórico recente de CPU, GPU, RAM e Disco de um serviço.
    /// </summary>
    [HttpGet("api/servicos/{servicoId:int}/telemetria")]
    [Authorize]
    [ProducesResponseType<TelemetriaResumoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ObterPorServico(int servicoId, [FromQuery] int limite = 40, CancellationToken ct = default)
    {
        if (!await db.Servicos.AnyAsync(s => s.Id == servicoId, ct))
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Serviço não encontrado",
                detail: $"Não existe serviço com o ID {servicoId}.");
        }

        var leituras = await db.MetricasServidor.AsNoTracking()
            .Where(m => m.ServicoId == servicoId)
            .OrderByDescending(m => m.ColetadoEm)
            .Take(Math.Clamp(limite, 1, 200))
            .ToListAsync(ct);

        var ultima = leituras.FirstOrDefault();
        var servico = await db.Servicos.AsNoTracking().FirstAsync(s => s.Id == servicoId, ct);

        // Agente ativo se enviou leitura nos últimos 3 min E (se estiver em modo agente) não foi desconectado.
        var recente = ultima is not null && (DateTime.UtcNow - ultima.ColetadoEm) <= TimeSpan.FromMinutes(3);
        var agenteAtivo = recente && (!servico.UsaAgenteParaStatus || servico.UltimoHeartbeatAgenteEm is not null);

        return Ok(new TelemetriaResumoResponse(
            servicoId,
            agenteAtivo,
            ultima is null ? null : ParaResponse(ultima),
            leituras.Select(ParaResponse).ToList()));
    }

    /// <summary>
    /// Consulta a API Key (X-Agent-Token) do serviço para configurar o Agente (exclusivo Admin).
    /// </summary>
    [HttpGet("api/servicos/{servicoId:int}/agente-token")]
    [Authorize(Roles = nameof(PerfilUsuario.Admin))]
    [ProducesResponseType<AgenteTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ObterToken(int servicoId, CancellationToken ct)
    {
        var servico = await db.Servicos.AsNoTracking().FirstOrDefaultAsync(s => s.Id == servicoId, ct);
        if (servico is null)
            return NotFound();

        return Ok(new AgenteTokenResponse(servico.Id, servico.AgenteToken));
    }

    /// <summary>
    /// Rotaciona (gera um novo) X-Agent-Token para o serviço (exclusivo Admin).
    /// </summary>
    [HttpPost("api/servicos/{servicoId:int}/agente-token/rotacionar")]
    [Authorize(Roles = nameof(PerfilUsuario.Admin))]
    [ProducesResponseType<AgenteTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RotacionarToken(int servicoId, CancellationToken ct)
    {
        var servico = await db.Servicos.FirstOrDefaultAsync(s => s.Id == servicoId, ct);
        if (servico is null)
            return NotFound();

        servico.AgenteToken = Servico.GerarAgenteToken();
        await db.SaveChangesAsync(ct);

        if (auditoria is not null)
        {
            await auditoria.RegistrarAsync(
                User, HttpContext, "Agente", "AGENTE_TOKEN_ROTACIONADO",
                "Servico", servico.Id.ToString(), servico.Nome,
                $"Token X-Agent-Token rotacionado para o serviço {servico.Nome}.", ct);
        }

        return Ok(new AgenteTokenResponse(servico.Id, servico.AgenteToken));
    }

    private async Task<(Servico? Servico, IActionResult? Erro)> AutenticarAgenteAsync(CancellationToken ct)
    {
        if (!Request.Headers.TryGetValue(CabecalhoAgenteToken, out var tokenValores)
            || string.IsNullOrWhiteSpace(tokenValores.FirstOrDefault()))
        {
            return (null, Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Token do agente ausente",
                detail: $"Envie o cabeçalho '{CabecalhoAgenteToken}' com a API Key do serviço."));
        }

        var token = tokenValores.First()!.Trim();
        var servico = await db.Servicos.FirstOrDefaultAsync(s => s.AgenteToken == token, ct);
        if (servico is null)
        {
            return (null, Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Servidor não cadastrado ou token inválido",
                detail: "Nenhum serviço cadastrado corresponde ao X-Agent-Token informado."));
        }

        return (servico, null);
    }

    private async Task AvaliarAlertaPreventivoAsync(
        Servico servico, MetricaServidor m, DateTime agora, CancellationToken ct)
    {
        var problemas = new List<string>();
        if (m.CpuPercentual >= LimiteAlertaCpu) problemas.Add($"CPU em {m.CpuPercentual}%");
        if (m.GpuPercentual >= LimiteAlertaGpu) problemas.Add($"GPU em {m.GpuPercentual}%");
        if (m.RamPercentual >= LimiteAlertaRam) problemas.Add($"RAM em {m.RamPercentual}%");
        if (m.DiscoPercentual >= LimiteAlertaDisco) problemas.Add($"Disco em {m.DiscoPercentual}%");

        if (problemas.Count == 0)
        {
            var pendentesHw = await db.Alertas
                .Where(a => a.ServicoId == servico.Id && a.Tipo == TipoAlerta.Hardware && a.ResolvidoEm == null)
                .ToListAsync(ct);

            foreach (var p in pendentesHw)
            {
                p.ResolvidoEm = agora;
                p.Reconhecido = true;
            }
            return;
        }

        var janela = agora.AddMinutes(-15);
        var jaAlertado = await db.Alertas.AnyAsync(
            a => a.ServicoId == servico.Id && !a.Reconhecido && a.Tipo == TipoAlerta.Hardware && a.CriadoEm >= janela, ct);

        if (jaAlertado) return;

        db.Alertas.Add(new Alerta
        {
            ServicoId = servico.Id,
            Tipo = TipoAlerta.Hardware,
            StatusAnterior = servico.StatusAtual,
            StatusNovo = StatusServico.Atencao,
            Mensagem = $"[{servico.Nome}] Alerta preventivo de hardware — {string.Join(", ", problemas)}.",
            Reconhecido = false,
            CriadoEm = agora
        });
    }

    private static MetricaServidorResponse ParaResponse(MetricaServidor m) => new(
        m.Id,
        m.ServicoId,
        m.CpuPercentual,
        m.GpuPercentual,
        m.GpuNome,
        m.RamPercentual,
        m.DiscoPercentual,
        m.RamUsadaMb,
        m.RamTotalMb,
        m.DiscoUsadoGb,
        m.DiscoTotalGb,
        m.Hostname,
        m.SistemaOperacional,
        m.ColetadoEm);
}
