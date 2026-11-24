using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa28PrecoPorEspecialidade : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Especialidade",
                schema: "cdml",
                table: "PrecosDoParticular",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TipoDeAtendimentoId",
                schema: "cdml",
                table: "PrecosDoParticular",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Especialidade",
                schema: "cdml",
                table: "PrecosDoParticular");

            migrationBuilder.DropColumn(
                name: "TipoDeAtendimentoId",
                schema: "cdml",
                table: "PrecosDoParticular");
        }
    }
}
