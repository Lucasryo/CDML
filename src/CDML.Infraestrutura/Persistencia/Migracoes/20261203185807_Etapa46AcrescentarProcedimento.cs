using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa46AcrescentarProcedimento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "AtendimentoId",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<bool>(
                name: "AcrescentadoNaRecepcao",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDaRemocao",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDoValor",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AcrescentadoNaRecepcao",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos");

            migrationBuilder.DropColumn(
                name: "MotivoDaRemocao",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos");

            migrationBuilder.DropColumn(
                name: "MotivoDoValor",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos");

            migrationBuilder.AlterColumn<Guid>(
                name: "AtendimentoId",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
