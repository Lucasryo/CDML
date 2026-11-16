using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa9Retencao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConfiguracaoDaRetencao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvitesLigados = table.Column<bool>(type: "boolean", nullable: false),
                    PrecoPorMensagem = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: true),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracaoDaRetencao", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PreferenciasDeRetencao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AceitaConvites = table.Column<bool>(type: "boolean", nullable: false),
                    OrigemDoAceite = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AceiteEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AceitePorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    NaoRecebe = table.Column<bool>(type: "boolean", nullable: false),
                    MotivoDeNaoReceber = table.Column<int>(type: "integer", nullable: true),
                    ObservacaoDeNaoReceber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    NaoRecebeDesde = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NaoRecebePorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PreferenciasDeRetencao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PreferenciasDeRetencao_Contrapartes_Id",
                        column: x => x.Id,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegrasDeRetencao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Dias = table.Column<int>(type: "integer", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Especialidade = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    TipoDeAtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    IdadeMinima = table.Column<int>(type: "integer", nullable: true),
                    IdadeMaxima = table.Column<int>(type: "integer", nullable: true),
                    Pagamento = table.Column<int>(type: "integer", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: true),
                    Modelo = table.Column<int>(type: "integer", nullable: false),
                    IntervaloEmDias = table.Column<int>(type: "integer", nullable: false),
                    JanelaDoResultadoEmDias = table.Column<int>(type: "integer", nullable: false),
                    VigenteDesde = table.Column<DateOnly>(type: "date", nullable: false),
                    VigenteAte = table.Column<DateOnly>(type: "date", nullable: true),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DesativadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DesativadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegrasDeRetencao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RegrasDeRetencao_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RegrasDeRetencao_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RegrasDeRetencao_TiposDeAtendimentoDaAgenda_TipoDeAtendimen~",
                        column: x => x.TipoDeAtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "TiposDeAtendimentoDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConvitesDeRetencao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegraId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Meio = table.Column<int>(type: "integer", nullable: false),
                    MensagemId = table.Column<Guid>(type: "uuid", nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Resumo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Resposta = table.Column<int>(type: "integer", nullable: false),
                    RespondidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConvitesDeRetencao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConvitesDeRetencao_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConvitesDeRetencao_MensagensDeWhatsApp_MensagemId",
                        column: x => x.MensagemId,
                        principalSchema: "cdml",
                        principalTable: "MensagensDeWhatsApp",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConvitesDeRetencao_RegrasDeRetencao_RegraId",
                        column: x => x.RegraId,
                        principalSchema: "cdml",
                        principalTable: "RegrasDeRetencao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DispensasDaRetencao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegraId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ate = table.Column<DateOnly>(type: "date", nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispensasDaRetencao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DispensasDaRetencao_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DispensasDaRetencao_RegrasDeRetencao_RegraId",
                        column: x => x.RegraId,
                        principalSchema: "cdml",
                        principalTable: "RegrasDeRetencao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConvitesDeRetencao_Em",
                schema: "cdml",
                table: "ConvitesDeRetencao",
                column: "Em");

            migrationBuilder.CreateIndex(
                name: "IX_ConvitesDeRetencao_MensagemId",
                schema: "cdml",
                table: "ConvitesDeRetencao",
                column: "MensagemId",
                unique: true,
                filter: "\"MensagemId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ConvitesDeRetencao_PacienteId",
                schema: "cdml",
                table: "ConvitesDeRetencao",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_ConvitesDeRetencao_RegraId_PacienteId_Em",
                schema: "cdml",
                table: "ConvitesDeRetencao",
                columns: new[] { "RegraId", "PacienteId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_DispensasDaRetencao_PacienteId_RegraId",
                schema: "cdml",
                table: "DispensasDaRetencao",
                columns: new[] { "PacienteId", "RegraId" });

            migrationBuilder.CreateIndex(
                name: "IX_DispensasDaRetencao_RegraId",
                schema: "cdml",
                table: "DispensasDaRetencao",
                column: "RegraId");

            migrationBuilder.CreateIndex(
                name: "IX_RegrasDeRetencao_ConvenioId",
                schema: "cdml",
                table: "RegrasDeRetencao",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_RegrasDeRetencao_ProfissionalId",
                schema: "cdml",
                table: "RegrasDeRetencao",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_RegrasDeRetencao_TipoDeAtendimentoId",
                schema: "cdml",
                table: "RegrasDeRetencao",
                column: "TipoDeAtendimentoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracaoDaRetencao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ConvitesDeRetencao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "DispensasDaRetencao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PreferenciasDeRetencao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RegrasDeRetencao",
                schema: "cdml");
        }
    }
}
