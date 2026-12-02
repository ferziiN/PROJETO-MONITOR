using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Monitor.API.Controllers;
using Monitor.API.DTOs.Metricas;
using Monitor.API.Models;
using Monitor.API.Services.Monitoramento;
using Monitor.Tests.Helpers;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa o ciclo de vida do Agente executável (conectar/desconectar),
/// o recebimento de telemetria (CPU, GPU, RAM e Disco) e alertas preventivos.
/// </summary>
public class MetricasControllerTests
{
    [Fact]
    public async Task Registrar_DeveRetornar401_QuandoTokenDoAgenteForAusenteOuInvalido()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var controller = CriarController(banco, tokenHeader: "mon_token_invalido");

        // Act
        var resultado = await controller.Registrar(new EnviarTelemetriaRequest
        {
            CpuPercentual = 20,
            RamPercentual = 40,
            DiscoPercentual = 50
        }, CancellationToken.None);

        // Assert
        var obj = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(StatusCodes.Status401Unauthorized, obj.StatusCode);
    }

    [Fact]
    public async Task Registrar_DeveSalvarMetricaComGpuEGerarAlertaPreventivo_QuandoRecursosForemCriticos()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var servico = new Servico { Nome = "VM Produção", Endereco = "10.0.0.15" };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();

        var controller = CriarController(banco, tokenHeader: servico.AgenteToken);

        // Act
        var resultado = await controller.Registrar(new EnviarTelemetriaRequest
        {
            CpuPercentual = 94.5,
            GpuPercentual = 96.2,
            GpuNome = "NVIDIA GeForce RTX 3060",
            RamPercentual = 91.0,
            DiscoPercentual = 60.0,
            Hostname = "vm-prod-01",
            SistemaOperacional = "Windows 11"
        }, CancellationToken.None);

        // Assert
        Assert.IsType<CreatedResult>(resultado);
        var metrica = await banco.Contexto.MetricasServidor.SingleAsync();
        Assert.Equal(96.2, metrica.GpuPercentual);
        Assert.Equal("NVIDIA GeForce RTX 3060", metrica.GpuNome);

        var alerta = await banco.Contexto.Alertas.SingleAsync();
        Assert.Equal(TipoAlerta.Hardware, alerta.Tipo);
        Assert.Equal(DateTimeKind.Utc, alerta.CriadoEm.Kind);
        Assert.Contains("CPU em 94", alerta.Mensagem);
        Assert.Contains("GPU em 96", alerta.Mensagem);
        Assert.Contains("RAM em 91", alerta.Mensagem);
    }

    [Fact]
    public async Task Registrar_DeveAutoResolverAlertaDeHardware_QuandoRecursosNormalizarem()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var servico = new Servico { Nome = "VM Produção", Endereco = "10.0.0.15" };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();

        var controller = CriarController(banco, tokenHeader: servico.AgenteToken);

        // Act — 1º envio crítico (Disco 96%), 2º envio normalizado (Disco 70%)
        await controller.Registrar(new EnviarTelemetriaRequest
        {
            CpuPercentual = 40,
            RamPercentual = 60,
            DiscoPercentual = 96.0
        }, CancellationToken.None);

        await controller.Registrar(new EnviarTelemetriaRequest
        {
            CpuPercentual = 30,
            RamPercentual = 55,
            DiscoPercentual = 70.0
        }, CancellationToken.None);

        // Assert
        var alerta = await banco.Contexto.Alertas.SingleAsync();
        Assert.Equal(TipoAlerta.Hardware, alerta.Tipo);
        Assert.True(alerta.Reconhecido);
        Assert.NotNull(alerta.ResolvidoEm);
    }

    [Fact]
    public async Task ConectarEDesconectarAgente_DeveAlternarEntreOnlineEOfflineImediatamente()
    {
        // Arrange
        using var banco = new BancoTesteHelper();
        var servico = new Servico { Nome = "PC Cliente", Endereco = "192.168.1.90" };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();

        var controller = CriarController(banco, tokenHeader: servico.AgenteToken);

        // Act 1 — Conectar
        var respConectar = await controller.ConectarAgente(CancellationToken.None);
        Assert.IsType<OkObjectResult>(respConectar);

        var aposConectar = await banco.Contexto.Servicos.SingleAsync();
        Assert.True(aposConectar.UsaAgenteParaStatus);
        Assert.Equal(StatusServico.Online, aposConectar.StatusAtual);
        Assert.NotNull(aposConectar.UltimoHeartbeatAgenteEm);

        // Act 2 — Desconectar (quando o .exe é fechado)
        var respDesconectar = await controller.DesconectarAgente(CancellationToken.None);
        Assert.IsType<NoContentResult>(respDesconectar);

        // Assert — Deve ficar OFFLINE na hora e gerar alerta de indisponibilidade
        var aposDesconectar = await banco.Contexto.Servicos.SingleAsync();
        Assert.Equal(StatusServico.Offline, aposDesconectar.StatusAtual);
        Assert.Null(aposDesconectar.UltimoHeartbeatAgenteEm);

        var alerta = await banco.Contexto.Alertas.SingleAsync();
        Assert.Equal(TipoAlerta.Indisponibilidade, alerta.Tipo);
        Assert.Contains("Agente encerrado", alerta.Mensagem);
    }

    private static MetricasController CriarController(BancoTesteHelper banco, string? tokenHeader)
    {
        var opcoes = Options.Create(new MonitoramentoOptions { LimiteAtencaoMs = 1000 });
        var controller = new MetricasController(banco.Contexto, opcoes, NullLogger<MetricasController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        if (!string.IsNullOrEmpty(tokenHeader))
            controller.Request.Headers[MetricasController.CabecalhoAgenteToken] = tokenHeader;

        return controller;
    }
}
