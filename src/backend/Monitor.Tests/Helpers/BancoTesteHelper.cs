using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Monitor.API.Data;

namespace Monitor.Tests.Helpers;

/// <summary>
/// Cria um banco SQLite em memória isolado para cada teste.
/// Assim os testes rodam em milissegundos, sem tocar no banco real nem depender do PostgreSQL.
/// </summary>
public sealed class BancoTesteHelper : IDisposable
{
    private readonly SqliteConnection _conexao;
    public MonitorDbContext Contexto { get; }

    public BancoTesteHelper()
    {
        _conexao = new SqliteConnection("DataSource=:memory:");
        _conexao.Open();

        var opcoes = new DbContextOptionsBuilder<MonitorDbContext>()
            .UseSqlite(_conexao)
            .Options;

        Contexto = new MonitorDbContext(opcoes);
        Contexto.Database.EnsureCreated();
    }

    public void Dispose()
    {
        Contexto.Dispose();
        _conexao.Dispose();
    }
}
