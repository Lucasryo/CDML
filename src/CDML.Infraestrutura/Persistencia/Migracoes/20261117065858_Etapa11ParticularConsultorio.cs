using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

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
                name: "CidsFavoritos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cid = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CidsFavoritos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CidsFavoritos_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentosAdministrativosDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ChaveDoArquivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NomeOriginal = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    TipoDeConteudo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Tamanho = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EnviadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EnviadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    EnviadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RetiradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RetiradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentosAdministrativosDosPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentosAdministrativosDosPacientes_Contrapartes_Paciente~",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FotosDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Conteudo = table.Column<byte[]>(type: "bytea", nullable: false),
                    TipoDeConteudo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TiradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TiradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FotosDosPacientes", x => x.PacienteId);
                    table.ForeignKey(
                        name: "FK_FotosDosPacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ModelosDeFicha",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Uso = table.Column<int>(type: "integer", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Especialidade = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelosDeFicha", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelosDeFicha_ProfissionaisDaClinica_ProfissionalId",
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
                name: "ModelosDeTexto",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Texto = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelosDeTexto", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelosDeTexto_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OrcamentosDoParticular",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<int>(type: "integer", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    Nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Telefone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Desconto = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ValidoAte = table.Column<DateOnly>(type: "date", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConvertidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrcamentosDoParticular", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrcamentosDoParticular_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrcamentosDoParticular_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RegraDoFaltoso",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MinimoDeFaltas = table.Column<int>(type: "integer", nullable: false),
                    JanelaEmMeses = table.Column<int>(type: "integer", nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegraDoFaltoso", x => x.Id);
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
                name: "SenhasDeChegada",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Numero = table.Column<int>(type: "integer", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    Preferencial = table.Column<bool>(type: "boolean", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    EmitidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EmitidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ChamadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Sala = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Chamadas = table.Column<int>(type: "integer", nullable: false),
                    EncerradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SenhasDeChegada", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SenhasDeChegada_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TermosDeDadosDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersaoDoTexto = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AceitoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AceitoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    AceitoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RevogadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevogadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RevogadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TermosDeDadosDosPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TermosDeDadosDosPacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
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
                name: "DocumentosClinicos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Titulo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Texto = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: true),
                    Especialidade = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Cid = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    Itens = table.Column<List<string>>(type: "text[]", nullable: false),
                    ModeloId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProfissionalNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    EmitidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentosClinicos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentosClinicos_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentosClinicos_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentosClinicos_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GlicemiasNosAtendimentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Valor = table.Column<int>(type: "integer", nullable: false),
                    Jejum = table.Column<bool>(type: "boolean", nullable: false),
                    MedidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    MedidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GlicemiasNosAtendimentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GlicemiasNosAtendimentos_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GlicemiasNosAtendimentos_Contrapartes_PacienteId",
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

            migrationBuilder.CreateTable(
                name: "ProcedimentosNosAtendimentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrecoDoParticularId = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    MarcadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    MarcadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RemovidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RemovidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcedimentosNosAtendimentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProcedimentosNosAtendimentos_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProcedimentosNosAtendimentos_AtendimentosClinicos_Atendimen~",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProcedimentosNosAtendimentos_PrecosDoParticular_PrecoDoPart~",
                        column: x => x.PrecoDoParticularId,
                        principalSchema: "cdml",
                        principalTable: "PrecosDoParticular",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CamposDosModelosDeFicha",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Rotulo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Unidade = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    ModeloId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CamposDosModelosDeFicha", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CamposDosModelosDeFicha_ModelosDeFicha_ModeloId",
                        column: x => x.ModeloId,
                        principalSchema: "cdml",
                        principalTable: "ModelosDeFicha",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FichasPreenchidas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Uso = table.Column<int>(type: "integer", nullable: false),
                    ModeloId = table.Column<Guid>(type: "uuid", nullable: false),
                    ModeloNome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FichasPreenchidas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FichasPreenchidas_AtendimentosClinicos_AtendimentoId",
                        column: x => x.AtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "AtendimentosClinicos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FichasPreenchidas_ModelosDeFicha_ModeloId",
                        column: x => x.ModeloId,
                        principalSchema: "cdml",
                        principalTable: "ModelosDeFicha",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ItensDoOrcamento",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrcamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PrecoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Descricao = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Quantidade = table.Column<int>(type: "integer", nullable: false),
                    ValorUnitario = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItensDoOrcamento", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItensDoOrcamento_OrcamentosDoParticular_OrcamentoId",
                        column: x => x.OrcamentoId,
                        principalSchema: "cdml",
                        principalTable: "OrcamentosDoParticular",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ItensDoOrcamento_PrecosDoParticular_PrecoId",
                        column: x => x.PrecoId,
                        principalSchema: "cdml",
                        principalTable: "PrecosDoParticular",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RespostasDasFichas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Rotulo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Unidade = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    Valor = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FichaId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RespostasDasFichas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RespostasDasFichas_FichasPreenchidas_FichaId",
                        column: x => x.FichaId,
                        principalSchema: "cdml",
                        principalTable: "FichasPreenchidas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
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
                name: "IX_CamposDosModelosDeFicha_ModeloId",
                schema: "cdml",
                table: "CamposDosModelosDeFicha",
                column: "ModeloId");

            migrationBuilder.CreateIndex(
                name: "IX_CidsFavoritos_ProfissionalId_Cid",
                schema: "cdml",
                table: "CidsFavoritos",
                columns: new[] { "ProfissionalId", "Cid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosAdministrativosDosPacientes_PacienteId",
                schema: "cdml",
                table: "DocumentosAdministrativosDosPacientes",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosClinicos_AtendimentoId",
                schema: "cdml",
                table: "DocumentosClinicos",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosClinicos_Codigo",
                schema: "cdml",
                table: "DocumentosClinicos",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosClinicos_PacienteId",
                schema: "cdml",
                table: "DocumentosClinicos",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosClinicos_ProfissionalId",
                schema: "cdml",
                table: "DocumentosClinicos",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_FichasPreenchidas_AtendimentoId_Uso",
                schema: "cdml",
                table: "FichasPreenchidas",
                columns: new[] { "AtendimentoId", "Uso" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FichasPreenchidas_ModeloId",
                schema: "cdml",
                table: "FichasPreenchidas",
                column: "ModeloId");

            migrationBuilder.CreateIndex(
                name: "IX_GlicemiasNosAtendimentos_AtendimentoId",
                schema: "cdml",
                table: "GlicemiasNosAtendimentos",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_GlicemiasNosAtendimentos_PacienteId_MedidaEm",
                schema: "cdml",
                table: "GlicemiasNosAtendimentos",
                columns: new[] { "PacienteId", "MedidaEm" });

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoOrcamento_OrcamentoId",
                schema: "cdml",
                table: "ItensDoOrcamento",
                column: "OrcamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ItensDoOrcamento_PrecoId",
                schema: "cdml",
                table: "ItensDoOrcamento",
                column: "PrecoId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelosDeFicha_Especialidade",
                schema: "cdml",
                table: "ModelosDeFicha",
                column: "Especialidade");

            migrationBuilder.CreateIndex(
                name: "IX_ModelosDeFicha_ProfissionalId",
                schema: "cdml",
                table: "ModelosDeFicha",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelosDePrescricao_ProfissionalId",
                schema: "cdml",
                table: "ModelosDePrescricao",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_ModelosDeTexto_ProfissionalId_Tipo",
                schema: "cdml",
                table: "ModelosDeTexto",
                columns: new[] { "ProfissionalId", "Tipo" });

            migrationBuilder.CreateIndex(
                name: "IX_OrcamentosDoParticular_AgendamentoId",
                schema: "cdml",
                table: "OrcamentosDoParticular",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_OrcamentosDoParticular_Numero",
                schema: "cdml",
                table: "OrcamentosDoParticular",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrcamentosDoParticular_PacienteId",
                schema: "cdml",
                table: "OrcamentosDoParticular",
                column: "PacienteId");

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

            migrationBuilder.CreateIndex(
                name: "IX_ProcedimentosNosAtendimentos_AgendamentoId_Ativo",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                columns: new[] { "AgendamentoId", "Ativo" });

            migrationBuilder.CreateIndex(
                name: "IX_ProcedimentosNosAtendimentos_AtendimentoId",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                column: "AtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcedimentosNosAtendimentos_PrecoDoParticularId",
                schema: "cdml",
                table: "ProcedimentosNosAtendimentos",
                column: "PrecoDoParticularId");

            migrationBuilder.CreateIndex(
                name: "IX_RespostasDasFichas_FichaId",
                schema: "cdml",
                table: "RespostasDasFichas",
                column: "FichaId");

            migrationBuilder.CreateIndex(
                name: "IX_SenhasDeChegada_Data_Numero",
                schema: "cdml",
                table: "SenhasDeChegada",
                columns: new[] { "Data", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SenhasDeChegada_PacienteId",
                schema: "cdml",
                table: "SenhasDeChegada",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_TermosDeDadosDosPacientes_PacienteId",
                schema: "cdml",
                table: "TermosDeDadosDosPacientes",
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
                name: "CamposDosModelosDeFicha",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "CidsFavoritos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "DocumentosAdministrativosDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "DocumentosClinicos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "FotosDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "GlicemiasNosAtendimentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ItensDoOrcamento",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ModelosDePrescricao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ModelosDeTexto",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PedidosDeExame",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Prescricoes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ProcedimentosNosAtendimentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RegraDoFaltoso",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RespostasDasFichas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ResumosClinicos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "SenhasDeChegada",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "TermosDeDadosDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "OrcamentosDoParticular",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "FichasPreenchidas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "AtendimentosClinicos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ModelosDeFicha",
                schema: "cdml");

        }
    }
}
