using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa15AcessoDoPacienteAoPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "portal_acessos_pacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Usuario = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    HashDaSenha = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TrocarSenhaNoProximoAcesso = table.Column<bool>(type: "boolean", nullable: false),
                    FalhasSeguidas = table.Column<int>(type: "integer", nullable: false),
                    BloqueadoAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CarimboDeSeguranca = table.Column<Guid>(type: "uuid", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPor = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    UltimaEntradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SenhaGeradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_portal_acessos_pacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_portal_acessos_pacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_portal_acessos_pacientes_PacienteId",
                schema: "cdml",
                table: "portal_acessos_pacientes",
                column: "PacienteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_portal_acessos_pacientes_Usuario",
                schema: "cdml",
                table: "portal_acessos_pacientes",
                column: "Usuario",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "portal_acessos_pacientes",
                schema: "cdml");
        }
    }
}
