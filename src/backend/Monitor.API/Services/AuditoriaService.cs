using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Data;
using Monitor.API.Models;

namespace Monitor.API.Services;

public interface IAuditoriaService
{
    Task RegistrarAsync(
        ClaimsPrincipal? usuario,
        HttpContext? httpContext,
        string categoria,
        string acao,
        string? entidadeTipo,
        string? entidadeId,
        string? entidadeNome,
        string detalhes,
        CancellationToken ct = default);

    Task RegistrarParaUsuarioAsync(
        Usuario usuario,
        HttpContext? httpContext,
        string categoria,
        string acao,
        string? entidadeTipo,
        string? entidadeId,
        string? entidadeNome,
        string detalhes,
        CancellationToken ct = default);
}

public class AuditoriaService(MonitorDbContext db) : IAuditoriaService
{
    public async Task RegistrarAsync(
        ClaimsPrincipal? usuario,
        HttpContext? httpContext,
        string categoria,
        string acao,
        string? entidadeTipo,
        string? entidadeId,
        string? entidadeNome,
        string detalhes,
        CancellationToken ct = default)
    {
        var idTexto = usuario?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? usuario?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        int? usuarioId = int.TryParse(idTexto, out var id) ? id : null;

        string? login = usuario?.FindFirstValue(JwtRegisteredClaimNames.UniqueName);
        string? nome = usuario?.FindFirstValue(ClaimTypes.Name);

        if (usuarioId.HasValue)
        {
            var conta = await db.Usuarios.AsNoTracking()
                .Where(u => u.Id == usuarioId.Value)
                .Select(u => new { u.Login, u.Nome })
                .FirstOrDefaultAsync(ct);

            if (conta is not null)
            {
                login = conta.Login;
                nome = conta.Nome;
            }
        }

        login ??= "sistema";
        nome ??= login;

        db.RegistrosAuditoria.Add(new RegistroAuditoria
        {
            UsuarioId = usuarioId,
            UsuarioLogin = Truncar(login, 60),
            UsuarioNome = Truncar(nome, 120),
            Categoria = Truncar(categoria, 40),
            Acao = Truncar(acao, 60),
            EntidadeTipo = entidadeTipo is null ? null : Truncar(entidadeTipo, 50),
            EntidadeId = entidadeId is null ? null : Truncar(entidadeId, 50),
            EntidadeNome = entidadeNome is null ? null : Truncar(entidadeNome, 150),
            Detalhes = Truncar(detalhes, 1000),
            IpOrigem = ObterIpOrigem(httpContext),
            CriadoEm = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
    }

    public async Task RegistrarParaUsuarioAsync(
        Usuario usuario,
        HttpContext? httpContext,
        string categoria,
        string acao,
        string? entidadeTipo,
        string? entidadeId,
        string? entidadeNome,
        string detalhes,
        CancellationToken ct = default)
    {
        db.RegistrosAuditoria.Add(new RegistroAuditoria
        {
            UsuarioId = usuario.Id,
            UsuarioLogin = Truncar(usuario.Login, 60),
            UsuarioNome = Truncar(usuario.Nome, 120),
            Categoria = Truncar(categoria, 40),
            Acao = Truncar(acao, 60),
            EntidadeTipo = entidadeTipo is null ? null : Truncar(entidadeTipo, 50),
            EntidadeId = entidadeId is null ? null : Truncar(entidadeId, 50),
            EntidadeNome = entidadeNome is null ? null : Truncar(entidadeNome, 150),
            Detalhes = Truncar(detalhes, 1000),
            IpOrigem = ObterIpOrigem(httpContext),
            CriadoEm = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
    }

    private static string? ObterIpOrigem(HttpContext? httpContext)
    {
        if (httpContext is null) return null;

        var forwarded = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var primeiro = forwarded.Split(',')[0].Trim();
            if (!string.IsNullOrWhiteSpace(primeiro))
                return Truncar(primeiro, 64);
        }

        var ip = httpContext.Connection.RemoteIpAddress?.ToString();
        return string.IsNullOrWhiteSpace(ip) ? null : Truncar(ip, 64);
    }

    private static string Truncar(string valor, int max) =>
        valor.Length <= max ? valor : valor[..max];
}
