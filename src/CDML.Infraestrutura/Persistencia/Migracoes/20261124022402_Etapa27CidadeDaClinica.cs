using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa27CidadeDaClinica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CidadeDaClinica",
                schema: "cdml",
                table: "ConfiguracaoDoFinanceiro",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UfDaClinica",
                schema: "cdml",
                table: "ConfiguracaoDoFinanceiro",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CidadeDaClinica",
                schema: "cdml",
                table: "ConfiguracaoDoFinanceiro");

            migrationBuilder.DropColumn(
                name: "UfDaClinica",
                schema: "cdml",
                table: "ConfiguracaoDoFinanceiro");
        }
    }
}
