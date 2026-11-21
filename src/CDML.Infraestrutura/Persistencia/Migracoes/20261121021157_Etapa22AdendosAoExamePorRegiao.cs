using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa22AdendosAoExamePorRegiao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdendosAoExamePorRegiao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Regiao = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Achado = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Lado = table.Column<int>(type: "integer", nullable: true),
                    Estado = table.Column<int>(type: "integer", nullable: false),
                    Conduta = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdendosAoExamePorRegiao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdendosAoExamePorRegiao_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AdendosAoExamePorRegiao_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdendosAoExamePorRegiao_AtendimentoId_Regiao_RegistradoEm",
                schema: "cdml",
                table: "AdendosAoExamePorRegiao",
                columns: new[] { "AtendimentoId", "Regiao", "RegistradoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_AdendosAoExamePorRegiao_PacienteId",
                schema: "cdml",
                table: "AdendosAoExamePorRegiao",
                column: "PacienteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdendosAoExamePorRegiao",
                schema: "cdml");
        }
    }
}
