using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Data;
using Monitor.API.DTOs.Auth;
using Monitor.API.Infra;
using Monitor.API.Models;
using Monitor.API.Services;
using Monitor.API.Services.Auth;

namespace Monitor.API.Controllers;

/// <summary>
/// Autenticação JWT e consulta do perfil autenticado (ADMIN vs USUÁRIO).
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public class AuthController(
    MonitorDbContext db,
    IPasswordHasher<Usuario> passwordHasher,
    ITokenService tokenService,
    IAuditoriaService? auditoria = null) : ControllerBase
{
    /// <summary>Autentica um usuário com PBKDF2 e retorna um JWT assinado.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ConfiguracaoExtensions.PoliticaRateLimitLogin)]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var loginNormalizado = request.Login.Trim().ToLowerInvariant();

        var usuario = await db.Usuarios
            .FirstOrDefaultAsync(u => u.Ativo && u.Login == loginNormalizado, ct);

        if (usuario is null)
            return CredenciaisInvalidas();

        var resultado = passwordHasher.VerifyHashedPassword(usuario, usuario.SenhaHash, request.Senha);
        if (resultado == PasswordVerificationResult.Failed)
            return CredenciaisInvalidas();

        // Atualiza o hash automaticamente se o algoritmo PBKDF2 evoluir de iterações.
        if (resultado == PasswordVerificationResult.SuccessRehashNeeded)
        {
            usuario.SenhaHash = passwordHasher.HashPassword(usuario, request.Senha);
            await db.SaveChangesAsync(ct);
        }

        var (token, expiraEm) = tokenService.GerarToken(usuario);
        var telasAutorizadas = ObterTelasAutorizadas(usuario.Perfil);

        if (auditoria is not null)
        {
            await auditoria.RegistrarParaUsuarioAsync(
                usuario, HttpContext, "Autenticacao", "LOGIN_REALIZADO",
                "Usuario", usuario.Id.ToString(), $"{usuario.Nome} (@{usuario.Login})",
                $"Login autenticado com perfil {usuario.Perfil}.", ct);
        }

        return Ok(new LoginResponse(
            usuario.Id,
            usuario.Nome,
            usuario.Login,
            usuario.Perfil,
            token,
            DateTime.UtcNow,
            expiraEm,
            telasAutorizadas));
    }

    /// <summary>Retorna os dados e o perfil do usuário autenticado pelo JWT atual.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<UsuarioAutenticadoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var idTexto = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idTexto, out var id))
            return Unauthorized();

        var usuario = await db.Usuarios.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id && u.Ativo, ct);

        if (usuario is null)
            return Unauthorized();

        return Ok(new UsuarioAutenticadoResponse(
            usuario.Id,
            usuario.Nome,
            usuario.Login,
            usuario.Perfil,
            ObterTelasAutorizadas(usuario.Perfil)));
    }

    private ObjectResult CredenciaisInvalidas() => Problem(
        statusCode: StatusCodes.Status401Unauthorized,
        title: "Credenciais inválidas",
        detail: "Usuário ou senha incorretos.");

    private static IReadOnlyList<string> ObterTelasAutorizadas(PerfilUsuario perfil) =>
        perfil == PerfilUsuario.Admin
            ? ["*"]
            : ["dashboard", "servicos", "alertas", "servico-detalhe"];
}
