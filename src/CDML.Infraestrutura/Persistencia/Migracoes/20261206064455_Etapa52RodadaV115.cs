using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa52RodadaV115 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "portal_orcamentos_enviados",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrcamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    HashDoToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    NumeroDoOrcamento = table.Column<int>(type: "integer", nullable: false),
                    ItensCongelados = table.Column<string>(type: "text", nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Desconto = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ValidoAte = table.Column<DateOnly>(type: "date", nullable: false),
                    Condicoes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    TextoCongelado = table.Column<string>(type: "text", nullable: false),
                    ImpressaoDoTexto = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EnviadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EnviadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RevogadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevogadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VistoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AceitoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RecusadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MotivoDaRecusa = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    EnderecoDaDecisao = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TextoAceito = table.Column<string>(type: "text", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portal_orcamentos_enviados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portal_orcamentos_enviados_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_portal_orcamentos_enviados_OrcamentosDoParticular_Orcamento~",
                        column: x => x.OrcamentoId,
                        principalSchema: "cdml",
                        principalTable: "OrcamentosDoParticular",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "recepcao_decisoes_sobre_sugestoes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Chave = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Decisao = table.Column<int>(type: "integer", nullable: false),
                    Ate = table.Column<DateOnly>(type: "date", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorUsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recepcao_decisoes_sobre_sugestoes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TeleconsultasDosAgendamentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    MarcadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LinkExterno = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AceiteEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VersaoDoAceite = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Sala = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SalaAbertaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SalaEncerradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeleconsultasDosAgendamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeleconsultasDosAgendamentos_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portal_orcamentos_enviados_HashDoToken",
                schema: "cdml",
                table: "portal_orcamentos_enviados",
                column: "HashDoToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portal_orcamentos_enviados_OrcamentoId",
                schema: "cdml",
                table: "portal_orcamentos_enviados",
                column: "OrcamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_orcamentos_enviados_PacienteId",
                schema: "cdml",
                table: "portal_orcamentos_enviados",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_portal_orcamentos_enviados_UmLinkAtivo",
                schema: "cdml",
                table: "portal_orcamentos_enviados",
                column: "OrcamentoId",
                unique: true,
                filter: "\"RevogadoEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_recepcao_decisoes_sobre_sugestoes_Chave_Em",
                schema: "cdml",
                table: "recepcao_decisoes_sobre_sugestoes",
                columns: new[] { "Chave", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_TeleconsultasDosAgendamentos_AgendamentoId",
                schema: "cdml",
                table: "TeleconsultasDosAgendamentos",
                column: "AgendamentoId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portal_orcamentos_enviados",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "recepcao_decisoes_sobre_sugestoes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "TeleconsultasDosAgendamentos",
                schema: "cdml");
        }
    }
}
