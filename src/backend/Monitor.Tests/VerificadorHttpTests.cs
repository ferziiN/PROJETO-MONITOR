using System.Net;
using Microsoft.Extensions.Options;
using Monitor.API.Models;
using Monitor.API.Services.Monitoramento;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa a classificação de respostas HTTP/HTTPS (Online, Atenção e Offline)
/// sem depender de internet real, usando um HttpMessageHandler simulado (Fake).
/// </summary>
public class VerificadorHttpTests
{
    [Fact]
    public async Task DeveClassificarComoOnline_QuandoRespostaFor200Rapida()
    {
        // Arrange (Preparar)
        var verificador = CriarVerificador(
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)),
            limiteAtencaoMs: 1000);

        // Act (Agir)
        var resultado = await verificador.VerificarAsync(new Uri("https://api.exemplo.com/health"), CancellationToken.None);

        // Assert (Verificar)
        Assert.Equal(StatusServico.Online, resultado.Status);
        Assert.Equal(200, resultado.CodigoHttp);
        Assert.NotNull(resultado.TempoRespostaMs);
        Assert.Null(resultado.MensagemErro);
    }

    [Fact]
    public async Task DeveClassificarComoAtencao_QuandoRespostaUltrapassarLimiteMs()
    {
        // Arrange
        var verificador = CriarVerificador(
            async (_, ct) =>
            {
                await Task.Delay(60, ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            },
            limiteAtencaoMs: 20);

        // Act
        var resultado = await verificador.VerificarAsync(new Uri("https://lento.exemplo.com/"), CancellationToken.None);

        // Assert
        Assert.Equal(StatusServico.Atencao, resultado.Status);
        Assert.Equal(200, resultado.CodigoHttp);
        Assert.Contains("acima do limite", resultado.MensagemErro);
    }

    [Fact]
    public async Task DeveClassificarComoOffline_QuandoServidorRetornarErro500()
    {
        // Arrange
        var verificador = CriarVerificador(
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        // Act
        var resultado = await verificador.VerificarAsync(new Uri("https://erro.exemplo.com/"), CancellationToken.None);

        // Assert
        Assert.Equal(StatusServico.Offline, resultado.Status);
        Assert.Equal(500, resultado.CodigoHttp);
        Assert.Contains("HTTP 500", resultado.MensagemErro);
    }

    [Fact]
    public async Task DeveClassificarComoOffline_QuandoOcorrerTimeout()
    {
        // Arrange
        var verificador = CriarVerificador(
            async (_, ct) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            },
            timeoutSegundos: 1);

        // Act
        var resultado = await verificador.VerificarAsync(new Uri("https://timeout.exemplo.com/"), CancellationToken.None);

        // Assert
        Assert.Equal(StatusServico.Offline, resultado.Status);
        Assert.Null(resultado.CodigoHttp);
        Assert.Contains("Tempo limite excedido", resultado.MensagemErro);
    }

    [Fact]
    public async Task DeveClassificarComoOffline_QuandoFalharConexaoDeRede()
    {
        // Arrange
        var verificador = CriarVerificador(
            (_, _) => throw new HttpRequestException(HttpRequestError.ConnectionError, "Conexão recusada"));

        // Act
        var resultado = await verificador.VerificarAsync(new Uri("http://localhost:59999/"), CancellationToken.None);

        // Assert
        Assert.Equal(StatusServico.Offline, resultado.Status);
        Assert.Null(resultado.TempoRespostaMs);
        Assert.Contains("Falha de conexão", resultado.MensagemErro);
    }

    private static VerificadorHttp CriarVerificador(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> comportamento,
        int timeoutSegundos = 5,
        int limiteAtencaoMs = 1000)
    {
        var client = new HttpClient(new FakeHttpMessageHandler(comportamento));
        var factory = new FakeHttpClientFactory(client);
        var opcoes = Options.Create(new MonitoramentoOptions
        {
            TimeoutSegundos = timeoutSegundos,
            LimiteAtencaoMs = limiteAtencaoMs
        });

        return new VerificadorHttp(factory, opcoes);
    }

    private sealed class FakeHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => handler(request, ct);
    }

    private sealed class FakeHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
