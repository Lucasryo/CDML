using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa16RecadosInternos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "recepcao_recados_internos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DeId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeNome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ParaTodos = table.Column<bool>(type: "boolean", nullable: false),
                    ParaUsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    ParaNome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Assunto = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Texto = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Urgente = table.Column<bool>(type: "boolean", nullable: false),
                    EnviadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recepcao_recados_internos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "recepcao_recados_internos_leituras",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecadoId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    LidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recepcao_recados_internos_leituras", x => x.Id);
                    table.ForeignKey(
                        name: "FK_recepcao_recados_internos_leituras_recepcao_recados_interno~",
                        column: x => x.RecadoId,
                        principalSchema: "cdml",
                        principalTable: "recepcao_recados_internos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_recepcao_recados_internos_DeId_EnviadoEm",
                schema: "cdml",
                table: "recepcao_recados_internos",
                columns: new[] { "DeId", "EnviadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_recepcao_recados_internos_ParaTodos_EnviadoEm",
                schema: "cdml",
                table: "recepcao_recados_internos",
                columns: new[] { "ParaTodos", "EnviadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_recepcao_recados_internos_ParaUsuarioId_EnviadoEm",
                schema: "cdml",
                table: "recepcao_recados_internos",
                columns: new[] { "ParaUsuarioId", "EnviadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_recepcao_recados_internos_leituras_RecadoId_UsuarioId",
                schema: "cdml",
                table: "recepcao_recados_internos_leituras",
                columns: new[] { "RecadoId", "UsuarioId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "recepcao_recados_internos_leituras",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "recepcao_recados_internos",
                schema: "cdml");
        }
    }
}
