using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa44DevolucoesNoBalcao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DevolucoesNoBalcao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecebimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    MovimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Forma = table.Column<int>(type: "integer", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric", nullable: false),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    FeitaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FeitaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    FeitaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ChaveDeIdempotencia = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DevolucoesNoBalcao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DevolucoesNoBalcao_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DevolucoesNoBalcao_Movimentos_MovimentoId",
                        column: x => x.MovimentoId,
                        principalSchema: "cdml",
                        principalTable: "Movimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DevolucoesNoBalcao_RecebimentosNoBalcao_RecebimentoId",
                        column: x => x.RecebimentoId,
                        principalSchema: "cdml",
                        principalTable: "RecebimentosNoBalcao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesNoBalcao_AgendamentoId",
                schema: "cdml",
                table: "DevolucoesNoBalcao",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesNoBalcao_ChaveDeIdempotencia",
                schema: "cdml",
                table: "DevolucoesNoBalcao",
                column: "ChaveDeIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesNoBalcao_Data",
                schema: "cdml",
                table: "DevolucoesNoBalcao",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesNoBalcao_MovimentoId",
                schema: "cdml",
                table: "DevolucoesNoBalcao",
                column: "MovimentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DevolucoesNoBalcao_RecebimentoId",
                schema: "cdml",
                table: "DevolucoesNoBalcao",
                column: "RecebimentoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DevolucoesNoBalcao",
                schema: "cdml");
        }
    }
}
