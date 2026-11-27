using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa34NotasEDicom : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExamesDicom",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Modalidade = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    DataDoExame = table.Column<DateOnly>(type: "date", nullable: true),
                    ImagensPorFolha = table.Column<int>(type: "integer", nullable: false),
                    AnexoDoPdfId = table.Column<Guid>(type: "uuid", nullable: false),
                    NoPortal = table.Column<bool>(type: "boolean", nullable: false),
                    PacienteDiferenteConfirmado = table.Column<bool>(type: "boolean", nullable: false),
                    NomeNoExame = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    GuardadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    GuardadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GuardadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamesDicom", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExamesDicom_AnexosDosPacientes_AnexoDoPdfId",
                        column: x => x.AnexoDoPdfId,
                        principalSchema: "cdml",
                        principalTable: "AnexosDosPacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExamesDicom_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExamesDicom_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NotasFiscaisImportadas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Direcao = table.Column<int>(type: "integer", nullable: false),
                    Chave = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Serie = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Emissao = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    EmitenteDocumento = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    EmitenteNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DestinatarioDocumento = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    DestinatarioNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: false),
                    XmlAnexoId = table.Column<Guid>(type: "uuid", nullable: true),
                    PdfAnexoId = table.Column<Guid>(type: "uuid", nullable: true),
                    ImportadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ImportadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotasFiscaisImportadas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ImagensDoExameDicom",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExameId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Chave = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Legenda = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Largura = table.Column<int>(type: "integer", nullable: false),
                    Altura = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImagensDoExameDicom", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImagensDoExameDicom_ExamesDicom_ExameId",
                        column: x => x.ExameId,
                        principalSchema: "cdml",
                        principalTable: "ExamesDicom",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExamesDicom_AnexoDoPdfId",
                schema: "cdml",
                table: "ExamesDicom",
                column: "AnexoDoPdfId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamesDicom_AtendimentoId",
                schema: "cdml",
                table: "ExamesDicom",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamesDicom_PacienteId",
                schema: "cdml",
                table: "ExamesDicom",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_ImagensDoExameDicom_ExameId_Ordem",
                schema: "cdml",
                table: "ImagensDoExameDicom",
                columns: new[] { "ExameId", "Ordem" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotasFiscaisImportadas_Chave",
                schema: "cdml",
                table: "NotasFiscaisImportadas",
                column: "Chave",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotasFiscaisImportadas_Emissao",
                schema: "cdml",
                table: "NotasFiscaisImportadas",
                column: "Emissao");

            migrationBuilder.CreateIndex(
                name: "IX_NotasFiscaisImportadas_TituloId",
                schema: "cdml",
                table: "NotasFiscaisImportadas",
                column: "TituloId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ImagensDoExameDicom",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "NotasFiscaisImportadas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ExamesDicom",
                schema: "cdml");
        }
    }
}
