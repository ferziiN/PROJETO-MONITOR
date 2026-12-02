using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Data;
using Monitor.API.DTOs;
using Monitor.API.DTOs.Alertas;
using Monitor.API.Models;
using Monitor.API.Services;

namespace Monitor.API.Controllers;

/// <summary>
/// Consulta, reconhecimento e limpeza/exclusão de alertas gerados pelo monitoramento.
/// Todas as ações de modificação/exclusão são registradas na auditoria.
/// </summary>
[ApiController]
[Authorize]
[Route("api/alertas")]
[Produces("application/json")]
public class AlertasController(
    MonitorDbContext db,
    IAuditoriaService auditoria) : ControllerBase
{
    /// <summary>Lista os alertas mais recentes (filtros opcionais por serviço e reconhecimento).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AlertaResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(
        [FromQuery] int? servicoId = null,
        [FromQuery] bool? apenasNaoReconhecidos = null,
        [FromQuery] int limite = 50,
        CancellationToken ct = default)
    {
        var query = db.Alertas.AsNoTracking().Include(a => a.Servico).AsQueryable();

        if (servicoId.HasValue)
            query = query.Where(a => a.ServicoId == servicoId.Value);

        if (apenasNaoReconhecidos == true)
            query = query.Where(a => !a.Reconhecido);

        var alertas = await query
            .OrderBy(a => a.Reconhecido)
            .ThenByDescending(a => a.CriadoEm)
            .Take(Math.Clamp(limite, 1, 200))
            .ToListAsync(ct);

        return Ok(alertas.Select(a => a.ParaResponse()).ToList());
    }

    /// <summary>Marca um alerta específico como reconhecido pelo operador (Admin).</summary>
    [HttpPatch("{id:long}/reconhecer")]
    [Authorize(Roles = nameof(PerfilUsuario.Admin))]
    [ProducesResponseType<AlertaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reconhecer(long id, CancellationToken ct)
    {
        var alerta = await db.Alertas.Include(a => a.Servico).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (alerta is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Alerta não encontrado",
                detail: $"Não existe alerta com o ID {id}.");
        }

        alerta.Reconhecido = true;
        await db.SaveChangesAsync(ct);

        await auditoria.RegistrarAsync(
            User, HttpContext, "Alertas", "ALERTA_RECONHECIDO",
            "Alerta", alerta.Id.ToString(), alerta.Servico?.Nome,
            $"Alerta reconhecido ({alerta.Tipo}): {alerta.Mensagem}", ct);

        return Ok(alerta.ParaResponse());
    }

    /// <summary>Marca todos os alertas pendentes como reconhecidos (Admin).</summary>
    [HttpPost("reconhecer-todos")]
    [Authorize(Roles = nameof(PerfilUsuario.Admin))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ReconhecerTodos([FromQuery] int? servicoId = null, CancellationToken ct = default)
    {
        var query = db.Alertas.Where(a => !a.Reconhecido);
        if (servicoId.HasValue)
            query = query.Where(a => a.ServicoId == servicoId.Value);

        var afetados = await query.ExecuteUpdateAsync(s => s.SetProperty(a => a.Reconhecido, true), ct);

        if (afetados > 0)
        {
            await auditoria.RegistrarAsync(
                User, HttpContext, "Alertas", "ALERTAS_RECONHECIDOS",
                "Alerta", servicoId?.ToString(), servicoId.HasValue ? $"Serviço #{servicoId}" : "Central de Alertas",
                $"{afetados} alerta(s) pendente(s) marcado(s) como reconhecido(s).", ct);
        }

        return NoContent();
    }

    /// <summary>Remove um alerta específico da central de alertas e registra na auditoria (Admin).</summary>
    [HttpDelete("{id:long}")]
    [Authorize(Roles = nameof(PerfilUsuario.Admin))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Excluir(long id, CancellationToken ct)
    {
        var alerta = await db.Alertas.Include(a => a.Servico).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (alerta is null)
        {
            return Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Alerta não encontrado",
                detail: $"Não existe alerta com o ID {id}.");
        }

        var nomeServico = alerta.Servico?.Nome ?? $"Serviço #{alerta.ServicoId}";
        var detalhes = $"Alerta excluído ({alerta.Tipo}, criado em {alerta.CriadoEm:dd/MM/yyyy HH:mm} UTC): {alerta.Mensagem}";

        db.Alertas.Remove(alerta);
        await db.SaveChangesAsync(ct);

        await auditoria.RegistrarAsync(
            User, HttpContext, "Alertas", "ALERTA_EXCLUIDO",
            "Alerta", id.ToString(), nomeServico, detalhes, ct);

        return NoContent();
    }

    /// <summary>Limpa todos os alertas da central (ou de um serviço específico) e registra na auditoria (Admin).</summary>
    [HttpDelete]
    [Authorize(Roles = nameof(PerfilUsuario.Admin))]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> LimparTodos([FromQuery] int? servicoId = null, CancellationToken ct = default)
    {
        var query = db.Alertas.Include(a => a.Servico).AsQueryable();
        if (servicoId.HasValue)
            query = query.Where(a => a.ServicoId == servicoId.Value);

        var alertas = await query.OrderByDescending(a => a.CriadoEm).ToListAsync(ct);
        if (alertas.Count == 0)
            return Ok(new { removidos = 0 });

        var resumoMensagens = string.Join(" | ", alertas.Take(5).Select(a => a.Mensagem));
        var complemento = alertas.Count > 5 ? $" (+{alertas.Count - 5} outro(s))" : "";
        var detalhes = $"{alertas.Count} alerta(s) excluído(s) da central: {resumoMensagens}{complemento}";

        db.Alertas.RemoveRange(alertas);
        await db.SaveChangesAsync(ct);

        await auditoria.RegistrarAsync(
            User, HttpContext, "Alertas", "ALERTAS_LIMPOS",
            "Alerta", servicoId?.ToString(),
            servicoId.HasValue ? alertas[0].Servico?.Nome ?? $"Serviço #{servicoId}" : "Central de Alertas",
            detalhes, ct);

        return Ok(new { removidos = alertas.Count });
    }
}
