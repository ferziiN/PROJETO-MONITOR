using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Data;
using Monitor.API.DTOs.Usuarios;
using Monitor.API.Models;
using Monitor.API.Services;

namespace Monitor.API.Controllers;

/// <summary>
/// Gestão de usuários e perfis de acesso — exclusivo para administradores (ADMIN).
/// </summary>
[ApiController]
[Authorize(Roles = nameof(PerfilUsuario.Admin))]
[Route("api/usuarios")]
[Produces("application/json")]
public class UsuariosController(
    MonitorDbContext db,
    IPasswordHasher<Usuario> passwordHasher,
    IAuditoriaService? auditoria = null) : ControllerBase
{
    /// <summary>Lista todas as contas cadastradas.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UsuarioResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(CancellationToken ct)
    {
        var usuarios = await db.Usuarios.AsNoTracking()
            .OrderBy(u => u.Nome)
            .Select(u => new UsuarioResponse(u.Id, u.Nome, u.Login, u.Perfil, u.Ativo, u.CriadoEm))
            .ToListAsync(ct);

        return Ok(usuarios);
    }

    /// <summary>Cadastra um novo usuário com senha protegida por PBKDF2.</summary>
    [HttpPost]
    [ProducesResponseType<UsuarioResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Criar([FromBody] CriarUsuarioRequest request, CancellationToken ct)
    {
        var loginNormalizado = request.Login.Trim().ToLowerInvariant();
        if (await db.Usuarios.AnyAsync(u => u.Login == loginNormalizado, ct))
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Login já cadastrado",
                detail: $"Já existe um usuário com o login '{loginNormalizado}'.");
        }

        var usuario = new Usuario
        {
            Nome = request.Nome.Trim(),
            Login = loginNormalizado,
            Perfil = request.Perfil,
            Ativo = true,
            CriadoEm = DateTime.UtcNow
        };
        usuario.SenhaHash = passwordHasher.HashPassword(usuario, request.Senha);

        db.Usuarios.Add(usuario);
        await db.SaveChangesAsync(ct);

        if (auditoria is not null)
        {
            await auditoria.RegistrarAsync(
                User, HttpContext, "Usuarios", "USUARIO_CRIADO",
                "Usuario", usuario.Id.ToString(), $"{usuario.Nome} (@{usuario.Login})",
                $"Conta criada com perfil {usuario.Perfil}.", ct);
        }

        var resp = ParaResponse(usuario);
        return Created($"/api/usuarios/{usuario.Id}", resp);
    }

    /// <summary>Ativa ou desativa a conta de um usuário (impede desativar a própria conta).</summary>
    [HttpPatch("{id:int}/ativo")]
    [ProducesResponseType<UsuarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AlterarAtivo(int id, [FromBody] AlterarAtivoUsuarioRequest request, CancellationToken ct)
    {
        if (!request.Ativo && ObterUsuarioLogadoId() == id)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Operação não permitida",
                detail: "Você não pode desativar a própria conta de administrador.");
        }

        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (usuario is null) return UsuarioNaoEncontrado(id);

        usuario.Ativo = request.Ativo;
        await db.SaveChangesAsync(ct);

        if (auditoria is not null)
        {
            await auditoria.RegistrarAsync(
                User, HttpContext, "Usuarios", "USUARIO_ATIVO_ALTERADO",
                "Usuario", usuario.Id.ToString(), $"{usuario.Nome} (@{usuario.Login})",
                request.Ativo ? "Conta ativada." : "Conta desativada.", ct);
        }

        return Ok(ParaResponse(usuario));
    }

    /// <summary>Altera o perfil de um usuário (Admin / Usuario).</summary>
    [HttpPatch("{id:int}/perfil")]
    [ProducesResponseType<UsuarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AlterarPerfil(int id, [FromBody] AlterarPerfilUsuarioRequest request, CancellationToken ct)
    {
        if (request.Perfil != PerfilUsuario.Admin && ObterUsuarioLogadoId() == id)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Operação não permitida",
                detail: "Você não pode remover o próprio perfil de administrador.");
        }

        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (usuario is null) return UsuarioNaoEncontrado(id);

        var perfilAnterior = usuario.Perfil;
        usuario.Perfil = request.Perfil;
        await db.SaveChangesAsync(ct);

        if (auditoria is not null)
        {
            await auditoria.RegistrarAsync(
                User, HttpContext, "Usuarios", "USUARIO_PERFIL_ALTERADO",
                "Usuario", usuario.Id.ToString(), $"{usuario.Nome} (@{usuario.Login})",
                $"Perfil alterado de {perfilAnterior} para {usuario.Perfil}.", ct);
        }

        return Ok(ParaResponse(usuario));
    }

    /// <summary>Redefine a senha de um usuário.</summary>
    [HttpPatch("{id:int}/senha")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RedefinirSenha(int id, [FromBody] RedefinirSenhaRequest request, CancellationToken ct)
    {
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (usuario is null) return UsuarioNaoEncontrado(id);

        usuario.SenhaHash = passwordHasher.HashPassword(usuario, request.NovaSenha);
        await db.SaveChangesAsync(ct);

        if (auditoria is not null)
        {
            await auditoria.RegistrarAsync(
                User, HttpContext, "Usuarios", "USUARIO_SENHA_REDEFINIDA",
                "Usuario", usuario.Id.ToString(), $"{usuario.Nome} (@{usuario.Login})",
                "Senha redefinida por administrador.", ct);
        }

        return NoContent();
    }

    private int? ObterUsuarioLogadoId()
    {
        var idTexto = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(idTexto, out var id) ? id : null;
    }

    private ObjectResult UsuarioNaoEncontrado(int id) => Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Usuário não encontrado",
        detail: $"Não existe usuário com o ID {id}.");

    private static UsuarioResponse ParaResponse(Usuario u) =>
        new(u.Id, u.Nome, u.Login, u.Perfil, u.Ativo, u.CriadoEm);
}
