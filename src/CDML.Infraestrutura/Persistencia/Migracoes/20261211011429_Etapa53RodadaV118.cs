using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa53RodadaV118 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MesclaPedidaComId",
                schema: "cdml",
                table: "Pacientes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MesclaPedidaEm",
                schema: "cdml",
                table: "Pacientes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MesclaPedidaPorNome",
                schema: "cdml",
                table: "Pacientes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDoPedidoDeMescla",
                schema: "cdml",
                table: "Pacientes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDaRemocao",
                schema: "cdml",
                table: "ExamesDicom",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RemovidoEm",
                schema: "cdml",
                table: "ExamesDicom",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RemovidoPorId",
                schema: "cdml",
                table: "ExamesDicom",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RemovidoPorNome",
                schema: "cdml",
                table: "ExamesDicom",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDoPacienteErrado",
                schema: "cdml",
                table: "AtendimentosClinicos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PacienteErradoEm",
                schema: "cdml",
                table: "AtendimentosClinicos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PacienteErradoPorId",
                schema: "cdml",
                table: "AtendimentosClinicos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PacienteErradoPorNome",
                schema: "cdml",
                table: "AtendimentosClinicos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RegistrosRetiradosDoProntuario",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Conteudo = table.Column<string>(type: "text", nullable: false),
                    Motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CopiadoParaAtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    PorId = table.Column<Guid>(type: "uuid", nullable: true),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistrosRetiradosDoProntuario", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RegistrosRetiradosDoProntuario_AtendimentosClinicos_Atendim~",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RegistrosRetiradosDoProntuario_AtendimentoId",
                schema: "cdml",
                table: "RegistrosRetiradosDoProntuario",
                column: "AtendimentoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RegistrosRetiradosDoProntuario",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "MesclaPedidaComId",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "MesclaPedidaEm",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "MesclaPedidaPorNome",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "MotivoDoPedidoDeMescla",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "MotivoDaRemocao",
                schema: "cdml",
                table: "ExamesDicom");

            migrationBuilder.DropColumn(
                name: "RemovidoEm",
                schema: "cdml",
                table: "ExamesDicom");

            migrationBuilder.DropColumn(
                name: "RemovidoPorId",
                schema: "cdml",
                table: "ExamesDicom");

            migrationBuilder.DropColumn(
                name: "RemovidoPorNome",
                schema: "cdml",
                table: "ExamesDicom");

            migrationBuilder.DropColumn(
                name: "MotivoDoPacienteErrado",
                schema: "cdml",
                table: "AtendimentosClinicos");

            migrationBuilder.DropColumn(
                name: "PacienteErradoEm",
                schema: "cdml",
                table: "AtendimentosClinicos");

            migrationBuilder.DropColumn(
                name: "PacienteErradoPorId",
                schema: "cdml",
                table: "AtendimentosClinicos");

            migrationBuilder.DropColumn(
                name: "PacienteErradoPorNome",
                schema: "cdml",
                table: "AtendimentosClinicos");
        }
    }
}
