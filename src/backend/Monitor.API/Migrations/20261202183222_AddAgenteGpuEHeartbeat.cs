using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Monitor.API.Migrations
{
    /// <inheritdoc />
    public partial class AddAgenteGpuEHeartbeat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "UltimoHeartbeatAgenteEm",
                table: "servicos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UsaAgenteParaStatus",
                table: "servicos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "GpuNome",
                table: "metricas_servidor",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "GpuPercentual",
                table: "metricas_servidor",
                type: "double precision",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UltimoHeartbeatAgenteEm",
                table: "servicos");

            migrationBuilder.DropColumn(
                name: "UsaAgenteParaStatus",
                table: "servicos");

            migrationBuilder.DropColumn(
                name: "GpuNome",
                table: "metricas_servidor");

            migrationBuilder.DropColumn(
                name: "GpuPercentual",
                table: "metricas_servidor");
        }
    }
}
