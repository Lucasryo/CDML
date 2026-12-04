using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa47RodadaV111 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DiferentesDe",
                schema: "cdml",
                table: "ProfissionaisDaClinica",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "JuntadoEmId",
                schema: "cdml",
                table: "ProfissionaisDaClinica",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Medidas",
                schema: "cdml",
                table: "DocumentosClinicos",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AtendidoForaDoSistema",
                schema: "cdml",
                table: "Agendamentos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AtalhosDeTexto",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Atalho = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Texto = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AtalhosDeTexto", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AtalhosDeTexto_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MetasDaClinica",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Mes = table.Column<DateOnly>(type: "date", nullable: false),
                    AlvoId = table.Column<Guid>(type: "uuid", nullable: false),
                    OcupacaoMinima = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    FaltaMaxima = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    TicketMedio = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Receita = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    DefinidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DefinidaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    DefinidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MetasDaClinica", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NovidadesVistas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Versao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    VistoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NovidadesVistas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "portal_avaliacoes_da_consulta",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    DataDaConsulta = table.Column<DateOnly>(type: "date", nullable: false),
                    Nota = table.Column<int>(type: "integer", nullable: true),
                    Comentario = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RespondidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portal_avaliacoes_da_consulta", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portal_avaliacoes_da_consulta_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_portal_avaliacoes_da_consulta_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_portal_avaliacoes_da_consulta_ProfissionaisDaClinica_Profis~",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "portal_avisos_do_paciente",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ChegadaAvisadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AtrasoEmMinutos = table.Column<int>(type: "integer", nullable: true),
                    AtrasoAvisadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TrocasDeAtraso = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portal_avisos_do_paciente", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portal_avisos_do_paciente_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_portal_avisos_do_paciente_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "portal_pre_consultas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Respostas = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RespondidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AtualizadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CopiadaParaAEvolucaoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portal_pre_consultas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portal_pre_consultas_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_portal_pre_consultas_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AtalhosDeTexto_ProfissionalId_Atalho",
                schema: "cdml",
                table: "AtalhosDeTexto",
                columns: new[] { "ProfissionalId", "Atalho" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MetasDaClinica_Mes_AlvoId",
                schema: "cdml",
                table: "MetasDaClinica",
                columns: new[] { "Mes", "AlvoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NovidadesVistas_UsuarioId_Versao",
                schema: "cdml",
                table: "NovidadesVistas",
                columns: new[] { "UsuarioId", "Versao" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portal_avaliacoes_da_consulta_AgendamentoId",
                schema: "cdml",
                table: "portal_avaliacoes_da_consulta",
                column: "AgendamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portal_avaliacoes_da_consulta_DataDaConsulta",
                schema: "cdml",
                table: "portal_avaliacoes_da_consulta",
                column: "DataDaConsulta");

            migrationBuilder.CreateIndex(
                name: "IX_portal_avaliacoes_da_consulta_PacienteId",
                schema: "cdml",
                table: "portal_avaliacoes_da_consulta",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_avaliacoes_da_consulta_ProfissionalId",
                schema: "cdml",
                table: "portal_avaliacoes_da_consulta",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_avisos_do_paciente_AgendamentoId",
                schema: "cdml",
                table: "portal_avisos_do_paciente",
                column: "AgendamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portal_avisos_do_paciente_PacienteId",
                schema: "cdml",
                table: "portal_avisos_do_paciente",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_pre_consultas_AgendamentoId",
                schema: "cdml",
                table: "portal_pre_consultas",
                column: "AgendamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portal_pre_consultas_PacienteId",
                schema: "cdml",
                table: "portal_pre_consultas",
                column: "PacienteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AtalhosDeTexto",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "MetasDaClinica",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "NovidadesVistas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "portal_avaliacoes_da_consulta",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "portal_avisos_do_paciente",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "portal_pre_consultas",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "DiferentesDe",
                schema: "cdml",
                table: "ProfissionaisDaClinica");

            migrationBuilder.DropColumn(
                name: "JuntadoEmId",
                schema: "cdml",
                table: "ProfissionaisDaClinica");

            migrationBuilder.DropColumn(
                name: "Medidas",
                schema: "cdml",
                table: "DocumentosClinicos");

            migrationBuilder.DropColumn(
                name: "AtendidoForaDoSistema",
                schema: "cdml",
                table: "Agendamentos");
        }
    }
}
