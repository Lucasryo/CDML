using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa39ConvenioSemAns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EhOperadoraAns",
                schema: "cdml",
                table: "ConveniosDeFaturamento",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TabelaDoConvenioId",
                schema: "cdml",
                table: "Agendamentos",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EhOperadoraAns",
                schema: "cdml",
                table: "ConveniosDeFaturamento");

            migrationBuilder.DropColumn(
                name: "TabelaDoConvenioId",
                schema: "cdml",
                table: "Agendamentos");
        }
    }
}
