using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Monitor.API.Data;
using Monitor.API.Models;
using Monitor.API.Services.Auth;
using Monitor.API.Services.Monitoramento;

namespace Monitor.API.Infra;

/// <summary>
/// Registro de dependências e configuração do pipeline, para manter o Program.cs enxuto.
/// </summary>
public static class ConfiguracaoExtensions
{
    public const string PoliticaCors = "Frontend";
    public const string PoliticaRateLimitLogin = "login";

    public static IServiceCollection AdicionarApi(this IServiceCollection services)
    {
        services
            .AddControllers()
            .AddJsonOptions(o =>
            {
                // Enums trafegam como texto: "Online", "Https", "Admin"...
                o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });

        services.AddOpenApi();
        services.AddProblemDetails();
        services.AddHealthChecks().AddCheck<BancoDeDadosHealthCheck>("database");

        return services;
    }

    public static IServiceCollection AdicionarAutenticacao(this IServiceCollection services, IConfiguration config)
    {
        var secao = config.GetSection(JwtOptions.Secao);
        services.Configure<JwtOptions>(secao);
        var opcoes = secao.Get<JwtOptions>() ?? new JwtOptions();

        if (string.IsNullOrWhiteSpace(opcoes.ChaveSecreta) || opcoes.ChaveSecreta.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:ChaveSecreta não configurada ou muito curta (mínimo 32 caracteres). Defina no appsettings ou variável Jwt__ChaveSecreta.");
        }

        var chave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(opcoes.ChaveSecreta));

        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = opcoes.Emissor,
                    ValidateAudience = true,
                    ValidAudience = opcoes.Audiencia,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = chave,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
            });

        services.AddAuthorization();

        // Limita tentativas de login para mitigar força bruta (10 req / minuto por IP).
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(PoliticaRateLimitLogin, context =>
            {
                var ip = context.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
            });
        });

        services.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
        services.AddSingleton<ITokenService, TokenService>();

        return services;
    }

    public static IServiceCollection AdicionarBancoDeDados(this IServiceCollection services, IConfiguration config)
    {
        var provedor = config["BancoDeDados:Provedor"] ?? "PostgreSQL";
        var connectionString = config.GetConnectionString("MonitorDb")
            ?? throw new InvalidOperationException(
                "Connection string 'MonitorDb' não configurada (appsettings ou variável ConnectionStrings__MonitorDb).");

        services.AddDbContext<MonitorDbContext>(o =>
        {
            if (string.Equals(provedor, "Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                o.UseSqlite(connectionString);
            }
            else
            {
                o.UseNpgsql(connectionString);
            }
        });

        return services;
    }

    public static IServiceCollection AdicionarMonitoramento(this IServiceCollection services, IConfiguration config)
    {
        var secao = config.GetSection(MonitoramentoOptions.Secao);
        services.Configure<MonitoramentoOptions>(secao);
        var opcoes = secao.Get<MonitoramentoOptions>() ?? new MonitoramentoOptions();

        // IHttpClientFactory gerencia o pool de conexões e evita "socket exhaustion".
        services.AddHttpClient(VerificadorHttp.NomeHttpClient, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(opcoes.TimeoutSegundos + 5); // o timeout real é por requisição
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Monitor/1.0 (+health-check)");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectTimeout = TimeSpan.FromSeconds(opcoes.TimeoutSegundos)
            });

        services.AddSingleton<IVerificadorHttp, VerificadorHttp>();
        services.AddScoped<IMonitoramentoService, MonitoramentoService>();
        services.AddHostedService<MonitoramentoWorker>();

        return services;
    }

    public static IServiceCollection AdicionarCors(this IServiceCollection services, IConfiguration config)
    {
        var origens = config.GetSection("Cors:OrigensPermitidas").Get<string[]>() ?? [];

        services.AddCors(o => o.AddPolicy(PoliticaCors, policy =>
        {
            // Sem origens configuradas = libera qualquer origem (apenas para desenvolvimento).
            if (origens.Length == 0) policy.AllowAnyOrigin();
            else policy.WithOrigins(origens);

            policy.AllowAnyHeader().AllowAnyMethod();
        }));

        return services;
    }

    /// <summary>
    /// Inicializa o esquema do banco ao iniciar (MigrateAsync para PostgreSQL, EnsureCreatedAsync para SQLite)
    /// e popula usuários padrão (admin / usuario) com hash PBKDF2 e serviços de demonstração.
    /// </summary>
    public static async Task AplicarMigrationsAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("BancoDeDados:AplicarMigrationsAoIniciar")) return;

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MonitorDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>();
            var provedor = app.Configuration["BancoDeDados:Provedor"] ?? "PostgreSQL";

            if (string.Equals(provedor, "Sqlite", StringComparison.OrdinalIgnoreCase))
            {
                await db.Database.EnsureCreatedAsync();

                try
                {
                    _ = await db.Usuarios.AsNoTracking().OrderBy(u => u.Id).FirstOrDefaultAsync();
                    _ = await db.MetricasServidor.AsNoTracking().OrderBy(m => m.Id).FirstOrDefaultAsync();
                    _ = await db.Servicos.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync();
                    _ = await db.RegistrosAuditoria.AsNoTracking().OrderBy(r => r.Id).FirstOrDefaultAsync();
                }
                catch
                {
                    db.ChangeTracker.Clear();
                    await db.Database.EnsureDeletedAsync();
                    await db.Database.EnsureCreatedAsync();
                }

                app.Logger.LogInformation("Banco local SQLite inicializado com sucesso.");
            }
            else
            {
                await db.Database.MigrateAsync();
                app.Logger.LogInformation("Migrations PostgreSQL aplicadas com sucesso.");
            }

            if (!await db.Usuarios.AnyAsync())
            {
                var admin = new Usuario
                {
                    Nome = "Carlos Eduardo (Admin TI)",
                    Login = "admin",
                    Perfil = PerfilUsuario.Admin,
                    Ativo = true
                };
                admin.SenhaHash = hasher.HashPassword(admin, "admin123");

                var operador = new Usuario
                {
                    Nome = "Operador NOC (Usuário)",
                    Login = "usuario",
                    Perfil = PerfilUsuario.Usuario,
                    Ativo = true
                };
                operador.SenhaHash = hasher.HashPassword(operador, "usuario123");

                db.Usuarios.AddRange(admin, operador);
                await db.SaveChangesAsync();
                app.Logger.LogInformation("Perfis padrão 'admin' e 'usuario' criados com hash PBKDF2.");
            }
            else if (app.Environment.IsDevelopment())
            {
                // Migra automaticamente hashes legados (SHA-256) das contas padrão em dev para PBKDF2.
                var usuarios = await db.Usuarios.ToListAsync();
                var atualizou = false;
                foreach (var u in usuarios)
                {
                    if (!u.SenhaHash.StartsWith("AQAAAA", StringComparison.Ordinal))
                    {
                        var senhaPadrao = u.Login == "admin" ? "admin123" : "usuario123";
                        u.SenhaHash = hasher.HashPassword(u, senhaPadrao);
                        atualizou = true;
                    }
                }
                if (atualizou)
                {
                    await db.SaveChangesAsync();
                    app.Logger.LogInformation("Hashes de senha legados atualizados para PBKDF2.");
                }
            }

            if (app.Configuration.GetValue<bool>("BancoDeDados:PopularDadosIniciais")
                && !await db.Servicos.AnyAsync())
            {
                var agora = DateTime.UtcNow;
                db.Servicos.AddRange(
                    new Servico
                    {
                        Nome = "Monitor API (Self Health)",
                        Endereco = "127.0.0.1",
                        Porta = 5094,
                        Endpoint = "/health",
                        Tipo = TipoProtocolo.Http,
                        IntervaloSegundos = 30,
                        Ativo = true,
                        ProximaVerificacaoEm = agora
                    },
                    new Servico
                    {
                        Nome = "Google DNS Web",
                        Endereco = "dns.google",
                        Porta = 443,
                        Endpoint = "/",
                        Tipo = TipoProtocolo.Https,
                        IntervaloSegundos = 60,
                        Ativo = true,
                        ProximaVerificacaoEm = agora
                    },
                    new Servico
                    {
                        Nome = "Servidor Legado (Simulação Offline)",
                        Endereco = "localhost",
                        Porta = 59999,
                        Endpoint = "/status",
                        Tipo = TipoProtocolo.Http,
                        IntervaloSegundos = 45,
                        Ativo = true,
                        ProximaVerificacaoEm = agora
                    });

                await db.SaveChangesAsync();
                app.Logger.LogInformation("Serviços iniciais de demonstração cadastrados.");
            }
        }
        catch (Exception ex)
        {
            // Não derruba a API: o /health vai indicar o problema com o banco.
            app.Logger.LogError(ex, "Não foi possível inicializar o banco de dados.");
        }
    }

    /// <summary>
    /// Em desenvolvimento, serve o front-end (src/frontend) pela própria API,
    /// evitando problemas de CORS e a necessidade de outro servidor.
    /// Em produção quem serve os arquivos estáticos é o Nginx.
    /// </summary>
    public static void UsarFrontendEstatico(this WebApplication app)
    {
        var caminhoConfigurado = app.Configuration["Frontend:Caminho"];
        if (string.IsNullOrWhiteSpace(caminhoConfigurado)) return;

        var caminho = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, caminhoConfigurado));
        if (!Directory.Exists(caminho))
        {
            app.Logger.LogWarning("Pasta do front-end não encontrada: {Caminho}", caminho);
            return;
        }

        var arquivos = new PhysicalFileProvider(caminho);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = arquivos });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = arquivos,
            OnPrepareResponse = ctx =>
            {
                // Evita cache de arquivos JS/CSS/HTML no navegador durante o desenvolvimento
                ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
                ctx.Context.Response.Headers.Pragma = "no-cache";
                ctx.Context.Response.Headers.Expires = "0";
            }
        });

        app.Logger.LogInformation("Front-end servido a partir de {Caminho}", caminho);
    }
}
