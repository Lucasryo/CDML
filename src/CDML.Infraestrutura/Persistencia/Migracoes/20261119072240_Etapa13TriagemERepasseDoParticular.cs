using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa13TriagemERepasseDoParticular : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CalculoDoParticular",
                schema: "cdml",
                table: "RegrasDeRepasse",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Origem",
                schema: "cdml",
                table: "RegrasDeRepasse",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TipoDoAtendimento",
                schema: "cdml",
                table: "RegrasDeRepasse",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AjustesDeRepasse",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ano = table.Column<int>(type: "integer", nullable: false),
                    Mes = table.Column<int>(type: "integer", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CanceladoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AjustesDeRepasse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AjustesDeRepasse_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensDaProducaoNoFechamento",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FechamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Origem = table.Column<int>(type: "integer", nullable: false),
                    ChaveDeOrigem = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Detalhe = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorBase = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    RegraId = table.Column<Guid>(type: "uuid", nullable: true),
                    TipoDaRegra = table.Column<int>(type: "integer", nullable: true),
                    ValorDaRegra = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Regra = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    EstornadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensDaProducaoNoFechamento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItensDaProducaoNoFechamento_FechamentosDeRepasse_Fechamento~",
                        column: x => x.FechamentoId,
                        principalSchema: "cdml",
                        principalTable: "FechamentosDeRepasse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ItensDaProducaoNoFechamento_RegrasDeRepasse_RegraId",
                        column: x => x.RegraId,
                        principalSchema: "cdml",
                        principalTable: "RegrasDeRepasse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TriagensDosAtendimentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Queixa = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    PressaoSistolica = table.Column<int>(type: "integer", nullable: true),
                    PressaoDiastolica = table.Column<int>(type: "integer", nullable: true),
                    FrequenciaCardiaca = table.Column<int>(type: "integer", nullable: true),
                    FrequenciaRespiratoria = table.Column<int>(type: "integer", nullable: true),
                    Temperatura = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    Saturacao = table.Column<int>(type: "integer", nullable: true),
                    Peso = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    Altura = table.Column<int>(type: "integer", nullable: true),
                    Glicemia = table.Column<int>(type: "integer", nullable: true),
                    Dor = table.Column<int>(type: "integer", nullable: true),
                    Classificacao = table.Column<int>(type: "integer", nullable: false),
                    Sugerida = table.Column<int>(type: "integer", nullable: false),
                    JustificativaAbaixoDoSugerido = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RegistradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RegistroNoConselho = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Registros = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TriagensDosAtendimentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TriagensDosAtendimentos_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TriagensDosAtendimentos_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AjustesDeRepasse_ProfissionalId_Ano_Mes",
                schema: "cdml",
                table: "AjustesDeRepasse",
                columns: new[] { "ProfissionalId", "Ano", "Mes" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensDaProducaoNoFechamento_FechamentoId",
                schema: "cdml",
                table: "ItensDaProducaoNoFechamento",
                column: "FechamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDaProducaoNoFechamento_OrigemUmaVez",
                schema: "cdml",
                table: "ItensDaProducaoNoFechamento",
                column: "ChaveDeOrigem",
                unique: true,
                filter: "\"EstornadoEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDaProducaoNoFechamento_RegraId",
                schema: "cdml",
                table: "ItensDaProducaoNoFechamento",
                column: "RegraId");

            migrationBuilder.CreateIndex(
                name: "IX_TriagensDosAtendimentos_AgendamentoId",
                schema: "cdml",
                table: "TriagensDosAtendimentos",
                column: "AgendamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TriagensDosAtendimentos_PacienteId",
                schema: "cdml",
                table: "TriagensDosAtendimentos",
                column: "PacienteId");

            // PR #64: as regras de antes eram só de convênio. Elas passam a dizer isso (Origem = Convênio) e, se um dia
            // valerem para o particular, contam pelo líquido. As colunas novas acima já entram com 0 só para criar.
            migrationBuilder.Sql("UPDATE cdml.\"RegrasDeRepasse\" SET \"Origem\" = 2, \"CalculoDoParticular\" = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AjustesDeRepasse",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ItensDaProducaoNoFechamento",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "TriagensDosAtendimentos",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "CalculoDoParticular",
                schema: "cdml",
                table: "RegrasDeRepasse");

            migrationBuilder.DropColumn(
                name: "Origem",
                schema: "cdml",
                table: "RegrasDeRepasse");

            migrationBuilder.DropColumn(
                name: "TipoDoAtendimento",
                schema: "cdml",
                table: "RegrasDeRepasse");
        }
    }
}
