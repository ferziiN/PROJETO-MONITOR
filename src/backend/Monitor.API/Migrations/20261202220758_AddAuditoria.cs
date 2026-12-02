using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Monitor.API.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditoria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "registros_auditoria",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<int>(type: "integer", nullable: true),
                    UsuarioLogin = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    UsuarioNome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Categoria = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Acao = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    EntidadeTipo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EntidadeId = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    EntidadeNome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Detalhes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    IpOrigem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_registros_auditoria", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_registros_auditoria_Categoria",
                table: "registros_auditoria",
                column: "Categoria");

            migrationBuilder.CreateIndex(
                name: "IX_registros_auditoria_CriadoEm",
                table: "registros_auditoria",
                column: "CriadoEm");

            migrationBuilder.CreateIndex(
                name: "IX_registros_auditoria_UsuarioLogin",
                table: "registros_auditoria",
                column: "UsuarioLogin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "registros_auditoria");
        }
    }
}
