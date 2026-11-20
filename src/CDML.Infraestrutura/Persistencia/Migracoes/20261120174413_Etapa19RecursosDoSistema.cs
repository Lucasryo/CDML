using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa19RecursosDoSistema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MudancasDeRecurso",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Chave = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Escopo = table.Column<int>(type: "integer", nullable: false),
                    Alvo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AlvoNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    De = table.Column<bool>(type: "boolean", nullable: true),
                    Para = table.Column<bool>(type: "boolean", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorId = table.Column<Guid>(type: "uuid", nullable: true),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MudancasDeRecurso", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RegrasDeRecurso",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Chave = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Escopo = table.Column<int>(type: "integer", nullable: false),
                    Alvo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Ligado = table.Column<bool>(type: "boolean", nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegrasDeRecurso", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MudancasDeRecurso_Chave_Em",
                schema: "cdml",
                table: "MudancasDeRecurso",
                columns: new[] { "Chave", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_RegrasDeRecurso_Chave_Escopo_Alvo",
                schema: "cdml",
                table: "RegrasDeRecurso",
                columns: new[] { "Chave", "Escopo", "Alvo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MudancasDeRecurso",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RegrasDeRecurso",
                schema: "cdml");
        }
    }
}
