namespace Monitor.API.Models;

/// <summary>
/// Registro de auditoria das ações administrativas e operacionais realizadas na plataforma
/// (exclusão de alertas, cadastro/edição/exclusão de serviços, gestão de usuários, logins, etc.).
/// </summary>
public class RegistroAuditoria
{
    public long Id { get; set; }

    public int? UsuarioId { get; set; }

    public string UsuarioLogin { get; set; } = "sistema";

    public string UsuarioNome { get; set; } = "Sistema";

    /// <summary>Alertas, Servicos, Usuarios, Agente ou Autenticacao.</summary>
    public string Categoria { get; set; } = string.Empty;

    /// <summary>Código da ação executada (ex.: ALERTA_EXCLUIDO, SERVICO_CRIADO).</summary>
    public string Acao { get; set; } = string.Empty;

    public string? EntidadeTipo { get; set; }

    public string? EntidadeId { get; set; }

    public string? EntidadeNome { get; set; }

    public string Detalhes { get; set; } = string.Empty;

    public string? IpOrigem { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}
