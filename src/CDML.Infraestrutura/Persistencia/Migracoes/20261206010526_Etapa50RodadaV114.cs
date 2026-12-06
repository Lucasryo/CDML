using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa50RodadaV114 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ADevolver",
                schema: "cdml",
                table: "Titulos",
                type: "numeric(14,2)",
                precision: 14,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NoExtra",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SemPacote",
                schema: "cdml",
                table: "Agendamentos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "RecusasDoSistema",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Dia = table.Column<DateOnly>(type: "date", nullable: false),
                    Assinatura = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Frase = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Campo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Operacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Tela = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Perfil = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Contagem = table.Column<long>(type: "bigint", nullable: false),
                    PrimeiraVez = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UltimaVez = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecusasDoSistema", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecusasDoSistema_Dia_Assinatura",
                schema: "cdml",
                table: "RecusasDoSistema",
                columns: new[] { "Dia", "Assinatura" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecusasDoSistema",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "ADevolver",
                schema: "cdml",
                table: "Titulos");

            migrationBuilder.DropColumn(
                name: "NoExtra",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos");

            migrationBuilder.DropColumn(
                name: "SemPacote",
                schema: "cdml",
                table: "Agendamentos");
        }
    }
}
