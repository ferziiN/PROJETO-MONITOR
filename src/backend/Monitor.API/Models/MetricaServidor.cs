namespace Monitor.API.Models;

/// <summary>
/// Leitura de telemetria de hardware (CPU, RAM e Disco) enviada pelo Mini-Agente instalado no servidor/VM.
/// </summary>
public class MetricaServidor
{
    public long Id { get; set; }

    public int ServicoId { get; set; }
    public Servico? Servico { get; set; }

    /// <summary>Uso percentual de CPU (0 a 100).</summary>
    public double CpuPercentual { get; set; }

    /// <summary>Uso percentual de GPU (0 a 100), quando disponível.</summary>
    public double? GpuPercentual { get; set; }

    /// <summary>Modelo/nome da placa de vídeo detectada no cliente.</summary>
    public string? GpuNome { get; set; }

    /// <summary>Uso percentual de memória RAM (0 a 100).</summary>
    public double RamPercentual { get; set; }

    /// <summary>Uso percentual de armazenamento em disco (0 a 100).</summary>
    public double DiscoPercentual { get; set; }

    public double? RamUsadaMb { get; set; }
    public double? RamTotalMb { get; set; }

    public double? DiscoUsadoGb { get; set; }
    public double? DiscoTotalGb { get; set; }

    public string? Hostname { get; set; }
    public string? SistemaOperacional { get; set; }

    public DateTime ColetadoEm { get; set; }
}
