namespace Monitor.API.DTOs.Auditoria;

public record RegistroAuditoriaResponse(
    long Id,
    int? UsuarioId,
    string UsuarioLogin,
    string UsuarioNome,
    string Categoria,
    string Acao,
    string? EntidadeTipo,
    string? EntidadeId,
    string? EntidadeNome,
    string Detalhes,
    string? IpOrigem,
    DateTime CriadoEm);

public record AuditoriaConsultaResponse(
    int TotalRegistros,
    int AlertasExcluidos,
    int ServicosCadastrados,
    int EventosHoje,
    IReadOnlyList<RegistroAuditoriaResponse> Registros);
