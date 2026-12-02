using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa42ExamesTrazidosNoAgendamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AgendamentoId",
                schema: "cdml",
                table: "AnexosDosPacientes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApagadoEm",
                schema: "cdml",
                table: "AnexosDosPacientes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApagadoPorNome",
                schema: "cdml",
                table: "AnexosDosPacientes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDaExclusao",
                schema: "cdml",
                table: "AnexosDosPacientes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AnexosDosPacientes_AgendamentoId",
                schema: "cdml",
                table: "AnexosDosPacientes",
                column: "AgendamentoId");

            migrationBuilder.AddForeignKey(
                name: "FK_AnexosDosPacientes_Agendamentos_AgendamentoId",
                schema: "cdml",
                table: "AnexosDosPacientes",
                column: "AgendamentoId",
                principalSchema: "cdml",
                principalTable: "Agendamentos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AnexosDosPacientes_Agendamentos_AgendamentoId",
                schema: "cdml",
                table: "AnexosDosPacientes");

            migrationBuilder.DropIndex(
                name: "IX_AnexosDosPacientes_AgendamentoId",
                schema: "cdml",
                table: "AnexosDosPacientes");

            migrationBuilder.DropColumn(
                name: "AgendamentoId",
                schema: "cdml",
                table: "AnexosDosPacientes");

            migrationBuilder.DropColumn(
                name: "ApagadoEm",
                schema: "cdml",
                table: "AnexosDosPacientes");

            migrationBuilder.DropColumn(
                name: "ApagadoPorNome",
                schema: "cdml",
                table: "AnexosDosPacientes");

            migrationBuilder.DropColumn(
                name: "MotivoDaExclusao",
                schema: "cdml",
                table: "AnexosDosPacientes");
        }
    }
}
