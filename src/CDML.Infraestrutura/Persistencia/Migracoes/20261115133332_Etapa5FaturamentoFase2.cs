using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa5FaturamentoFase2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ValorAbatidoDoTitulo",
                schema: "cdml",
                table: "Guias",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorDevolvidoAoTitulo",
                schema: "cdml",
                table: "Guias",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorRecuperado",
                schema: "cdml",
                table: "Guias",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Cnes",
                schema: "cdml",
                table: "ConfiguracaoDoFinanceiro",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AjustesDeValorDosTitulos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParcelaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    Origem = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ReferenciaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    FeitoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FeitoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    FeitoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AjustesDeValorDosTitulos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AjustesDeValorDosTitulos_Parcelas_ParcelaId",
                        column: x => x.ParcelaId,
                        principalSchema: "cdml",
                        principalTable: "Parcelas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AjustesDeValorDosTitulos_Titulos_TituloId",
                        column: x => x.TituloId,
                        principalSchema: "cdml",
                        principalTable: "Titulos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LotesDeGuias",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<long>(type: "bigint", nullable: false),
                    Sequencial = table.Column<long>(type: "bigint", nullable: false),
                    Competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorTotal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    VersaoTiss = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    NomeDoArquivo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Hash = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Arquivo = table.Column<byte[]>(type: "bytea", nullable: false),
                    GeradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GeradoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    GeradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EntregueEm = table.Column<DateOnly>(type: "date", nullable: true),
                    Protocolo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    EntregaRegistradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EntregaRegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CanceladoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CanceladoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotesDeGuias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LotesDeGuias_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MetasDeReceita",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    Fim = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    DefinidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DefinidaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    DefinidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MetasDeReceita", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecursosDeGlosa",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GuiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Etapa = table.Column<int>(type: "integer", nullable: false),
                    Justificativa = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ValorRecorrido = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    PreparadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PreparadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EnviadoEm = table.Column<DateOnly>(type: "date", nullable: true),
                    Protocolo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    EnvioRegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EnvioRegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RespondidoEm = table.Column<DateOnly>(type: "date", nullable: true),
                    Resultado = table.Column<int>(type: "integer", nullable: true),
                    ValorRecuperado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    RespostaRegistradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RespostaRegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecursosDeGlosa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecursosDeGlosa_Guias_GuiaId",
                        column: x => x.GuiaId,
                        principalSchema: "cdml",
                        principalTable: "Guias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GuiasDosLotes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    NumeroDaGuia = table.Column<long>(type: "bigint", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CanceladaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuiasDosLotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GuiasDosLotes_Guias_GuiaId",
                        column: x => x.GuiaId,
                        principalSchema: "cdml",
                        principalTable: "Guias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GuiasDosLotes_LotesDeGuias_LoteId",
                        column: x => x.LoteId,
                        principalSchema: "cdml",
                        principalTable: "LotesDeGuias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AlteracoesDeMetaDeReceita",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MetaId = table.Column<Guid>(type: "uuid", nullable: false),
                    ValorAnterior = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ValorNovo = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorId = table.Column<Guid>(type: "uuid", nullable: true),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlteracoesDeMetaDeReceita", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AlteracoesDeMetaDeReceita_MetasDeReceita_MetaId",
                        column: x => x.MetaId,
                        principalSchema: "cdml",
                        principalTable: "MetasDeReceita",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AjustesDeValorDosTitulos_Competencia",
                schema: "cdml",
                table: "AjustesDeValorDosTitulos",
                column: "Competencia");

            migrationBuilder.CreateIndex(
                name: "IX_AjustesDeValorDosTitulos_ParcelaId",
                schema: "cdml",
                table: "AjustesDeValorDosTitulos",
                column: "ParcelaId");

            migrationBuilder.CreateIndex(
                name: "IX_AjustesDeValorDosTitulos_ReferenciaId",
                schema: "cdml",
                table: "AjustesDeValorDosTitulos",
                column: "ReferenciaId");

            migrationBuilder.CreateIndex(
                name: "IX_AjustesDeValorDosTitulos_TituloId",
                schema: "cdml",
                table: "AjustesDeValorDosTitulos",
                column: "TituloId");

            migrationBuilder.CreateIndex(
                name: "IX_AlteracoesDeMetaDeReceita_MetaId_Em",
                schema: "cdml",
                table: "AlteracoesDeMetaDeReceita",
                columns: new[] { "MetaId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_GuiasDosLotes_GuiaUmaVez",
                schema: "cdml",
                table: "GuiasDosLotes",
                column: "GuiaId",
                unique: true,
                filter: "\"CanceladaEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GuiasDosLotes_LoteId",
                schema: "cdml",
                table: "GuiasDosLotes",
                column: "LoteId");

            migrationBuilder.CreateIndex(
                name: "IX_LotesDeGuias_GeradoEm",
                schema: "cdml",
                table: "LotesDeGuias",
                column: "GeradoEm");

            migrationBuilder.CreateIndex(
                name: "IX_LotesDeGuias_NumeroPorConvenio",
                schema: "cdml",
                table: "LotesDeGuias",
                columns: new[] { "ConvenioId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LotesDeGuias_Sequencial",
                schema: "cdml",
                table: "LotesDeGuias",
                column: "Sequencial",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MetasDeReceita_Tipo_Inicio",
                schema: "cdml",
                table: "MetasDeReceita",
                columns: new[] { "Tipo", "Inicio" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecursosDeGlosa_Etapa",
                schema: "cdml",
                table: "RecursosDeGlosa",
                column: "Etapa");

            migrationBuilder.CreateIndex(
                name: "IX_RecursosDeGlosa_UmPorGuia",
                schema: "cdml",
                table: "RecursosDeGlosa",
                column: "GuiaId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AjustesDeValorDosTitulos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "AlteracoesDeMetaDeReceita",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "GuiasDosLotes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RecursosDeGlosa",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "MetasDeReceita",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "LotesDeGuias",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "ValorAbatidoDoTitulo",
                schema: "cdml",
                table: "Guias");

            migrationBuilder.DropColumn(
                name: "ValorDevolvidoAoTitulo",
                schema: "cdml",
                table: "Guias");

            migrationBuilder.DropColumn(
                name: "ValorRecuperado",
                schema: "cdml",
                table: "Guias");

            migrationBuilder.DropColumn(
                name: "Cnes",
                schema: "cdml",
                table: "ConfiguracaoDoFinanceiro");
        }
    }
}
