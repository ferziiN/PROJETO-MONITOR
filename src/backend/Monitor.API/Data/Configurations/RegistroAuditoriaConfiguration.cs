using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Monitor.API.Models;

namespace Monitor.API.Data.Configurations;

public class RegistroAuditoriaConfiguration : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> builder)
    {
        builder.ToTable("registros_auditoria");

        builder.HasKey(r => r.Id);

        builder.Property(r => r.UsuarioLogin).IsRequired().HasMaxLength(60);
        builder.Property(r => r.UsuarioNome).IsRequired().HasMaxLength(120);
        builder.Property(r => r.Categoria).IsRequired().HasMaxLength(40);
        builder.Property(r => r.Acao).IsRequired().HasMaxLength(60);
        builder.Property(r => r.EntidadeTipo).HasMaxLength(50);
        builder.Property(r => r.EntidadeId).HasMaxLength(50);
        builder.Property(r => r.EntidadeNome).HasMaxLength(150);
        builder.Property(r => r.Detalhes).IsRequired().HasMaxLength(1000);
        builder.Property(r => r.IpOrigem).HasMaxLength(64);
        builder.Property(r => r.CriadoEm).IsRequired();

        builder.HasIndex(r => r.CriadoEm);
        builder.HasIndex(r => r.Categoria);
        builder.HasIndex(r => r.UsuarioLogin);
    }
}
