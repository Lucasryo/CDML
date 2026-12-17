using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa55RepasseDoDia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.AddColumn<DateOnly>(
                name: "Dia",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_ProfissionalId_Dia",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                columns: new[] { "ProfissionalId", "Dia" });

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                columns: new[] { "ProfissionalId", "Ano", "Mes" },
                unique: true,
                filter: "\"EstornadoEm\" IS NULL AND \"Dia\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FechamentosDeRepasse_ProfissionalId_Dia",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.DropIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.DropColumn(
                name: "Dia",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                columns: new[] { "ProfissionalId", "Ano", "Mes" },
                unique: true,
                filter: "\"EstornadoEm\" IS NULL");
        }
    }
}
