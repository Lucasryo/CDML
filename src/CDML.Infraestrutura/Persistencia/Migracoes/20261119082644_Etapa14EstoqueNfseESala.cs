using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa14EstoqueNfseESala : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConfiguracaoDaNfse",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemDaListaDeServicos = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    CodigoDeTributacaoMunicipal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    AliquotaDoIss = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracaoDaNfse", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ExecucoesNaSala",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcedimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Desfecho = table.Column<int>(type: "integer", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RegistradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RegistroNoConselho = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExecucoesNaSala", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExecucoesNaSala_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExecucoesNaSala_ProcedimentosNosAtendimentos_ProcedimentoId",
                        column: x => x.ProcedimentoId,
                        principalSchema: "cdml",
                        principalTable: "ProcedimentosNosAtendimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensDeEstoque",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Unidade = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EstoqueMinimo = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    CustoMedio = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensDeEstoque", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NotasFiscaisDeServico",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MovimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    TomadorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tomador = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CpfDoTomador = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    DataDoServico = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Discriminacao = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: false),
                    ItemDaListaDeServicos = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    AliquotaDoIss = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    Iss = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CodigoDeVerificacao = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    EmitidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EmitidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CanceladaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotasFiscaisDeServico", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotasFiscaisDeServico_Contrapartes_TomadorId",
                        column: x => x.TomadorId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NotasFiscaisDeServico_Movimentos_MovimentoId",
                        column: x => x.MovimentoId,
                        principalSchema: "cdml",
                        principalTable: "Movimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensDosKits",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantidade = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensDosKits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItensDosKits_ItensDeEstoque_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "cdml",
                        principalTable: "ItensDeEstoque",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MovimentosDeEstoque",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Quantidade = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    CustoUnitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Lote = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Validade = table.Column<DateOnly>(type: "date", nullable: true),
                    Documento = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    FornecedorId = table.Column<Guid>(type: "uuid", nullable: true),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    EstornaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimentosDeEstoque", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimentosDeEstoque_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosDeEstoque_Contrapartes_FornecedorId",
                        column: x => x.FornecedorId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MovimentosDeEstoque_ItensDeEstoque_ItemId",
                        column: x => x.ItemId,
                        principalSchema: "cdml",
                        principalTable: "ItensDeEstoque",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExecucoesNaSala_AgendamentoId",
                schema: "cdml",
                table: "ExecucoesNaSala",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ExecucoesNaSala_ProcedimentoId",
                schema: "cdml",
                table: "ExecucoesNaSala",
                column: "ProcedimentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItensDeEstoque_Nome",
                schema: "cdml",
                table: "ItensDeEstoque",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ItensDosKits_ItemId",
                schema: "cdml",
                table: "ItensDosKits",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDosKits_Tipo_CodigoDoProcedimento",
                schema: "cdml",
                table: "ItensDosKits",
                columns: new[] { "Tipo", "CodigoDoProcedimento" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosDeEstoque_AgendamentoId",
                schema: "cdml",
                table: "MovimentosDeEstoque",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosDeEstoque_EstornaId",
                schema: "cdml",
                table: "MovimentosDeEstoque",
                column: "EstornaId",
                unique: true,
                filter: "\"EstornaId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosDeEstoque_FornecedorId",
                schema: "cdml",
                table: "MovimentosDeEstoque",
                column: "FornecedorId");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentosDeEstoque_ItemId",
                schema: "cdml",
                table: "MovimentosDeEstoque",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_NotasFiscaisDeServico_Situacao_DataDoServico",
                schema: "cdml",
                table: "NotasFiscaisDeServico",
                columns: new[] { "Situacao", "DataDoServico" });

            migrationBuilder.CreateIndex(
                name: "IX_NotasFiscaisDeServico_TomadorId",
                schema: "cdml",
                table: "NotasFiscaisDeServico",
                column: "TomadorId");

            migrationBuilder.CreateIndex(
                name: "IX_NotasFiscaisDeServico_UmaPorRecebimento",
                schema: "cdml",
                table: "NotasFiscaisDeServico",
                column: "MovimentoId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracaoDaNfse",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ExecucoesNaSala",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ItensDosKits",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "MovimentosDeEstoque",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "NotasFiscaisDeServico",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ItensDeEstoque",
                schema: "cdml");
        }
    }
}
