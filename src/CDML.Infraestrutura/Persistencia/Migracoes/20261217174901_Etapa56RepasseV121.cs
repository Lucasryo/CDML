using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa56RepasseV121 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChaveDaLinha",
                schema: "cdml",
                table: "AjustesDeRepasse",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Dia",
                schema: "cdml",
                table: "AjustesDeRepasse",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChaveDaLinha",
                schema: "cdml",
                table: "AjustesDeRepasse");

            migrationBuilder.DropColumn(
                name: "Dia",
                schema: "cdml",
                table: "AjustesDeRepasse");
        }
    }
}
