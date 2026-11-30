namespace Monitor.API.Services.Auth;

/// <summary>
/// Configurações de emissão e validação de JWT (seção "Jwt" do appsettings.json).
/// Em produção, defina a chave via variável de ambiente Jwt__ChaveSecreta.
/// </summary>
public class JwtOptions
{
    public const string Secao = "Jwt";

    /// <summary>Chave simétrica HMAC-SHA256 (mínimo 32 caracteres).</summary>
    public string ChaveSecreta { get; set; } = string.Empty;

    public string Emissor { get; set; } = "Monitor.API";

    public string Audiencia { get; set; } = "Monitor.Frontend";

    /// <summary>Tempo de validade do token de acesso, em minutos.</summary>
    public int ExpiracaoMinutos { get; set; } = 480; // 8 horas
}
