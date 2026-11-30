using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Monitor.API.Models;

namespace Monitor.API.Services.Auth;

public interface ITokenService
{
    (string Token, DateTime ExpiraEm) GerarToken(Usuario usuario);
}

/// <summary>
/// Emite tokens JWT assinados com HMAC-SHA256 contendo identidade e perfil (Role) do usuário.
/// </summary>
public class TokenService(IOptions<JwtOptions> options) : ITokenService
{
    private readonly JwtOptions _opcoes = options.Value;

    public (string Token, DateTime ExpiraEm) GerarToken(Usuario usuario)
    {
        if (string.IsNullOrWhiteSpace(_opcoes.ChaveSecreta) || _opcoes.ChaveSecreta.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:ChaveSecreta deve estar configurada com pelo menos 32 caracteres.");
        }

        var agora = DateTime.UtcNow;
        var expiraEm = agora.AddMinutes(Math.Max(5, _opcoes.ExpiracaoMinutos));

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, usuario.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, usuario.Login),
            new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new Claim(ClaimTypes.Name, usuario.Nome),
            new Claim(ClaimTypes.Role, usuario.Perfil.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var chave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opcoes.ChaveSecreta));
        var credenciais = new SigningCredentials(chave, SecurityAlgorithms.HmacSha256);

        var tokenDescriptor = new JwtSecurityToken(
            issuer: _opcoes.Emissor,
            audience: _opcoes.Audiencia,
            claims: claims,
            notBefore: agora,
            expires: expiraEm,
            signingCredentials: credenciais);

        var token = new JwtSecurityTokenHandler().WriteToken(tokenDescriptor);
        return (token, expiraEm);
    }
}
