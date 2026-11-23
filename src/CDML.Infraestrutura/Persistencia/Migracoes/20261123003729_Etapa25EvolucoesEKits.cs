using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa25EvolucoesEKits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Compartilhado",
                schema: "cdml",
                table: "ModelosDeTexto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "KitsDeDiagnostico",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Cids = table.Column<string[]>(type: "text[]", nullable: false),
                    TextoDaEvolucao = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ItensDaReceita = table.Column<string[]>(type: "text[]", nullable: false),
                    Orientacoes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Exames = table.Column<string[]>(type: "text[]", nullable: false),
                    RetornoEmDias = table.Column<int>(type: "integer", nullable: true),
                    Compartilhado = table.Column<bool>(type: "boolean", nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KitsDeDiagnostico", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KitsDeDiagnostico_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KitsDeDiagnostico_ProfissionalId_Ativo",
                schema: "cdml",
                table: "KitsDeDiagnostico",
                columns: new[] { "ProfissionalId", "Ativo" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KitsDeDiagnostico",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "Compartilhado",
                schema: "cdml",
                table: "ModelosDeTexto");
        }
    }
}
