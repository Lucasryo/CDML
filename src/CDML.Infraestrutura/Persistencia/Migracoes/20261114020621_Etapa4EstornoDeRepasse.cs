using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa4EstornoDeRepasse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ItensDoFechamentoDeRepasse_GuiaUmaVez",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse");

            migrationBuilder.DropIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EstornadoEm",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EstornadoEm",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EstornadoPorId",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EstornadoPorNome",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDoEstorno",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoFechamentoDeRepasse_GuiaUmaVez",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse",
                columns: new[] { "GuiaId", "ItemDaGuiaId" },
                unique: true,
                filter: "\"EstornadoEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                columns: new[] { "ProfissionalId", "Ano", "Mes" },
                unique: true,
                filter: "\"EstornadoEm\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ItensDoFechamentoDeRepasse_GuiaUmaVez",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse");

            migrationBuilder.DropIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.DropColumn(
                name: "EstornadoEm",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse");

            migrationBuilder.DropColumn(
                name: "EstornadoEm",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.DropColumn(
                name: "EstornadoPorId",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.DropColumn(
                name: "EstornadoPorNome",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.DropColumn(
                name: "MotivoDoEstorno",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "cdml",
                table: "FechamentosDeRepasse");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoFechamentoDeRepasse_GuiaUmaVez",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse",
                columns: new[] { "GuiaId", "ItemDaGuiaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                columns: new[] { "ProfissionalId", "Ano", "Mes" },
                unique: true);
        }
    }
}
