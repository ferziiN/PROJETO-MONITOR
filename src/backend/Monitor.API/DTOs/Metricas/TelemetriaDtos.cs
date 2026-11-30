using System.ComponentModel.DataAnnotations;

namespace Monitor.API.DTOs.Metricas;

/// <summary>
/// Payload enviado pelo Mini-Agente instalado no servidor/VM (POST /api/metricas).
/// </summary>
public record EnviarTelemetriaRequest
{
    [Range(0, 100, ErrorMessage = "CPU deve estar entre 0 e 100%.")]
    public double CpuPercentual { get; init; }

    [Range(0, 100, ErrorMessage = "RAM deve estar entre 0 e 100%.")]
    public double RamPercentual { get; init; }

    [Range(0, 100, ErrorMessage = "Disco deve estar entre 0 e 100%.")]
    public double DiscoPercentual { get; init; }

    [Range(0, double.MaxValue)]
    public double? RamUsadaMb { get; init; }

    [Range(0, double.MaxValue)]
    public double? RamTotalMb { get; init; }

    [Range(0, double.MaxValue)]
    public double? DiscoUsadoGb { get; init; }

    [Range(0, double.MaxValue)]
    public double? DiscoTotalGb { get; init; }

    [StringLength(120)]
    public string? Hostname { get; init; }

    [StringLength(120)]
    public string? SistemaOperacional { get; init; }
}

public record MetricaServidorResponse(
    long Id,
    int ServicoId,
    double CpuPercentual,
    double RamPercentual,
    double DiscoPercentual,
    double? RamUsadaMb,
    double? RamTotalMb,
    double? DiscoUsadoGb,
    double? DiscoTotalGb,
    string? Hostname,
    string? SistemaOperacional,
    DateTime ColetadoEm);

public record TelemetriaResumoResponse(
    int ServicoId,
    bool AgenteAtivo,
    MetricaServidorResponse? UltimaLeitura,
    IReadOnlyList<MetricaServidorResponse> Historico);

public record AgenteTokenResponse(
    int ServicoId,
    string AgenteToken);
