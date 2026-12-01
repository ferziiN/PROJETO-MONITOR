using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Monitor.API.Models;
using Monitor.API.Services.Auth;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa a emissão e a estrutura dos tokens JWT assinados (claims de perfil, emissor e validade).
/// </summary>
public class TokenServiceTests
{
    [Fact]
    public void GerarToken_DeveEmitirJwtAssinadoComRoleEClaimsCorretas()
    {
        // Arrange
        var opcoes = Options.Create(new JwtOptions
        {
            ChaveSecreta = "ChaveDeTesteUnitarioSuperSeguraComMaisDe32Caracteres!",
            Emissor = "Monitor.API",
            Audiencia = "Monitor.Frontend",
            ExpiracaoMinutos = 120
        });
        var sut = new TokenService(opcoes);
        var admin = new Usuario
        {
            Id = 7,
            Nome = "Carlos Eduardo",
            Login = "admin",
            Perfil = PerfilUsuario.Admin
        };

        // Act
        var (token, expiraEm) = sut.GerarToken(admin);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        // Assert
        Assert.Equal(3, token.Split('.').Length);
        Assert.Equal("Monitor.API", jwt.Issuer);
        Assert.Contains("Monitor.Frontend", jwt.Audiences);
        Assert.Equal("Admin", jwt.Claims.First(c => c.Type == ClaimTypes.Role).Value);
        Assert.Equal("admin", jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.UniqueName).Value);
        Assert.True(expiraEm > DateTime.UtcNow.AddMinutes(115));
    }

    [Fact]
    public void GerarToken_DeveLancarExcecao_QuandoChaveForMuitoCurta()
    {
        // Arrange
        var opcoes = Options.Create(new JwtOptions { ChaveSecreta = "curta-demais" });
        var sut = new TokenService(opcoes);
        var usuario = new Usuario { Id = 1, Nome = "Teste", Login = "teste" };

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => sut.GerarToken(usuario));
    }
}
