using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Controllers;
using Monitor.API.DTOs.Usuarios;
using Monitor.API.Models;
using Monitor.Tests.Helpers;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa o CRUD e as travas de segurança de gestão de usuários (exclusivo Admin).
/// </summary>
public class UsuariosControllerTests
{
    [Fact]
    public async Task Criar_DevePersistirComSenhaHasheadaPbkdf2_ERetornar201()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var hasher = new PasswordHasher<Usuario>();
        var controller = CriarController(banco, hasher, adminLogadoId: 1);

        // Act
        var resultado = await controller.Criar(new CriarUsuarioRequest
        {
            Nome = "Ana Operadora",
            Login = "Ana.NOC",
            Senha = "SenhaSegura123",
            Perfil = PerfilUsuario.Usuario
        }, CancellationToken.None);

        // Assert
        var created = Assert.IsType<CreatedResult>(resultado);
        var resp = Assert.IsType<UsuarioResponse>(created.Value);
        Assert.Equal("ana.noc", resp.Login);
        Assert.Equal(PerfilUsuario.Usuario, resp.Perfil);

        var salvo = await banco.Contexto.Usuarios.SingleAsync();
        Assert.NotEqual("SenhaSegura123", salvo.SenhaHash);
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(salvo, salvo.SenhaHash, "SenhaSegura123"));
    }

    [Fact]
    public async Task Criar_DeveRetornar409_QuandoLoginJaExistir()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var hasher = new PasswordHasher<Usuario>();
        banco.Contexto.Usuarios.Add(new Usuario { Nome = "Admin", Login = "admin", SenhaHash = "hash", Perfil = PerfilUsuario.Admin });
        await banco.Contexto.SaveChangesAsync();

        var controller = CriarController(banco, hasher, adminLogadoId: 1);

        // Act
        var resultado = await controller.Criar(new CriarUsuarioRequest
        {
            Nome = "Outro Admin",
            Login = "ADMIN",
            Senha = "OutraSenha123",
            Perfil = PerfilUsuario.Admin
        }, CancellationToken.None);

        // Assert
        var obj = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(StatusCodes.Status409Conflict, obj.StatusCode);
    }

    [Fact]
    public async Task AlterarAtivo_DeveRetornar400_QuandoAdminTentarDesativarPropriaConta()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var hasher = new PasswordHasher<Usuario>();
        var admin = new Usuario { Nome = "Admin", Login = "admin", SenhaHash = "hash", Perfil = PerfilUsuario.Admin, Ativo = true };
        banco.Contexto.Usuarios.Add(admin);
        await banco.Contexto.SaveChangesAsync();

        var controller = CriarController(banco, hasher, adminLogadoId: admin.Id);

        // Act
        var resultado = await controller.AlterarAtivo(admin.Id, new AlterarAtivoUsuarioRequest(false), CancellationToken.None);

        // Assert
        var obj = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(StatusCodes.Status400BadRequest, obj.StatusCode);
    }

    [Fact]
    public async Task RedefinirSenha_DeveAtualizarHashCorretamente()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var hasher = new PasswordHasher<Usuario>();
        var usuario = new Usuario { Nome = "Operador", Login = "operador", Perfil = PerfilUsuario.Usuario };
        usuario.SenhaHash = hasher.HashPassword(usuario, "antiga123");
        banco.Contexto.Usuarios.Add(usuario);
        await banco.Contexto.SaveChangesAsync();

        var controller = CriarController(banco, hasher, adminLogadoId: 99);

        // Act
        var resultado = await controller.RedefinirSenha(usuario.Id, new RedefinirSenhaRequest { NovaSenha = "novaSenha456" }, CancellationToken.None);

        // Assert
        Assert.IsType<NoContentResult>(resultado);
        var atualizado = await banco.Contexto.Usuarios.SingleAsync();
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(atualizado, atualizado.SenhaHash, "novaSenha456"));
    }

    private static UsuariosController CriarController(BancoTesteHelper banco, IPasswordHasher<Usuario> hasher, int adminLogadoId)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, adminLogadoId.ToString()),
            new Claim(ClaimTypes.Role, nameof(PerfilUsuario.Admin))
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
        };

        return new UsuariosController(banco.Contexto, hasher)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }
}
