using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa11ParticularConsultorio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Só aditiva: a tabela LigacoesRecebidas (do Atender ligação, removido a pedido do dono em 16/11/2026) fica no
            // banco, sem uso, para não apagar dado já gravado. Apagá-la é decisão à parte.

            migrationBuilder.CreateTable(
                name: "AtendimentosClinicos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ChamadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IniciadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FinalizadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FinalizadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    FinalizadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Queixa = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Anamnese = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    PressaoSistolica = table.Column<int>(type: "integer", nullable: true),
                    PressaoDiastolica = table.Column<int>(type: "integer", nullable: true),
                    FrequenciaCardiaca = table.Column<int>(type: "integer", nullable: true),
                    Temperatura = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    Saturacao = table.Column<int>(type: "integer", nullable: true),
                    Peso = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    Altura = table.Column<int>(type: "integer", nullable: true),
                    Evolucao = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    Cid = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    EvolucaoAlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AtendimentosClinicos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AtendimentosClinicos_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AtendimentosClinicos_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AtendimentosClinicos_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModelosDePrescricao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Itens = table.Column<List<string>>(type: "text[]", nullable: false),
                    Orientacoes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelosDePrescricao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelosDePrescricao_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ResumosClinicos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Alergias = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    MedicamentosEmUso = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    AtualizadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AtualizadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResumosClinicos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResumosClinicos_Contrapartes_Id",
                        column: x => x.Id,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdendosDasEvolucoes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Texto = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    AutorId = table.Column<Guid>(type: "uuid", nullable: true),
                    AutorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdendosDasEvolucoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdendosDasEvolucoes_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AnexosDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DataDoDocumento = table.Column<DateOnly>(type: "date", nullable: true),
                    Chave = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NomeOriginal = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TipoDeConteudo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Tamanho = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EnviadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    EnviadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EnviadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnexosDosPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnexosDosPacientes_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AnexosDosPacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Atestados",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Dias = table.Column<int>(type: "integer", nullable: false),
                    Cid = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProfissionalNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EmitidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Atestados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Atestados_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Atestados_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PedidosDeExame",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoDeAtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Exame = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    EmParceria = table.Column<bool>(type: "boolean", nullable: false),
                    Indicacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProfissionalNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PedidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PedidoEmParceriaId = table.Column<Guid>(type: "uuid", nullable: true),
                    LigadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PedidosDeExame", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PedidosDeExame_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PedidosDeExame_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PedidosDeExame_PedidosDeExameEmParceria_PedidoEmParceriaId",
                        column: x => x.PedidoEmParceriaId,
                        principalSchema: "cdml",
                        principalTable: "PedidosDeExameEmParceria",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PedidosDeExame_TiposDeAtendimentoDaAgenda_TipoDeAtendimento~",
                        column: x => x.TipoDeAtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "TiposDeAtendimentoDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Prescricoes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Itens = table.Column<List<string>>(type: "text[]", nullable: false),
                    Orientacoes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ProfissionalNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EmitidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Prescricoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Prescricoes_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Prescricoes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdendosDasEvolucoes_AtendimentoId",
                schema: "cdml",
                table: "AdendosDasEvolucoes",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_AnexosDosPacientes_AtendimentoId",
                schema: "cdml",
                table: "AnexosDosPacientes",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_AnexosDosPacientes_PacienteId",
                schema: "cdml",
                table: "AnexosDosPacientes",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_AtendimentosClinicos_AgendamentoId",
                schema: "cdml",
                table: "AtendimentosClinicos",
                column: "AgendamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AtendimentosClinicos_PacienteId",
                schema: "cdml",
                table: "AtendimentosClinicos",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_AtendimentosClinicos_ProfissionalId_CriadoEm",
                schema: "cdml",
                table: "AtendimentosClinicos",
                columns: new[] { "ProfissionalId", "CriadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_Atestados_AtendimentoId",
                schema: "cdml",
                table: "Atestados",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_Atestados_Codigo",
                schema: "cdml",
                table: "Atestados",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Atestados_PacienteId",
                schema: "cdml",
                table: "Atestados",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelosDePrescricao_ProfissionalId",
                schema: "cdml",
                table: "ModelosDePrescricao",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExame_AtendimentoId",
                schema: "cdml",
                table: "PedidosDeExame",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExame_PacienteId",
                schema: "cdml",
                table: "PedidosDeExame",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExame_PedidoEmParceriaId",
                schema: "cdml",
                table: "PedidosDeExame",
                column: "PedidoEmParceriaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PedidosDeExame_TipoDeAtendimentoId",
                schema: "cdml",
                table: "PedidosDeExame",
                column: "TipoDeAtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_Prescricoes_AtendimentoId",
                schema: "cdml",
                table: "Prescricoes",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_Prescricoes_PacienteId",
                schema: "cdml",
                table: "Prescricoes",
                column: "PacienteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdendosDasEvolucoes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "AnexosDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Atestados",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ModelosDePrescricao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PedidosDeExame",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Prescricoes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ResumosClinicos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "AtendimentosClinicos",
                schema: "cdml");
        }
    }
}
