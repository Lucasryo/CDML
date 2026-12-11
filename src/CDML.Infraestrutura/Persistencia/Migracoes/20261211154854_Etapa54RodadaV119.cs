using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa54RodadaV119 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CorrigeId",
                schema: "cdml",
                table: "CentralDeDocumentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubstituidoPorId",
                schema: "cdml",
                table: "CentralDeDocumentos",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CorrigeId",
                schema: "cdml",
                table: "CentralDeDocumentos");

            migrationBuilder.DropColumn(
                name: "SubstituidoPorId",
                schema: "cdml",
                table: "CentralDeDocumentos");
        }
    }
}
