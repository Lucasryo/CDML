using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa2Faturamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConveniosDeFaturamento",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContraparteId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegistroAns = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    PrazoDeEnvioEmDias = table.Column<int>(type: "integer", nullable: false),
                    PrazoDePagamentoEmDias = table.Column<int>(type: "integer", nullable: false),
                    VersaoTiss = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    PrazoDeRecursoEmDias = table.Column<int>(type: "integer", nullable: true),
                    CodigoDaClinicaNaOperadora = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    ExigeAutorizacao = table.Column<int>(type: "integer", nullable: false),
                    ProcedimentosQueExigemAutorizacao = table.Column<string[]>(type: "text[]", nullable: false),
                    CategoriaDeReceitaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    EncerradoEm = table.Column<DateOnly>(type: "date", nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConveniosDeFaturamento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConveniosDeFaturamento_Categorias_CategoriaDeReceitaId",
                        column: x => x.CategoriaDeReceitaId,
                        principalSchema: "cdml",
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConveniosDeFaturamento_Contrapartes_ContraparteId",
                        column: x => x.ContraparteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProfissionaisDaClinica",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    Conselho = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    NumeroNoConselho = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    UfDoConselho = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Cbo = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    Especialidade = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ContraparteId = table.Column<Guid>(type: "uuid", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfissionaisDaClinica", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProfissionaisDaClinica_Contrapartes_ContraparteId",
                        column: x => x.ContraparteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarteirinhasDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Validade = table.Column<DateOnly>(type: "date", nullable: true),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarteirinhasDosPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarteirinhasDosPacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarteirinhasDosPacientes_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Guias",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<long>(type: "bigint", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Carteirinha = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ValidadeDaCarteirinha = table.Column<DateOnly>(type: "date", nullable: true),
                    DataDoAtendimento = table.Column<DateOnly>(type: "date", nullable: false),
                    Competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    ProfissionalNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Conselho = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumeroNoConselho = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    UfDoConselho = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Cbo = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    SenhaDaAutorizacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ValidadeDaSenha = table.Column<DateOnly>(type: "date", nullable: true),
                    DataDaAutorizacao = table.Column<DateOnly>(type: "date", nullable: true),
                    TipoDeConsulta = table.Column<int>(type: "integer", nullable: true),
                    TipoDeAtendimento = table.Column<int>(type: "integer", nullable: true),
                    AtendimentoRecemNato = table.Column<bool>(type: "boolean", nullable: false),
                    IndicacaoDeAcidente = table.Column<int>(type: "integer", nullable: false),
                    RegimeDeAtendimento = table.Column<int>(type: "integer", nullable: false),
                    CaraterDoAtendimento = table.Column<int>(type: "integer", nullable: false),
                    IndicacaoClinica = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    NumeroNoPortal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    AvisoDePreco = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    BaixadaEm = table.Column<DateOnly>(type: "date", nullable: true),
                    BaixadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: true),
                    ValorBaixado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ValorPago = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ValorGlosado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    MotivoDaGlosa = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RetornoEm = table.Column<DateOnly>(type: "date", nullable: true),
                    MotivoDaPerda = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PerdaAprovadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Guias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Guias_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Guias_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PrecosDeProcedimento",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    CodigoTuss = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CodigoTabela = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    VigenteDe = table.Column<DateOnly>(type: "date", nullable: false),
                    VigenteAte = table.Column<DateOnly>(type: "date", nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EncerradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncerradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrecosDeProcedimento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrecosDeProcedimento_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensDaGuia",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    CodigoTuss = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    CodigoTabela = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    GuiaId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensDaGuia", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItensDaGuia_Guias_GuiaId",
                        column: x => x.GuiaId,
                        principalSchema: "cdml",
                        principalTable: "Guias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarteirinhasDosPacientes_ConvenioId",
                schema: "cdml",
                table: "CarteirinhasDosPacientes",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_CarteirinhasDosPacientes_PacienteId_ConvenioId_Numero",
                schema: "cdml",
                table: "CarteirinhasDosPacientes",
                columns: new[] { "PacienteId", "ConvenioId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConveniosDeFaturamento_CategoriaDeReceitaId",
                schema: "cdml",
                table: "ConveniosDeFaturamento",
                column: "CategoriaDeReceitaId");

            migrationBuilder.CreateIndex(
                name: "IX_ConveniosDeFaturamento_ContraparteId",
                schema: "cdml",
                table: "ConveniosDeFaturamento",
                column: "ContraparteId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Guias_Numero",
                schema: "cdml",
                table: "Guias",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Guias_NumeroNoPortalPorConvenio",
                schema: "cdml",
                table: "Guias",
                columns: new[] { "ConvenioId", "NumeroNoPortal" },
                unique: true,
                filter: "\"NumeroNoPortal\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Guias_PacienteId",
                schema: "cdml",
                table: "Guias",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Guias_Situacao_Competencia",
                schema: "cdml",
                table: "Guias",
                columns: new[] { "Situacao", "Competencia" });

            migrationBuilder.CreateIndex(
                name: "IX_Guias_TituloId",
                schema: "cdml",
                table: "Guias",
                column: "TituloId");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDaGuia_GuiaId",
                schema: "cdml",
                table: "ItensDaGuia",
                column: "GuiaId");

            migrationBuilder.CreateIndex(
                name: "IX_PrecosDeProcedimento_ConvenioId_CodigoTuss_VigenteDe",
                schema: "cdml",
                table: "PrecosDeProcedimento",
                columns: new[] { "ConvenioId", "CodigoTuss", "VigenteDe" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfissionaisDaClinica_Conselho_NumeroNoConselho_UfDoConsel~",
                schema: "cdml",
                table: "ProfissionaisDaClinica",
                columns: new[] { "Conselho", "NumeroNoConselho", "UfDoConselho" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProfissionaisDaClinica_ContraparteId",
                schema: "cdml",
                table: "ProfissionaisDaClinica",
                column: "ContraparteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarteirinhasDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ItensDaGuia",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PrecosDeProcedimento",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ProfissionaisDaClinica",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Guias",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ConveniosDeFaturamento",
                schema: "cdml");
        }
    }
}
