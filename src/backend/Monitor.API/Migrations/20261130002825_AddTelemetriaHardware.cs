using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Monitor.API.Migrations
{
    /// <inheritdoc />
    public partial class AddTelemetriaHardware : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AgenteToken",
                table: "servicos",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "metricas_servidor",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ServicoId = table.Column<int>(type: "integer", nullable: false),
                    CpuPercentual = table.Column<double>(type: "double precision", nullable: false),
                    RamPercentual = table.Column<double>(type: "double precision", nullable: false),
                    DiscoPercentual = table.Column<double>(type: "double precision", nullable: false),
                    RamUsadaMb = table.Column<double>(type: "double precision", nullable: true),
                    RamTotalMb = table.Column<double>(type: "double precision", nullable: true),
                    DiscoUsadoGb = table.Column<double>(type: "double precision", nullable: true),
                    DiscoTotalGb = table.Column<double>(type: "double precision", nullable: true),
                    Hostname = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    SistemaOperacional = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ColetadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_metricas_servidor", x => x.Id);
                    table.ForeignKey(
                        name: "FK_metricas_servidor_servicos_ServicoId",
                        column: x => x.ServicoId,
                        principalTable: "servicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_servicos_AgenteToken",
                table: "servicos",
                column: "AgenteToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_metricas_servidor_ColetadoEm",
                table: "metricas_servidor",
                column: "ColetadoEm");

            migrationBuilder.CreateIndex(
                name: "IX_metricas_servidor_ServicoId_ColetadoEm",
                table: "metricas_servidor",
                columns: new[] { "ServicoId", "ColetadoEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "metricas_servidor");

            migrationBuilder.DropIndex(
                name: "IX_servicos_AgenteToken",
                table: "servicos");

            migrationBuilder.DropColumn(
                name: "AgenteToken",
                table: "servicos");
        }
    }
}
