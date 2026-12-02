using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Monitor.API.Models;

namespace Monitor.API.Data.Configurations;

public class MetricaServidorConfiguration : IEntityTypeConfiguration<MetricaServidor>
{
    public void Configure(EntityTypeBuilder<MetricaServidor> builder)
    {
        builder.ToTable("metricas_servidor");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.GpuNome).HasMaxLength(120);
        builder.Property(m => m.Hostname).HasMaxLength(120);
        builder.Property(m => m.SistemaOperacional).HasMaxLength(120);
        builder.Property(m => m.ColetadoEm).IsRequired();

        builder.HasOne(m => m.Servico)
            .WithMany(s => s.MetricasServidor)
            .HasForeignKey(m => m.ServicoId)
            .OnDelete(DeleteBehavior.Cascade);

        // Índice otimizado para séries temporais (últimas leituras por servidor) e retenção.
        builder.HasIndex(m => new { m.ServicoId, m.ColetadoEm });
        builder.HasIndex(m => m.ColetadoEm);
    }
}
