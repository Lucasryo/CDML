using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa38SemGradeESessao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "AbreAs",
                schema: "cdml",
                table: "PreferenciasDaRecepcao",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(7, 0, 0));

            migrationBuilder.AddColumn<int>(
                name: "DiasDeFuncionamento",
                schema: "cdml",
                table: "PreferenciasDaRecepcao",
                type: "integer",
                nullable: false,
                defaultValue: 126);

            migrationBuilder.AddColumn<int>(
                name: "DuracaoPadraoEmMinutos",
                schema: "cdml",
                table: "PreferenciasDaRecepcao",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "FechaAs",
                schema: "cdml",
                table: "PreferenciasDaRecepcao",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(19, 0, 0));

            migrationBuilder.AddColumn<Guid>(
                name: "ConvenioId",
                schema: "cdml",
                table: "PrecosDoParticular",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TipoDeAtendimentoId",
                schema: "cdml",
                table: "PacotesDoCatalogo",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AbreAs",
                schema: "cdml",
                table: "PreferenciasDaRecepcao");

            migrationBuilder.DropColumn(
                name: "DiasDeFuncionamento",
                schema: "cdml",
                table: "PreferenciasDaRecepcao");

            migrationBuilder.DropColumn(
                name: "DuracaoPadraoEmMinutos",
                schema: "cdml",
                table: "PreferenciasDaRecepcao");

            migrationBuilder.DropColumn(
                name: "FechaAs",
                schema: "cdml",
                table: "PreferenciasDaRecepcao");

            migrationBuilder.DropColumn(
                name: "ConvenioId",
                schema: "cdml",
                table: "PrecosDoParticular");

            migrationBuilder.DropColumn(
                name: "TipoDeAtendimentoId",
                schema: "cdml",
                table: "PacotesDoCatalogo");
        }
    }
}
