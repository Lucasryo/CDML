using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa31IndiceDasLeituras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_LeiturasDoProntuario_Em",
                schema: "cdml",
                table: "LeiturasDoProntuario",
                column: "Em");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeiturasDoProntuario_Em",
                schema: "cdml",
                table: "LeiturasDoProntuario");
        }
    }
}
