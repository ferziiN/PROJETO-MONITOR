using Monitor.API.DTOs.Servicos;
using Monitor.API.Models;
using Monitor.API.Services;
using Monitor.Tests.Helpers;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa as regras de negócio de serviços: CRUD, parser de períodos e cálculo de disponibilidade (% uptime).
/// </summary>
public class ServicoServiceTests
{
    [Theory]
    [InlineData("30m", 30)]
    [InlineData("1h", 60)]
    [InlineData("24h", 1440)]
    [InlineData("7d", 10080)]
    public void TentarConverterPeriodo_DeveAceitarFormatosValidos(string entrada, int minutosEsperados)
    {
        // Act
        var valido = ServicoService.TentarConverterPeriodo(entrada, out var periodo);

        // Assert
        Assert.True(valido);
        Assert.Equal(TimeSpan.FromMinutes(minutosEsperados), periodo);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0h")]
    [InlineData("91d")]
    [InlineData("abc")]
    [InlineData("10x")]
    public void TentarConverterPeriodo_DeveRejeitarFormatosInvalidos(string entrada)
    {
        // Act
        var valido = ServicoService.TentarConverterPeriodo(entrada, out _);

        // Assert
        Assert.False(valido);
    }

    [Fact]
    public async Task ObterMetricasAsync_DeveCalcularUptimeEMediasCorretamente()
    {
        // Arrange — 4 verificações: 2 Online (100ms, 200ms), 1 Atenção (1200ms), 1 Offline (null)
        // Disponibilidade esperada: (2 + 1) / 4 = 75% | Média de tempo: (100 + 200 + 1200) / 3 = 500ms
        using var banco = new BancoTesteHelper();
        var servico = new Servico { Nome = "API Vendas", Endereco = "vendas.exemplo.com" };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();

        var agora = DateTime.UtcNow;
        banco.Contexto.Verificacoes.AddRange(
            new Verificacao { ServicoId = servico.Id, Status = StatusServico.Online, TempoRespostaMs = 100, VerificadoEm = agora.AddMinutes(-10) },
            new Verificacao { ServicoId = servico.Id, Status = StatusServico.Online, TempoRespostaMs = 200, VerificadoEm = agora.AddMinutes(-8) },
            new Verificacao { ServicoId = servico.Id, Status = StatusServico.Atencao, TempoRespostaMs = 1200, VerificadoEm = agora.AddMinutes(-5) },
            new Verificacao { ServicoId = servico.Id, Status = StatusServico.Offline, TempoRespostaMs = null, VerificadoEm = agora.AddMinutes(-2) });
        await banco.Contexto.SaveChangesAsync();

        var sut = new ServicoService(banco.Contexto);

        // Act
        var metricas = await sut.ObterMetricasAsync(servico.Id, TimeSpan.FromHours(24), "24h");

        // Assert
        Assert.NotNull(metricas);
        Assert.Equal(4, metricas.TotalVerificacoes);
        Assert.Equal(75.0, metricas.DisponibilidadePercentual);
        Assert.Equal(500.0, metricas.TempoMedioRespostaMs);
        Assert.Equal(100, metricas.TempoMinimoRespostaMs);
        Assert.Equal(1200, metricas.TempoMaximoRespostaMs);
    }

    [Fact]
    public async Task CriarERemoverServico_DevePersistirEExcluirCorretamente()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var sut = new ServicoService(banco.Contexto);

        // Act
        var criado = await sut.CriarAsync(new CriarServicoRequest
        {
            Nome = "Site Institucional",
            Endereco = "site.exemplo.com",
            Tipo = TipoProtocolo.Https,
            Endpoint = "/health",
            IntervaloSegundos = 60,
            Ativo = true
        });
        var removido = await sut.RemoverAsync(criado.Id);
        var buscaAposRemocao = await sut.ObterPorIdAsync(criado.Id);

        // Assert
        Assert.True(criado.Id > 0);
        Assert.True(removido);
        Assert.Null(buscaAposRemocao);
    }
}
