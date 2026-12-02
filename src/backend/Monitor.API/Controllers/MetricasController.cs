using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Data;
using Monitor.API.DTOs.Metricas;
using Monitor.API.Models;

namespace Monitor.API.Controllers;

/// <summary>
/// Recepção de telemetria de hardware (CPU, RAM e Disco) via Mini-Agente
/// e consulta de séries temporais pelo Dashboard.
/// </summary>
[ApiController]
[Produces("application/json")]
public class MetricasController(MonitorDbContext db, ILogger<MetricasController> logger) : ControllerBase
{
    public const string CabecalhoAgenteToken = "X-Agent-Token";

    private const double LimiteAlertaCpu = 90.0;
    private const double LimiteAlertaRam = 90.0;
    private const double LimiteAlertaDisco = 95.0;

    /// <summary>
    /// Recebe uma leitura de CPU, RAM e Disco enviada pelo Mini-Agente na VM.
    /// Autenticado via header X-Agent-Token (API Key única do serviço).
    /// </summary>
    [HttpPost("api/metricas")]
    [AllowAnonymous]
    [ProducesResponseType<MetricaServidorResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Registrar([FromBody] EnviarTelemetriaRequest request, CancellationToken ct)
    {
        if (!Request.Headers.TryGetValue(CabecalhoAgenteToken, out var tokenValores)
            || string.IsNullOrWhiteSpace(tokenValores.FirstOrDefault()))
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Token do agente ausente",
                detail: $"Envie o cabeçalho '{CabecalhoAgenteToken}' com a API Key do serviço.");
        }

        var token = tokenValores.First()!.Trim();
        var servico = await db.Servicos.FirstOrDefaultAsync(s => s.AgenteToken == token, ct);
        if (servico is null)
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Token do agente inválido",
                detail: "Nenhum serviço cadastrado corresponde ao X-Agent-Token informado.");
        }

        var agora = DateTime.UtcNow;
        var metrica = new MetricaServidor
        {
            ServicoId = servico.Id,
            CpuPercentual = Math.Round(request.CpuPercentual, 1),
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

        // Alerta preditivo quando CPU/RAM/Disco ultrapassa limiar crítico (sem duplicar alerta aberto)
        await AvaliarAlertaPreventivoAsync(servico, metrica, agora, ct);

        await db.SaveChangesAsync(ct);

        logger.LogDebug(
            "Telemetria recebida de {Servico}: CPU={Cpu}%, RAM={Ram}%, Disco={Disco}%",
            servico.Nome, metrica.CpuPercentual, metrica.RamPercentual, metrica.DiscoPercentual);

        return Created($"/api/servicos/{servico.Id}/telemetria", ParaResponse(metrica));
    }

    /// <summary>
    /// Retorna a última leitura e o histórico recente de CPU, RAM e Disco de um serviço.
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
        // Considera o agente ativo se enviou leitura nos últimos 3 minutos.
        var agenteAtivo = ultima is not null && (DateTime.UtcNow - ultima.ColetadoEm) <= TimeSpan.FromMinutes(3);

        return Ok(new TelemetriaResumoResponse(
            servicoId,
            agenteAtivo,
            ultima is null ? null : ParaResponse(ultima),
            leituras.Select(ParaResponse).ToList()));
    }

    /// <summary>
    /// Consulta a API Key (X-Agent-Token) do serviço para configurar o Mini-Agente na VM (exclusivo Admin).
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

        return Ok(new AgenteTokenResponse(servico.Id, servico.AgenteToken));
    }

    private async Task AvaliarAlertaPreventivoAsync(
        Servico servico, MetricaServidor m, DateTime agora, CancellationToken ct)
    {
        var problemas = new List<string>();
        if (m.CpuPercentual >= LimiteAlertaCpu) problemas.Add($"CPU em {m.CpuPercentual}%");
        if (m.RamPercentual >= LimiteAlertaRam) problemas.Add($"RAM em {m.RamPercentual}%");
        if (m.DiscoPercentual >= LimiteAlertaDisco) problemas.Add($"Disco em {m.DiscoPercentual}%");

        if (problemas.Count == 0)
        {
            // Se todos os recursos voltaram ao normal, resolve automaticamente alertas de hardware pendentes.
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

        // Evita flood de alertas: só cria novo alerta de hardware se não houver um pendente nos últimos 15 min.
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
