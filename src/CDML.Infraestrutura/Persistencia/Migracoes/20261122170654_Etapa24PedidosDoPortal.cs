using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa24PedidosDoPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HorasDeReservaDoPortal",
                schema: "cdml",
                table: "PreferenciasDaRecepcao",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "TiposNoPortal",
                schema: "cdml",
                table: "PreferenciasDaRecepcao",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.CreateTable(
                name: "portal_pedidos_de_agendamento",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Fim = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ExpiraEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RespondidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RespondidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProfissionalPropostoId = table.Column<Guid>(type: "uuid", nullable: true),
                    TipoProposto = table.Column<int>(type: "integer", nullable: true),
                    DataProposta = table.Column<DateOnly>(type: "date", nullable: true),
                    InicioProposto = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    FimProposto = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portal_pedidos_de_agendamento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portal_pedidos_de_agendamento_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_portal_pedidos_de_agendamento_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_portal_pedidos_de_agendamento_ProfissionaisDaClinica_Profis~",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portal_pedidos_de_agendamento_AgendamentoId",
                schema: "cdml",
                table: "portal_pedidos_de_agendamento",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_pedidos_de_agendamento_PacienteId",
                schema: "cdml",
                table: "portal_pedidos_de_agendamento",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_pedidos_de_agendamento_ProfissionalId_Data",
                schema: "cdml",
                table: "portal_pedidos_de_agendamento",
                columns: new[] { "ProfissionalId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_portal_pedidos_de_agendamento_Situacao_ExpiraEm",
                schema: "cdml",
                table: "portal_pedidos_de_agendamento",
                columns: new[] { "Situacao", "ExpiraEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portal_pedidos_de_agendamento",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "HorasDeReservaDoPortal",
                schema: "cdml",
                table: "PreferenciasDaRecepcao");

            migrationBuilder.DropColumn(
                name: "TiposNoPortal",
                schema: "cdml",
                table: "PreferenciasDaRecepcao");
        }
    }
}
