using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa12ClinicaCompleta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Ano",
                schema: "cdml",
                table: "Recibos",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "BeneficiarioDocumento",
                schema: "cdml",
                table: "Recibos",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BeneficiarioNome",
                schema: "cdml",
                table: "Recibos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CanceladoEm",
                schema: "cdml",
                table: "Recibos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CanceladoPorNome",
                schema: "cdml",
                table: "Recibos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CodigoDeConferencia",
                schema: "cdml",
                table: "Recibos",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoDoCancelamento",
                schema: "cdml",
                table: "Recibos",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NumeroNoAno",
                schema: "cdml",
                table: "Recibos",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "PacoteId",
                schema: "cdml",
                table: "OrcamentosDoParticular",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CentralDeDocumentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    OrigemId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ano = table.Column<int>(type: "integer", nullable: false),
                    Sequencia = table.Column<int>(type: "integer", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: false),
                    Titulo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Conteudo = table.Column<string>(type: "text", nullable: false),
                    ProfissionalNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EmitidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EmitidoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    EmitidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SegundasVias = table.Column<int>(type: "integer", nullable: false),
                    CanceladoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CentralDeDocumentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CentralDeDocumentos_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CentralDeDocumentos_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConclusaoAutomaticaDosProfissionais",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Ligada = table.Column<bool>(type: "boolean", nullable: false),
                    HorasDepois = table.Column<int>(type: "integer", nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConclusaoAutomaticaDosProfissionais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConclusaoAutomaticaDosProfissionais_AgendasDosProfissionais~",
                        column: x => x.Id,
                        principalSchema: "cdml",
                        principalTable: "AgendasDosProfissionais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LeiturasDoProntuario",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    UsuarioNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Onde = table.Column<int>(type: "integer", nullable: false),
                    ReferenciaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Detalhe = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeiturasDoProntuario", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeiturasDoProntuario_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LiberacoesDaTravaDeConsulta",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    LiberadaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    LiberadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LiberadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiberacoesDaTravaDeConsulta", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LiberacoesDaTravaDeConsulta_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LiberacoesDaTravaDeConsulta_ConveniosDeFaturamento_Convenio~",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PacotesDoCatalogo",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Sessoes = table.Column<int>(type: "integer", nullable: false),
                    Preco = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ValidadeEmDias = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EncerradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncerradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PacotesDoCatalogo", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProblemasDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Gravidade = table.Column<int>(type: "integer", nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoEngano = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProblemasDosPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProblemasDosPacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegrasDoConvenioNaAgenda",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IntervaloEntreConsultasEmDias = table.Column<int>(type: "integer", nullable: true),
                    TiposNaoCobertos = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegrasDoConvenioNaAgenda", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RegrasDoConvenioNaAgenda_ConveniosDeFaturamento_Id",
                        column: x => x.Id,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PacotesDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogoId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrcamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Sessoes = table.Column<int>(type: "integer", nullable: false),
                    Preco = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    VendidoNoDia = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidoAte = table.Column<DateOnly>(type: "date", nullable: false),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: false),
                    VendidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VendidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CanceladoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PacotesDosPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PacotesDosPacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PacotesDosPacientes_OrcamentosDoParticular_OrcamentoId",
                        column: x => x.OrcamentoId,
                        principalSchema: "cdml",
                        principalTable: "OrcamentosDoParticular",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PacotesDosPacientes_PacotesDoCatalogo_CatalogoId",
                        column: x => x.CatalogoId,
                        principalSchema: "cdml",
                        principalTable: "PacotesDoCatalogo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PacotesDosPacientes_Titulos_TituloId",
                        column: x => x.TituloId,
                        principalSchema: "cdml",
                        principalTable: "Titulos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConsumosDePacote",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Dia = table.Column<DateOnly>(type: "date", nullable: false),
                    ConsumidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConsumidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DevolvidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DevolvidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDaDevolucao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsumosDePacote", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsumosDePacote_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConsumosDePacote_PacotesDosPacientes_PacoteId",
                        column: x => x.PacoteId,
                        principalSchema: "cdml",
                        principalTable: "PacotesDosPacientes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Recibos_CodigoDeConferencia",
                schema: "cdml",
                table: "Recibos",
                column: "CodigoDeConferencia",
                unique: true,
                filter: "\"CodigoDeConferencia\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Recibos_NumeroNoAno",
                schema: "cdml",
                table: "Recibos",
                columns: new[] { "Ano", "NumeroNoAno" },
                unique: true,
                filter: "\"Ano\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_CentralDeDocumentos_AtendimentoId",
                schema: "cdml",
                table: "CentralDeDocumentos",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_CentralDeDocumentos_CodigoDeConferencia",
                schema: "cdml",
                table: "CentralDeDocumentos",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CentralDeDocumentos_Numero",
                schema: "cdml",
                table: "CentralDeDocumentos",
                columns: new[] { "Ano", "Sequencia" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CentralDeDocumentos_PacienteId",
                schema: "cdml",
                table: "CentralDeDocumentos",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_CentralDeDocumentos_Tipo_OrigemId",
                schema: "cdml",
                table: "CentralDeDocumentos",
                columns: new[] { "Tipo", "OrigemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsumosDePacote_PacoteId",
                schema: "cdml",
                table: "ConsumosDePacote",
                column: "PacoteId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsumosDePacote_UmVivoPorAtendimento",
                schema: "cdml",
                table: "ConsumosDePacote",
                column: "AgendamentoId",
                unique: true,
                filter: "\"DevolvidoEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LeiturasDoProntuario_PacienteId_Em",
                schema: "cdml",
                table: "LeiturasDoProntuario",
                columns: new[] { "PacienteId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_LeiturasDoProntuario_UsuarioId_Em",
                schema: "cdml",
                table: "LeiturasDoProntuario",
                columns: new[] { "UsuarioId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_LiberacoesDaTravaDeConsulta_ConvenioId",
                schema: "cdml",
                table: "LiberacoesDaTravaDeConsulta",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_LiberacoesDaTravaDeConsulta_PacienteId_ConvenioId_Data",
                schema: "cdml",
                table: "LiberacoesDaTravaDeConsulta",
                columns: new[] { "PacienteId", "ConvenioId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_PacotesDosPacientes_CatalogoId",
                schema: "cdml",
                table: "PacotesDosPacientes",
                column: "CatalogoId");

            migrationBuilder.CreateIndex(
                name: "IX_PacotesDosPacientes_OrcamentoId",
                schema: "cdml",
                table: "PacotesDosPacientes",
                column: "OrcamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_PacotesDosPacientes_PacienteId_ValidoAte",
                schema: "cdml",
                table: "PacotesDosPacientes",
                columns: new[] { "PacienteId", "ValidoAte" });

            migrationBuilder.CreateIndex(
                name: "IX_PacotesDosPacientes_TituloId",
                schema: "cdml",
                table: "PacotesDosPacientes",
                column: "TituloId");

            migrationBuilder.CreateIndex(
                name: "IX_ProblemasDosPacientes_PacienteId",
                schema: "cdml",
                table: "ProblemasDosPacientes",
                column: "PacienteId");

            // Escrito à mão (PR #38): o texto atual de alergias do resumo clínico vira um item ativo da lista nova, uma vez só.
            migrationBuilder.Sql(@"
INSERT INTO cdml.""ProblemasDosPacientes"" (""Id"", ""PacienteId"", ""Tipo"", ""Descricao"", ""Gravidade"", ""Situacao"", ""RegistradoEm"", ""RegistradoPorNome"")
SELECT gen_random_uuid(), r.""Id"", 1, LEFT(BTRIM(r.""Alergias""), 200), NULL, 1, r.""AtualizadoEm"", LEFT(r.""AtualizadoPorNome"", 200)
FROM cdml.""ResumosClinicos"" r
WHERE r.""Alergias"" IS NOT NULL AND BTRIM(r.""Alergias"") <> ''
  AND NOT EXISTS (SELECT 1 FROM cdml.""ProblemasDosPacientes"" p WHERE p.""PacienteId"" = r.""Id"" AND p.""Tipo"" = 1);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CentralDeDocumentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ConclusaoAutomaticaDosProfissionais",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ConsumosDePacote",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "LeiturasDoProntuario",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "LiberacoesDaTravaDeConsulta",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ProblemasDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RegrasDoConvenioNaAgenda",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PacotesDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PacotesDoCatalogo",
                schema: "cdml");

            migrationBuilder.DropIndex(
                name: "IX_Recibos_CodigoDeConferencia",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropIndex(
                name: "IX_Recibos_NumeroNoAno",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "Ano",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "BeneficiarioDocumento",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "BeneficiarioNome",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "CanceladoEm",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "CanceladoPorNome",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "CodigoDeConferencia",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "MotivoDoCancelamento",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "NumeroNoAno",
                schema: "cdml",
                table: "Recibos");

            migrationBuilder.DropColumn(
                name: "PacoteId",
                schema: "cdml",
                table: "OrcamentosDoParticular");
        }
    }
}
