using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa32CancelamentoDoPacote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancelamentoPedidoEm",
                schema: "cdml",
                table: "PacotesDosPacientes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelamentoPedidoPorNome",
                schema: "cdml",
                table: "PacotesDosPacientes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDoAjusteDaDevolucao",
                schema: "cdml",
                table: "PacotesDosPacientes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDoPedidoDeCancelamento",
                schema: "cdml",
                table: "PacotesDosPacientes",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ValorDevolvido",
                schema: "cdml",
                table: "PacotesDosPacientes",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancelamentoPedidoEm",
                schema: "cdml",
                table: "PacotesDosPacientes");

            migrationBuilder.DropColumn(
                name: "CancelamentoPedidoPorNome",
                schema: "cdml",
                table: "PacotesDosPacientes");

            migrationBuilder.DropColumn(
                name: "MotivoDoAjusteDaDevolucao",
                schema: "cdml",
                table: "PacotesDosPacientes");

            migrationBuilder.DropColumn(
                name: "MotivoDoPedidoDeCancelamento",
                schema: "cdml",
                table: "PacotesDosPacientes");

            migrationBuilder.DropColumn(
                name: "ValorDevolvido",
                schema: "cdml",
                table: "PacotesDosPacientes");
        }
    }
}
