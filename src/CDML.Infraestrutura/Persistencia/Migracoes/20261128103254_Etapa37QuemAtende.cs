using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa37QuemAtende : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "LigacaoDispensada",
                schema: "cdml",
                table: "EspecialidadesDaClinica",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TextoALigar",
                schema: "cdml",
                table: "EspecialidadesDaClinica",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TextoConferidoEm",
                schema: "cdml",
                table: "EspecialidadesDaClinica",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProfissionaisDasEspecialidades",
                schema: "cdml",
                columns: table => new
                {
                    EspecialidadeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    LigadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LigadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfissionaisDasEspecialidades", x => new { x.EspecialidadeId, x.ProfissionalId });
                    table.ForeignKey(
                        name: "FK_ProfissionaisDasEspecialidades_EspecialidadesDaClinica_Espe~",
                        column: x => x.EspecialidadeId,
                        principalSchema: "cdml",
                        principalTable: "EspecialidadesDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProfissionaisDasEspecialidades_ProfissionaisDaClinica_Profi~",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProfissionaisDasEspecialidades_ProfissionalId",
                schema: "cdml",
                table: "ProfissionaisDasEspecialidades",
                column: "ProfissionalId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProfissionaisDasEspecialidades",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "LigacaoDispensada",
                schema: "cdml",
                table: "EspecialidadesDaClinica");

            migrationBuilder.DropColumn(
                name: "TextoALigar",
                schema: "cdml",
                table: "EspecialidadesDaClinica");

            migrationBuilder.DropColumn(
                name: "TextoConferidoEm",
                schema: "cdml",
                table: "EspecialidadesDaClinica");
        }
    }
}
