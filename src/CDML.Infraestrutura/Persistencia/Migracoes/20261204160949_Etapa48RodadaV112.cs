using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa48RodadaV112 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "cdml",
                table: "Movimentos",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RemarcadoDeData",
                schema: "cdml",
                table: "Agendamentos",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RemarcadoDeEncaixe",
                schema: "cdml",
                table: "Agendamentos",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "RemarcadoDeInicio",
                schema: "cdml",
                table: "Agendamentos",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RemarcadoDeProfissionalId",
                schema: "cdml",
                table: "Agendamentos",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "cdml",
                table: "Movimentos");

            migrationBuilder.DropColumn(
                name: "RemarcadoDeData",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "RemarcadoDeEncaixe",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "RemarcadoDeInicio",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "RemarcadoDeProfissionalId",
                schema: "cdml",
                table: "Agendamentos");
        }
    }
}
