using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa45AssinaturaDoProfissional : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AssinaturaArquivo",
                schema: "cdml",
                table: "ProfissionaisDaClinica",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AssinaturaEm",
                schema: "cdml",
                table: "ProfissionaisDaClinica",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssinaturaTipo",
                schema: "cdml",
                table: "ProfissionaisDaClinica",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AssinaturaArquivo",
                schema: "cdml",
                table: "ProfissionaisDaClinica");

            migrationBuilder.DropColumn(
                name: "AssinaturaEm",
                schema: "cdml",
                table: "ProfissionaisDaClinica");

            migrationBuilder.DropColumn(
                name: "AssinaturaTipo",
                schema: "cdml",
                table: "ProfissionaisDaClinica");
        }
    }
}
