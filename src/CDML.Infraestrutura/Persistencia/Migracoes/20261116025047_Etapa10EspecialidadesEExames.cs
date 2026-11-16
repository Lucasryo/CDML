using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa10EspecialidadesEExames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Local",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Parceiro",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EspecialidadesDaClinica",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TituloDoProfissional = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EspecialidadesDaClinica", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EspecialidadesDaClinica_Nome",
                schema: "cdml",
                table: "EspecialidadesDaClinica",
                column: "Nome",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EspecialidadesDaClinica",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "Local",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");

            migrationBuilder.DropColumn(
                name: "Parceiro",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");
        }
    }
}
