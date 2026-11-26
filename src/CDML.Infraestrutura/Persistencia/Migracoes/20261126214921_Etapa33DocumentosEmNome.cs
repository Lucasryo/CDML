using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa33DocumentosEmNome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssinanteId",
                schema: "cdml",
                table: "CentralDeDocumentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "EmitidoEmNome",
                schema: "cdml",
                table: "CentralDeDocumentos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VistoPeloAssinanteEm",
                schema: "cdml",
                table: "CentralDeDocumentos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CentralDeDocumentos_AssinanteId_EmitidoEmNome_VistoPeloAssi~",
                schema: "cdml",
                table: "CentralDeDocumentos",
                columns: new[] { "AssinanteId", "EmitidoEmNome", "VistoPeloAssinanteEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CentralDeDocumentos_AssinanteId_EmitidoEmNome_VistoPeloAssi~",
                schema: "cdml",
                table: "CentralDeDocumentos");

            migrationBuilder.DropColumn(
                name: "AssinanteId",
                schema: "cdml",
                table: "CentralDeDocumentos");

            migrationBuilder.DropColumn(
                name: "EmitidoEmNome",
                schema: "cdml",
                table: "CentralDeDocumentos");

            migrationBuilder.DropColumn(
                name: "VistoPeloAssinanteEm",
                schema: "cdml",
                table: "CentralDeDocumentos");
        }
    }
}
