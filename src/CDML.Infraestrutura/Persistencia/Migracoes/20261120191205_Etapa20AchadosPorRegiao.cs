using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa20AchadosPorRegiao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AchadosPorRegiao",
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
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AchadosPorRegiao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AchadosPorRegiao_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AchadosPorRegiao_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AchadosPorRegiao_AtendimentoId_Regiao",
                schema: "cdml",
                table: "AchadosPorRegiao",
                columns: new[] { "AtendimentoId", "Regiao" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AchadosPorRegiao_PacienteId",
                schema: "cdml",
                table: "AchadosPorRegiao",
                column: "PacienteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AchadosPorRegiao",
                schema: "cdml");
        }
    }
}
