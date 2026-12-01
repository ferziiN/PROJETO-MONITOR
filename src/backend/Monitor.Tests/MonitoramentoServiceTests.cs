using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Monitor.API.Models;
using Monitor.API.Services.Monitoramento;
using Monitor.Tests.Helpers;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa o ciclo de verificação, persistência de histórico e geração/auto-resolução de alertas.
/// </summary>
public class MonitoramentoServiceTests
{
    [Fact]
    public async Task DeveGravarVerificacaoEAtualizarStatus_SemGerarAlertaQuandoOnline()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var servico = new Servico { Nome = "API Principal", Endereco = "api.exemplo.com", IntervaloSegundos = 30 };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();

        var verificador = new FakeVerificador(new ResultadoVerificacao(StatusServico.Online, 42, 200, null));
        var sut = new MonitoramentoService(banco.Contexto, verificador, NullLogger<MonitoramentoService>.Instance);

        // Act
        var resposta = await sut.VerificarAsync(servico.Id);

        // Assert
        Assert.NotNull(resposta);
        Assert.Equal(StatusServico.Online, resposta.Status);
        Assert.Equal(42, resposta.TempoRespostaMs);
        Assert.Equal(StatusServico.Online, servico.StatusAtual);
        Assert.Empty(await banco.Contexto.Alertas.ToListAsync());
    }

    [Fact]
    public async Task DeveGerarAlertaDeIndisponibilidade_QuandoServicoMudarDeOnlineParaOffline()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var servico = new Servico
        {
            Nome = "Banco Pagamentos",
            Endereco = "pagamentos.interno",
            StatusAtual = StatusServico.Online
        };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();

        var verificador = new FakeVerificador(new ResultadoVerificacao(StatusServico.Offline, null, null, "Timeout"));
        var sut = new MonitoramentoService(banco.Contexto, verificador, NullLogger<MonitoramentoService>.Instance);

        // Act
        await sut.VerificarAsync(servico.Id);

        // Assert
        var alerta = await banco.Contexto.Alertas.SingleAsync();
        Assert.Equal(TipoAlerta.Indisponibilidade, alerta.Tipo);
        Assert.Equal(StatusServico.Online, alerta.StatusAnterior);
        Assert.Equal(StatusServico.Offline, alerta.StatusNovo);
        Assert.False(alerta.Reconhecido);
        Assert.Null(alerta.ResolvidoEm);
    }

    [Fact]
    public async Task DeveResolverAlertaPendenteEGerarRecuperacao_QuandoVoltarParaOnline()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var servico = new Servico
        {
            Nome = "Portal Web",
            Endereco = "portal.exemplo.com",
            StatusAtual = StatusServico.Offline
        };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();

        banco.Contexto.Alertas.Add(new Alerta
        {
            ServicoId = servico.Id,
            Tipo = TipoAlerta.Indisponibilidade,
            StatusAnterior = StatusServico.Online,
            StatusNovo = StatusServico.Offline,
            Mensagem = "Ficou OFFLINE",
            Reconhecido = false,
            CriadoEm = DateTime.UtcNow.AddMinutes(-5)
        });
        await banco.Contexto.SaveChangesAsync();

        var verificador = new FakeVerificador(new ResultadoVerificacao(StatusServico.Online, 35, 200, null));
        var sut = new MonitoramentoService(banco.Contexto, verificador, NullLogger<MonitoramentoService>.Instance);

        // Act
        await sut.VerificarAsync(servico.Id);

        // Assert
        var alertas = await banco.Contexto.Alertas.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(2, alertas.Count);
        Assert.True(alertas[0].Reconhecido);
        Assert.NotNull(alertas[0].ResolvidoEm);
        Assert.Equal(TipoAlerta.Recuperacao, alertas[1].Tipo);
    }

    private sealed class FakeVerificador(ResultadoVerificacao resultado) : IVerificadorHttp
    {
        public Task<ResultadoVerificacao> VerificarAsync(Uri url, CancellationToken ct)
            => Task.FromResult(resultado);
    }
}
