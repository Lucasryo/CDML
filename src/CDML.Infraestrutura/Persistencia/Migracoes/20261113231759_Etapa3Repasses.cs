using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa3Repasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FechamentosDeRepasse",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ano = table.Column<int>(type: "integer", nullable: false),
                    Mes = table.Column<int>(type: "integer", nullable: false),
                    Total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ContraparteId = table.Column<Guid>(type: "uuid", nullable: false),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: false),
                    FechadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FechadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    FechadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FechamentosDeRepasse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FechamentosDeRepasse_Contrapartes_ContraparteId",
                        column: x => x.ContraparteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FechamentosDeRepasse_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FechamentosDeRepasse_Titulos_TituloId",
                        column: x => x.TituloId,
                        principalSchema: "cdml",
                        principalTable: "Titulos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegrasDeRepasse",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: true),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    DescricaoDoProcedimento = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Base = table.Column<int>(type: "integer", nullable: false),
                    VigenteDe = table.Column<DateOnly>(type: "date", nullable: false),
                    VigenteAte = table.Column<DateOnly>(type: "date", nullable: true),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EncerradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncerradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegrasDeRepasse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RegrasDeRepasse_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RegrasDeRepasse_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensDoFechamentoDeRepasse",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FechamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    NumeroDaGuia = table.Column<long>(type: "bigint", nullable: false),
                    ItemDaGuiaId = table.Column<int>(type: "integer", nullable: false),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    DescricaoDoProcedimento = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    DataDoAtendimento = table.Column<DateOnly>(type: "date", nullable: false),
                    Base = table.Column<int>(type: "integer", nullable: false),
                    ValorBase = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    RegraId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoDaRegra = table.Column<int>(type: "integer", nullable: false),
                    ValorDaRegra = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensDoFechamentoDeRepasse", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItensDoFechamentoDeRepasse_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ItensDoFechamentoDeRepasse_FechamentosDeRepasse_FechamentoId",
                        column: x => x.FechamentoId,
                        principalSchema: "cdml",
                        principalTable: "FechamentosDeRepasse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ItensDoFechamentoDeRepasse_Guias_GuiaId",
                        column: x => x.GuiaId,
                        principalSchema: "cdml",
                        principalTable: "Guias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ItensDoFechamentoDeRepasse_RegrasDeRepasse_RegraId",
                        column: x => x.RegraId,
                        principalSchema: "cdml",
                        principalTable: "RegrasDeRepasse",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_Ano_Mes",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                columns: new[] { "Ano", "Mes" });

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_ContraparteId",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                column: "ContraparteId");

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_TituloId",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                column: "TituloId");

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeRepasse_UmPorProfissionalEMes",
                schema: "cdml",
                table: "FechamentosDeRepasse",
                columns: new[] { "ProfissionalId", "Ano", "Mes" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoFechamentoDeRepasse_ConvenioId",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoFechamentoDeRepasse_FechamentoId",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse",
                column: "FechamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoFechamentoDeRepasse_GuiaUmaVez",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse",
                columns: new[] { "GuiaId", "ItemDaGuiaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoFechamentoDeRepasse_RegraId",
                schema: "cdml",
                table: "ItensDoFechamentoDeRepasse",
                column: "RegraId");

            migrationBuilder.CreateIndex(
                name: "IX_RegrasDeRepasse_ConvenioId",
                schema: "cdml",
                table: "RegrasDeRepasse",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_RegrasDeRepasse_ProfissionalId_VigenteDe",
                schema: "cdml",
                table: "RegrasDeRepasse",
                columns: new[] { "ProfissionalId", "VigenteDe" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ItensDoFechamentoDeRepasse",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "FechamentosDeRepasse",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RegrasDeRepasse",
                schema: "cdml");
        }
    }
}
