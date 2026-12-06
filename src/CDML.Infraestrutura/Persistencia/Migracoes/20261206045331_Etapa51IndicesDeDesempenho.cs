using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <summary>
    /// Só acrescenta três índices medidos com EXPLAIN (docs/decisoes/banco-desempenho-e-indices.md). Sem CONCURRENTLY: a migração
    /// roda numa transação. A troca azul/verde migra com a versão anterior no ar: enquanto cada CREATE INDEX dura, as gravações
    /// naquela tabela esperam (as leituras seguem). Medido com 4 anos fictícios de uma clínica pequena (trilha com 350 mil linhas):
    /// os três juntos em 0,2 s.
    /// </summary>
    public partial class Etapa51IndicesDeDesempenho : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TrilhaDoFinanceiro_EntidadeId",
                schema: "cdml",
                table: "TrilhaDoFinanceiro",
                column: "EntidadeId");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_ContraparteId_RegistradoEm",
                schema: "cdml",
                table: "Movimentos",
                columns: new[] { "ContraparteId", "RegistradoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_Contrapartes_Tipo_CriadaEm",
                schema: "cdml",
                table: "Contrapartes",
                columns: new[] { "Tipo", "CriadaEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrilhaDoFinanceiro_EntidadeId",
                schema: "cdml",
                table: "TrilhaDoFinanceiro");

            migrationBuilder.DropIndex(
                name: "IX_Movimentos_ContraparteId_RegistradoEm",
                schema: "cdml",
                table: "Movimentos");

            migrationBuilder.DropIndex(
                name: "IX_Contrapartes_Tipo_CriadaEm",
                schema: "cdml",
                table: "Contrapartes");
        }
    }
}
