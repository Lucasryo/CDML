using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa21ExamesProblemasEModelos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MedidaDaSerie",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReferenciaDaSerie",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ReferenciaEhMinima",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RegiaoDoCorpo",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnidadeDaSerie",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Acompanhar",
                schema: "cdml",
                table: "ProblemasDosPacientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Cid",
                schema: "cdml",
                table: "ProblemasDosPacientes",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Desde",
                schema: "cdml",
                table: "ProblemasDosPacientes",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ResultadosDeExame",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoDeExameId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    RealizadoEm = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    Resumo = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    LaudadoPor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResultadosDeExame", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResultadosDeExame_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ResultadosDeExame_TiposDeAtendimentoDaAgenda_TipoDeExameId",
                        column: x => x.TipoDeExameId,
                        principalSchema: "cdml",
                        principalTable: "TiposDeAtendimentoDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ResultadosDeExame_PacienteId_TipoDeExameId_RealizadoEm",
                schema: "cdml",
                table: "ResultadosDeExame",
                columns: new[] { "PacienteId", "TipoDeExameId", "RealizadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_ResultadosDeExame_TipoDeExameId",
                schema: "cdml",
                table: "ResultadosDeExame",
                column: "TipoDeExameId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ResultadosDeExame",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "MedidaDaSerie",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");

            migrationBuilder.DropColumn(
                name: "ReferenciaDaSerie",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");

            migrationBuilder.DropColumn(
                name: "ReferenciaEhMinima",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");

            migrationBuilder.DropColumn(
                name: "RegiaoDoCorpo",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");

            migrationBuilder.DropColumn(
                name: "UnidadeDaSerie",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");

            migrationBuilder.DropColumn(
                name: "Acompanhar",
                schema: "cdml",
                table: "ProblemasDosPacientes");

            migrationBuilder.DropColumn(
                name: "Cid",
                schema: "cdml",
                table: "ProblemasDosPacientes");

            migrationBuilder.DropColumn(
                name: "Desde",
                schema: "cdml",
                table: "ProblemasDosPacientes");
        }
    }
}
