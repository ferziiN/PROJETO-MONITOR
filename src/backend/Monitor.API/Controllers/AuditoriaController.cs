using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Data;
using Monitor.API.DTOs.Auditoria;
using Monitor.API.Models;

namespace Monitor.API.Controllers;

/// <summary>
/// Consulta de registros de auditoria — exclusivo para administradores (ADMIN).
/// Permite rastrear alertas excluídos, serviços cadastrados/editados/removidos por usuário,
/// gestão de usuários, rotação de tokens e logins.
/// </summary>
[ApiController]
[Authorize(Roles = nameof(PerfilUsuario.Admin))]
[Route("api/auditoria")]
[Produces("application/json")]
public class AuditoriaController(MonitorDbContext db) : ControllerBase
{
    /// <summary>Lista registros de auditoria com resumo e filtros opcionais.</summary>
    [HttpGet]
    [ProducesResponseType<AuditoriaConsultaResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(
        [FromQuery] string? categoria = null,
        [FromQuery] string? busca = null,
        [FromQuery] int limite = 150,
        CancellationToken ct = default)
    {
        var baseQuery = db.RegistrosAuditoria.AsNoTracking();

        var inicioHojeUtc = DateTime.UtcNow.Date;
        var totalRegistros = await baseQuery.CountAsync(ct);
        var alertasExcluidos = await baseQuery.CountAsync(
            r => r.Acao == "ALERTA_EXCLUIDO" || r.Acao == "ALERTAS_LIMPOS", ct);
        var servicosCadastrados = await baseQuery.CountAsync(
            r => r.Acao == "SERVICO_CRIADO", ct);
        var eventosHoje = await baseQuery.CountAsync(
            r => r.CriadoEm >= inicioHojeUtc, ct);

        var query = baseQuery;

        if (!string.IsNullOrWhiteSpace(categoria))
        {
            var cat = categoria.Trim();
            query = query.Where(r => r.Categoria == cat);
        }

        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim().ToLower();
            query = query.Where(r =>
                r.UsuarioLogin.ToLower().Contains(termo)
                || r.UsuarioNome.ToLower().Contains(termo)
                || r.Acao.ToLower().Contains(termo)
                || (r.EntidadeNome != null && r.EntidadeNome.ToLower().Contains(termo))
                || r.Detalhes.ToLower().Contains(termo));
        }

        var registros = await query
            .OrderByDescending(r => r.CriadoEm)
            .ThenByDescending(r => r.Id)
            .Take(Math.Clamp(limite, 1, 500))
            .Select(r => new RegistroAuditoriaResponse(
                r.Id,
                r.UsuarioId,
                r.UsuarioLogin,
                r.UsuarioNome,
                r.Categoria,
                r.Acao,
                r.EntidadeTipo,
                r.EntidadeId,
                r.EntidadeNome,
                r.Detalhes,
                r.IpOrigem,
                r.CriadoEm))
            .ToListAsync(ct);

        return Ok(new AuditoriaConsultaResponse(
            totalRegistros,
            alertasExcluidos,
            servicosCadastrados,
            eventosHoje,
            registros));
    }
}
