using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Monitor.API.Controllers;
using Monitor.API.DTOs.Metricas;
using Monitor.API.Models;
using Monitor.Tests.Helpers;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa o recebimento de telemetria de hardware (CPU, RAM e Disco) via X-Agent-Token
/// e o disparo automático de alertas preventivos.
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
    public async Task Registrar_DeveSalvarMetricaEGerarAlertaPreventivo_QuandoCpuOuRamForCritico()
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
            RamPercentual = 91.0,
            DiscoPercentual = 60.0,
            Hostname = "vm-prod-01",
            SistemaOperacional = "Ubuntu 24.04"
        }, CancellationToken.None);

        // Assert
        Assert.IsType<CreatedResult>(resultado);
        Assert.Equal(1, await banco.Contexto.MetricasServidor.CountAsync());

        var alerta = await banco.Contexto.Alertas.SingleAsync();
        Assert.Equal(TipoAlerta.Hardware, alerta.Tipo);
        Assert.Equal(DateTimeKind.Utc, alerta.CriadoEm.Kind);
        Assert.Contains("CPU em 94", alerta.Mensagem);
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

    private static MetricasController CriarController(BancoTesteHelper banco, string? tokenHeader)
    {
        var controller = new MetricasController(banco.Contexto, NullLogger<MetricasController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        if (!string.IsNullOrEmpty(tokenHeader))
            controller.Request.Headers[MetricasController.CabecalhoAgenteToken] = tokenHeader;

        return controller;
    }
}
