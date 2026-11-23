using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa26ImportacaoAmplimed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImportadoDe",
                schema: "cdml",
                table: "AtendimentosClinicos",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DocumentosImportados",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Texto = table.Column<string>(type: "text", nullable: false),
                    Sistema = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    AutorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ImportadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentosImportados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentosImportados_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentosImportados_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentosImportados_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrigensImportadas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Sistema = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Tabela = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IdDeOrigem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Entidade = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IdNoCdml = table.Column<Guid>(type: "uuid", nullable: false),
                    ImportadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrigensImportadas", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosImportados_AtendimentoId",
                schema: "cdml",
                table: "DocumentosImportados",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosImportados_PacienteId_Em",
                schema: "cdml",
                table: "DocumentosImportados",
                columns: new[] { "PacienteId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosImportados_ProfissionalId",
                schema: "cdml",
                table: "DocumentosImportados",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_OrigensImportadas_Entidade_IdNoCdml",
                schema: "cdml",
                table: "OrigensImportadas",
                columns: new[] { "Entidade", "IdNoCdml" });

            migrationBuilder.CreateIndex(
                name: "IX_OrigensImportadas_Sistema_Tabela_IdDeOrigem",
                schema: "cdml",
                table: "OrigensImportadas",
                columns: new[] { "Sistema", "Tabela", "IdDeOrigem" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentosImportados",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "OrigensImportadas",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "ImportadoDe",
                schema: "cdml",
                table: "AtendimentosClinicos");
        }
    }
}
