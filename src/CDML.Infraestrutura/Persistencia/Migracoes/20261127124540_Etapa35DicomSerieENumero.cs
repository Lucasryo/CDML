using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa35DicomSerieENumero : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Serie",
                schema: "cdml",
                table: "ImagensDoExameDicom",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumeroDoExame",
                schema: "cdml",
                table: "ExamesDicom",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Serie",
                schema: "cdml",
                table: "ImagensDoExameDicom");

            migrationBuilder.DropColumn(
                name: "NumeroDoExame",
                schema: "cdml",
                table: "ExamesDicom");
        }
    }
}
