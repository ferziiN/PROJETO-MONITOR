using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Controllers;
using Monitor.API.DTOs.Auditoria;
using Monitor.API.DTOs.Servicos;
using Monitor.API.Models;
using Monitor.API.Services;
using Monitor.API.Services.Monitoramento;
using Monitor.Tests.Helpers;
using Xunit;

namespace Monitor.Tests;

/// <summary>
/// Testa a exclusão/limpeza de alertas na central e o registro completo na trilha de auditoria (Admin).
/// </summary>
public class AuditoriaEAlertasTests
{
    [Fact]
    public async Task ExcluirAlerta_DeveRemoverAlertaERegistrarAuditoria()
    {
        using var banco = new BancoTesteHelper();
        var admin = await CriarAdminAsync(banco);
        var servico = await CriarServicoAsync(banco, "Servidor Web");

        var alerta = new Alerta
        {
            ServicoId = servico.Id,
            Tipo = TipoAlerta.Indisponibilidade,
            StatusAnterior = StatusServico.Online,
            StatusNovo = StatusServico.Offline,
            Mensagem = "[Servidor Web] Ficou OFFLINE — Timeout",
            Reconhecido = false,
            CriadoEm = DateTime.UtcNow
        };
        banco.Contexto.Alertas.Add(alerta);
        await banco.Contexto.SaveChangesAsync();

        var auditoria = new AuditoriaService(banco.Contexto);
        var controller = new AlertasController(banco.Contexto, auditoria)
        {
            ControllerContext = CriarContextoAdmin(admin)
        };

        var resultado = await controller.Excluir(alerta.Id, CancellationToken.None);

        Assert.IsType<NoContentResult>(resultado);
        Assert.Empty(await banco.Contexto.Alertas.ToListAsync());

        var log = await banco.Contexto.RegistrosAuditoria.SingleAsync();
        Assert.Equal("Alertas", log.Categoria);
        Assert.Equal("ALERTA_EXCLUIDO", log.Acao);
        Assert.Equal("admin", log.UsuarioLogin);
        Assert.Equal("Servidor Web", log.EntidadeNome);
        Assert.Contains("Ficou OFFLINE", log.Detalhes);
    }

    [Fact]
    public async Task LimparTodosAlertas_DeveRemoverTodosERegistrarResumoNaAuditoria()
    {
        using var banco = new BancoTesteHelper();
        var admin = await CriarAdminAsync(banco);
        var servico = await CriarServicoAsync(banco, "API Pagamentos");

        banco.Contexto.Alertas.AddRange(
            new Alerta
            {
                ServicoId = servico.Id,
                Tipo = TipoAlerta.Indisponibilidade,
                StatusAnterior = StatusServico.Online,
                StatusNovo = StatusServico.Offline,
                Mensagem = "[API Pagamentos] Queda 1",
                CriadoEm = DateTime.UtcNow.AddMinutes(-5)
            },
            new Alerta
            {
                ServicoId = servico.Id,
                Tipo = TipoAlerta.Hardware,
                StatusAnterior = StatusServico.Online,
                StatusNovo = StatusServico.Atencao,
                Mensagem = "[API Pagamentos] CPU em 96%",
                CriadoEm = DateTime.UtcNow
            });
        await banco.Contexto.SaveChangesAsync();

        var auditoria = new AuditoriaService(banco.Contexto);
        var controller = new AlertasController(banco.Contexto, auditoria)
        {
            ControllerContext = CriarContextoAdmin(admin)
        };

        var resultado = await controller.LimparTodos(null, CancellationToken.None);

        Assert.IsType<OkObjectResult>(resultado);
        Assert.Empty(await banco.Contexto.Alertas.ToListAsync());

        var log = await banco.Contexto.RegistrosAuditoria.SingleAsync();
        Assert.Equal("Alertas", log.Categoria);
        Assert.Equal("ALERTAS_LIMPOS", log.Acao);
        Assert.Contains("2 alerta(s)", log.Detalhes);
        Assert.Contains("CPU em 96%", log.Detalhes);
    }

    [Fact]
    public async Task ServicosController_DeveAuditarCadastroEdicaoPausaEExclusao()
    {
        using var banco = new BancoTesteHelper();
        var admin = await CriarAdminAsync(banco);
        var servicoService = new ServicoService(banco.Contexto);
        var auditoria = new AuditoriaService(banco.Contexto);

        var controller = new ServicosController(servicoService, new FakeMonitoramentoService(), auditoria)
        {
            ControllerContext = CriarContextoAdmin(admin)
        };

        var criadoRes = await controller.Criar(new CriarServicoRequest
        {
            Nome = "Banco Principal",
            Endereco = "db.interno.local",
            Tipo = TipoProtocolo.Https,
            Endpoint = "/health",
            IntervaloSegundos = 30,
            Ativo = true
        }, CancellationToken.None);

        var created = Assert.IsType<CreatedAtRouteResult>(criadoRes);
        var servico = Assert.IsType<ServicoResponse>(created.Value);

        await controller.Atualizar(servico.Id, new AtualizarServicoRequest
        {
            Nome = "Banco Principal v2",
            Endereco = "db.interno.local",
            Tipo = TipoProtocolo.Https,
            Endpoint = "/health",
            IntervaloSegundos = 60,
            Ativo = true
        }, CancellationToken.None);

        await controller.AlterarMonitoramento(servico.Id, new AlterarMonitoramentoRequest(false), CancellationToken.None);
        await controller.Remover(servico.Id, CancellationToken.None);

        var logs = await banco.Contexto.RegistrosAuditoria.OrderBy(r => r.Id).ToListAsync();
        Assert.Equal(4, logs.Count);
        Assert.Equal(["SERVICO_CRIADO", "SERVICO_ATUALIZADO", "SERVICO_MONITORAMENTO_ALTERADO", "SERVICO_EXCLUIDO"],
            logs.Select(l => l.Acao).ToArray());
        Assert.All(logs, l =>
        {
            Assert.Equal("Servicos", l.Categoria);
            Assert.Equal("admin", l.UsuarioLogin);
        });
    }

    [Fact]
    public async Task AuditoriaController_DeveRetornarResumoEFiltrarPorCategoriaEBusca()
    {
        using var banco = new BancoTesteHelper();
        var admin = await CriarAdminAsync(banco);
        var auditoria = new AuditoriaService(banco.Contexto);

        await auditoria.RegistrarParaUsuarioAsync(admin, null, "Alertas", "ALERTA_EXCLUIDO", "Alerta", "1", "Node 01", "Alerta de queda removido");
        await auditoria.RegistrarParaUsuarioAsync(admin, null, "Servicos", "SERVICO_CRIADO", "Servico", "2", "Node 01", "Serviço Node 01 cadastrado");
        await auditoria.RegistrarParaUsuarioAsync(admin, null, "Autenticacao", "LOGIN_REALIZADO", "Usuario", "1", "Admin", "Login realizado");

        var controller = new AuditoriaController(banco.Contexto)
        {
            ControllerContext = CriarContextoAdmin(admin)
        };

        var resGeral = Assert.IsType<OkObjectResult>(await controller.Listar(null, null, 50, CancellationToken.None));
        var payload = Assert.IsType<AuditoriaConsultaResponse>(resGeral.Value);
        Assert.Equal(3, payload.TotalRegistros);
        Assert.Equal(1, payload.AlertasExcluidos);
        Assert.Equal(1, payload.ServicosCadastrados);
        Assert.Equal(3, payload.EventosHoje);
        Assert.Equal(3, payload.Registros.Count);

        var resFiltrado = Assert.IsType<OkObjectResult>(await controller.Listar("Alertas", "queda", 50, CancellationToken.None));
        var payloadFiltrado = Assert.IsType<AuditoriaConsultaResponse>(resFiltrado.Value);
        var unico = Assert.Single(payloadFiltrado.Registros);
        Assert.Equal("ALERTA_EXCLUIDO", unico.Acao);
    }

    [Fact]
    public async Task ServicosController_DevePermitirTokenPreDefinido_EBloquearDuplicado()
    {
        using var banco = new BancoTesteHelper();
        var admin = await CriarAdminAsync(banco);
        var servicoService = new ServicoService(banco.Contexto);
        var auditoria = new AuditoriaService(banco.Contexto);
        var controller = new ServicosController(servicoService, new FakeMonitoramentoService(), auditoria)
        {
            ControllerContext = CriarContextoAdmin(admin)
        };

        var res1 = await controller.Criar(new CriarServicoRequest
        {
            Nome = "PC Apresentacao",
            Endereco = "desktop-6a51m1a",
            Tipo = TipoProtocolo.Http,
            Endpoint = "/",
            IntervaloSegundos = 10,
            Ativo = true,
            AgenteToken = "MONITOR-PC-APRESENTACAO-2026"
        }, CancellationToken.None);

        Assert.IsType<CreatedAtRouteResult>(res1);
        var salvo = await banco.Contexto.Servicos.SingleAsync();
        Assert.Equal("MONITOR-PC-APRESENTACAO-2026", salvo.AgenteToken);

        var res2 = await controller.Criar(new CriarServicoRequest
        {
            Nome = "Outro PC",
            Endereco = "outro-pc",
            Tipo = TipoProtocolo.Http,
            Endpoint = "/",
            IntervaloSegundos = 10,
            Ativo = true,
            AgenteToken = "MONITOR-PC-APRESENTACAO-2026"
        }, CancellationToken.None);

        var conflito = Assert.IsType<ObjectResult>(res2);
        Assert.Equal(StatusCodes.Status409Conflict, conflito.StatusCode);
    }

    private static async Task<Usuario> CriarAdminAsync(BancoTesteHelper banco)
    {
        var admin = new Usuario
        {
            Nome = "Admin Teste",
            Login = "admin",
            SenhaHash = "hash",
            Perfil = PerfilUsuario.Admin,
            Ativo = true
        };
        banco.Contexto.Usuarios.Add(admin);
        await banco.Contexto.SaveChangesAsync();
        return admin;
    }

    private static async Task<Servico> CriarServicoAsync(BancoTesteHelper banco, string nome)
    {
        var servico = new Servico
        {
            Nome = nome,
            Endereco = "srv.local",
            Endpoint = "/health",
            Tipo = TipoProtocolo.Http,
            IntervaloSegundos = 30,
            Ativo = true
        };
        banco.Contexto.Servicos.Add(servico);
        await banco.Contexto.SaveChangesAsync();
        return servico;
    }

    private static ControllerContext CriarContextoAdmin(Usuario admin)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, admin.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, admin.Login),
            new Claim(ClaimTypes.Name, admin.Nome),
            new Claim(ClaimTypes.Role, nameof(PerfilUsuario.Admin))
        };
        return new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
            }
        };
    }

    private sealed class FakeMonitoramentoService : IMonitoramentoService
    {
        public Task<Monitor.API.DTOs.Verificacoes.VerificacaoResponse?> VerificarAsync(int servicoId, CancellationToken ct = default)
            => Task.FromResult<Monitor.API.DTOs.Verificacoes.VerificacaoResponse?>(null);

        public Task<int> ExecutarCicloAsync(CancellationToken ct = default)
            => Task.FromResult(0);
    }
}
