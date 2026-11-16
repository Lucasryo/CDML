using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa10EspecialidadesEExames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid[]>(
                name: "ConveniosParceiros",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<int>(
                name: "Local",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "EspecialidadesDaClinica",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TituloDoProfissional = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EspecialidadesDaClinica", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PedidosDeExameEmParceria",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoDeAtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Exame = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    DataDoExame = table.Column<DateOnly>(type: "date", nullable: false),
                    GuiaId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PedidosDeExameEmParceria", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PedidosDeExameEmParceria_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PedidosDeExameEmParceria_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PedidosDeExameEmParceria_DocumentosParaEntregar_DocumentoId",
                        column: x => x.DocumentoId,
                        principalSchema: "cdml",
                        principalTable: "DocumentosParaEntregar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PedidosDeExameEmParceria_Guias_GuiaId",
                        column: x => x.GuiaId,
                        principalSchema: "cdml",
                        principalTable: "Guias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PedidosDeExameEmParceria_TiposDeAtendimentoDaAgenda_TipoDeA~",
                        column: x => x.TipoDeAtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "TiposDeAtendimentoDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EspecialidadesDaClinica_Nome",
                schema: "cdml",
                table: "EspecialidadesDaClinica",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExameEmParceria_ConvenioId",
                schema: "cdml",
                table: "PedidosDeExameEmParceria",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExameEmParceria_CriadoEm",
                schema: "cdml",
                table: "PedidosDeExameEmParceria",
                column: "CriadoEm");

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExameEmParceria_DocumentoId",
                schema: "cdml",
                table: "PedidosDeExameEmParceria",
                column: "DocumentoId");

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExameEmParceria_GuiaId",
                schema: "cdml",
                table: "PedidosDeExameEmParceria",
                column: "GuiaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExameEmParceria_PacienteId",
                schema: "cdml",
                table: "PedidosDeExameEmParceria",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExameEmParceria_TipoDeAtendimentoId",
                schema: "cdml",
                table: "PedidosDeExameEmParceria",
                column: "TipoDeAtendimentoId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EspecialidadesDaClinica",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PedidosDeExameEmParceria",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "ConveniosParceiros",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");

            migrationBuilder.DropColumn(
                name: "Local",
                schema: "cdml",
                table: "TiposDeAtendimentoDaAgenda");
        }
    }
}
