using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa7RecepcaoCompleta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MescladoEm",
                schema: "cdml",
                table: "Pacientes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MescladoNoId",
                schema: "cdml",
                table: "Pacientes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MescladoPorNome",
                schema: "cdml",
                table: "Pacientes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PreCadastro",
                schema: "cdml",
                table: "Pacientes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PorOrdemDeChegada",
                schema: "cdml",
                table: "AgendasDosProfissionais",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "SalaPadraoId",
                schema: "cdml",
                table: "AgendasDosProfissionais",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Chamadas",
                schema: "cdml",
                table: "Agendamentos",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChamadoEm",
                schema: "cdml",
                table: "Agendamentos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Prioridade",
                schema: "cdml",
                table: "Agendamentos",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SaidaPorNome",
                schema: "cdml",
                table: "Agendamentos",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SaiuEm",
                schema: "cdml",
                table: "Agendamentos",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SalaId",
                schema: "cdml",
                table: "Agendamentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SemHorario",
                schema: "cdml",
                table: "Agendamentos",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "SerieId",
                schema: "cdml",
                table: "Agendamentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TipoDeAtendimentoId",
                schema: "cdml",
                table: "Agendamentos",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CaixasDoBalcao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OperadorId = table.Column<Guid>(type: "uuid", nullable: true),
                    OperadorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    AbertoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FechadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ContadoEmDinheiro = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ContadoEmPix = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ContadoEmDebito = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ContadoEmCredito = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    EsperadoEmDinheiro = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    EsperadoEmPix = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    EsperadoEmDebito = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    EsperadoEmCredito = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ConferidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConferidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ObservacaoDaConferencia = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaixasDoBalcao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CaixasDoBalcao_SessoesDeCaixa_Id",
                        column: x => x.Id,
                        principalSchema: "cdml",
                        principalTable: "SessoesDeCaixa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConfiguracaoDoBalcao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContaDoPixId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContaDosCartoesId = table.Column<Guid>(type: "uuid", nullable: true),
                    CategoriaDaReceitaId = table.Column<Guid>(type: "uuid", nullable: true),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracaoDoBalcao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConfiguracaoDoBalcao_Categorias_CategoriaDaReceitaId",
                        column: x => x.CategoriaDaReceitaId,
                        principalSchema: "cdml",
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConfiguracaoDoBalcao_ContasFinanceiras_ContaDoPixId",
                        column: x => x.ContaDoPixId,
                        principalSchema: "cdml",
                        principalTable: "ContasFinanceiras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConfiguracaoDoBalcao_ContasFinanceiras_ContaDosCartoesId",
                        column: x => x.ContaDosCartoesId,
                        principalSchema: "cdml",
                        principalTable: "ContasFinanceiras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConfiguracaoDoWhatsApp",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConfirmacaoLigada = table.Column<bool>(type: "boolean", nullable: false),
                    HoraDaConfirmacao = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    OfertaDeVagaLigada = table.Column<bool>(type: "boolean", nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracaoDoWhatsApp", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContatosComPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Meio = table.Column<int>(type: "integer", nullable: false),
                    Resumo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContatosComPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContatosComPacientes_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContatosDosAgendamentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Meio = table.Column<int>(type: "integer", nullable: false),
                    Resultado = table.Column<int>(type: "integer", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContatosDosAgendamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContatosDosAgendamentos_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeclaracoesEmitidas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EmitidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EmitidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeclaracoesEmitidas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeclaracoesEmitidas_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeclaracoesEmitidas_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MensagensDeWhatsApp",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Finalidade = table.Column<int>(type: "integer", nullable: false),
                    ChaveDeIdempotencia = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReferenciaId = table.Column<Guid>(type: "uuid", nullable: true),
                    DataDoHorario = table.Column<DateOnly>(type: "date", nullable: true),
                    HoraDoHorario = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    Modelo = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    TelefoneMascarado = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    IdNaMeta = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EnviadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EntregueEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FalhouEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Resposta = table.Column<int>(type: "integer", nullable: false),
                    RespondidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MensagensDeWhatsApp", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MensagensDeWhatsApp_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MensagensDeWhatsApp_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MensagensDeWhatsApp_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PrecosDoParticular",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_PrecosDoParticular", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrecosDoParticular_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PreferenciasDaRecepcao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LimiteDeEsperaEmMinutos = table.Column<int>(type: "integer", nullable: false),
                    ToleranciaDeAtrasoEmMinutos = table.Column<int>(type: "integer", nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PreferenciasDaRecepcao", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecebimentosNoBalcao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<long>(type: "bigint", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: false),
                    SessaoDeCaixaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Referente = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ValorDaTabela = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Desconto = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecebidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    RecebidoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecebidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ChaveDeIdempotencia = table.Column<Guid>(type: "uuid", nullable: false),
                    EstornoPedidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EstornoPedidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoPedidoDeEstorno = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    EstornadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EstornadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoEstorno = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecebimentosNoBalcao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecebimentosNoBalcao_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RecebimentosNoBalcao_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RecebimentosNoBalcao_SessoesDeCaixa_SessaoDeCaixaId",
                        column: x => x.SessaoDeCaixaId,
                        principalSchema: "cdml",
                        principalTable: "SessoesDeCaixa",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RecebimentosNoBalcao_Titulos_TituloId",
                        column: x => x.TituloId,
                        principalSchema: "cdml",
                        principalTable: "Titulos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SalasDeAtendimento",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SalasDeAtendimento", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TiposDeAtendimentoDaAgenda",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Natureza = table.Column<int>(type: "integer", nullable: false),
                    DuracaoEmMinutos = table.Column<int>(type: "integer", nullable: false),
                    Especialidade = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    InstrucoesDePreparo = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TiposDeAtendimentoDaAgenda", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MensagensRecebidasDoWhatsApp",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IdNaMeta = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    MensagemId = table.Column<Guid>(type: "uuid", nullable: true),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    Telefone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Texto = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Interpretacao = table.Column<int>(type: "integer", nullable: false),
                    RecebidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Efeito = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PedeAcao = table.Column<bool>(type: "boolean", nullable: false),
                    ResolvidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MensagensRecebidasDoWhatsApp", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MensagensRecebidasDoWhatsApp_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MensagensRecebidasDoWhatsApp_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MensagensRecebidasDoWhatsApp_MensagensDeWhatsApp_MensagemId",
                        column: x => x.MensagemId,
                        principalSchema: "cdml",
                        principalTable: "MensagensDeWhatsApp",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormasDosRecebimentosNoBalcao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Forma = table.Column<int>(type: "integer", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Entregue = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Troco = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Parcelas = table.Column<int>(type: "integer", nullable: true),
                    Autorizacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    MovimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecebimentoId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormasDosRecebimentosNoBalcao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FormasDosRecebimentosNoBalcao_Movimentos_MovimentoId",
                        column: x => x.MovimentoId,
                        principalSchema: "cdml",
                        principalTable: "Movimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormasDosRecebimentosNoBalcao_RecebimentosNoBalcao_Recebime~",
                        column: x => x.RecebimentoId,
                        principalSchema: "cdml",
                        principalTable: "RecebimentosNoBalcao",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ChamadasDosPacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    SalaId = table.Column<Guid>(type: "uuid", nullable: false),
                    NomeNoPainel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Sala = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ChamadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ChamadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChamadasDosPacientes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChamadasDosPacientes_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ChamadasDosPacientes_SalasDeAtendimento_SalaId",
                        column: x => x.SalaId,
                        principalSchema: "cdml",
                        principalTable: "SalasDeAtendimento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ListaDeEspera",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Especialidade = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    TipoDeAtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Periodos = table.Column<int>(type: "integer", nullable: false),
                    DiasDaSemana = table.Column<int>(type: "integer", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: true),
                    Prioridade = table.Column<int>(type: "integer", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    DesdeEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Recusas = table.Column<int>(type: "integer", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    SaiuEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SaiuPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDaSaida = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ListaDeEspera", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ListaDeEspera_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ListaDeEspera_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ListaDeEspera_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ListaDeEspera_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ListaDeEspera_TiposDeAtendimentoDaAgenda_TipoDeAtendimentoId",
                        column: x => x.TipoDeAtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "TiposDeAtendimentoDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SeriesDeAgendamentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoDeAtendimentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    PrimeiraData = table.Column<DateOnly>(type: "date", nullable: false),
                    Inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    DiasDaSemana = table.Column<int>(type: "integer", nullable: false),
                    ACadaSemanas = table.Column<int>(type: "integer", nullable: false),
                    QuantidadePedida = table.Column<int>(type: "integer", nullable: false),
                    QuantidadeMarcada = table.Column<int>(type: "integer", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CanceladaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeriesDeAgendamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeriesDeAgendamentos_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeriesDeAgendamentos_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeriesDeAgendamentos_TiposDeAtendimentoDaAgenda_TipoDeAtend~",
                        column: x => x.TipoDeAtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "TiposDeAtendimentoDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OfertasDeVaga",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EsperaId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Resultado = table.Column<int>(type: "integer", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OfertasDeVaga", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OfertasDeVaga_ListaDeEspera_EsperaId",
                        column: x => x.EsperaId,
                        principalSchema: "cdml",
                        principalTable: "ListaDeEspera",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OfertasDeVaga_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_MescladoNoId",
                schema: "cdml",
                table: "Pacientes",
                column: "MescladoNoId",
                filter: "\"MescladoNoId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AgendasDosProfissionais_SalaPadraoId",
                schema: "cdml",
                table: "AgendasDosProfissionais",
                column: "SalaPadraoId");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_SalaId",
                schema: "cdml",
                table: "Agendamentos",
                column: "SalaId");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_SerieId",
                schema: "cdml",
                table: "Agendamentos",
                column: "SerieId",
                filter: "\"SerieId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_TipoDeAtendimentoId",
                schema: "cdml",
                table: "Agendamentos",
                column: "TipoDeAtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_CaixasDoBalcao_OperadorId_Data",
                schema: "cdml",
                table: "CaixasDoBalcao",
                columns: new[] { "OperadorId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_ChamadasDosPacientes_AgendamentoId",
                schema: "cdml",
                table: "ChamadasDosPacientes",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ChamadasDosPacientes_ChamadaEm",
                schema: "cdml",
                table: "ChamadasDosPacientes",
                column: "ChamadaEm");

            migrationBuilder.CreateIndex(
                name: "IX_ChamadasDosPacientes_SalaId",
                schema: "cdml",
                table: "ChamadasDosPacientes",
                column: "SalaId");

            migrationBuilder.CreateIndex(
                name: "IX_ConfiguracaoDoBalcao_CategoriaDaReceitaId",
                schema: "cdml",
                table: "ConfiguracaoDoBalcao",
                column: "CategoriaDaReceitaId");

            migrationBuilder.CreateIndex(
                name: "IX_ConfiguracaoDoBalcao_ContaDoPixId",
                schema: "cdml",
                table: "ConfiguracaoDoBalcao",
                column: "ContaDoPixId");

            migrationBuilder.CreateIndex(
                name: "IX_ConfiguracaoDoBalcao_ContaDosCartoesId",
                schema: "cdml",
                table: "ConfiguracaoDoBalcao",
                column: "ContaDosCartoesId");

            migrationBuilder.CreateIndex(
                name: "IX_ContatosComPacientes_PacienteId",
                schema: "cdml",
                table: "ContatosComPacientes",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_ContatosDosAgendamentos_AgendamentoId",
                schema: "cdml",
                table: "ContatosDosAgendamentos",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_DeclaracoesEmitidas_AgendamentoId",
                schema: "cdml",
                table: "DeclaracoesEmitidas",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_DeclaracoesEmitidas_PacienteId",
                schema: "cdml",
                table: "DeclaracoesEmitidas",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_FormasDosRecebimentosNoBalcao_MovimentoId",
                schema: "cdml",
                table: "FormasDosRecebimentosNoBalcao",
                column: "MovimentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormasDosRecebimentosNoBalcao_RecebimentoId",
                schema: "cdml",
                table: "FormasDosRecebimentosNoBalcao",
                column: "RecebimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ListaDeEspera_AgendamentoId",
                schema: "cdml",
                table: "ListaDeEspera",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_ListaDeEspera_ConvenioId",
                schema: "cdml",
                table: "ListaDeEspera",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_ListaDeEspera_PacienteId",
                schema: "cdml",
                table: "ListaDeEspera",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_ListaDeEspera_ProfissionalId",
                schema: "cdml",
                table: "ListaDeEspera",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_ListaDeEspera_Situacao",
                schema: "cdml",
                table: "ListaDeEspera",
                column: "Situacao",
                filter: "\"Situacao\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_ListaDeEspera_TipoDeAtendimentoId",
                schema: "cdml",
                table: "ListaDeEspera",
                column: "TipoDeAtendimentoId");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensDeWhatsApp_AgendamentoId",
                schema: "cdml",
                table: "MensagensDeWhatsApp",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensDeWhatsApp_ChaveDeIdempotencia",
                schema: "cdml",
                table: "MensagensDeWhatsApp",
                column: "ChaveDeIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MensagensDeWhatsApp_IdNaMeta",
                schema: "cdml",
                table: "MensagensDeWhatsApp",
                column: "IdNaMeta",
                unique: true,
                filter: "\"IdNaMeta\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensDeWhatsApp_PacienteId",
                schema: "cdml",
                table: "MensagensDeWhatsApp",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensDeWhatsApp_ProfissionalId",
                schema: "cdml",
                table: "MensagensDeWhatsApp",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensDeWhatsApp_Situacao",
                schema: "cdml",
                table: "MensagensDeWhatsApp",
                column: "Situacao",
                filter: "\"Situacao\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensRecebidasDoWhatsApp_AgendamentoId",
                schema: "cdml",
                table: "MensagensRecebidasDoWhatsApp",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensRecebidasDoWhatsApp_IdNaMeta",
                schema: "cdml",
                table: "MensagensRecebidasDoWhatsApp",
                column: "IdNaMeta",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MensagensRecebidasDoWhatsApp_MensagemId",
                schema: "cdml",
                table: "MensagensRecebidasDoWhatsApp",
                column: "MensagemId");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensRecebidasDoWhatsApp_PacienteId",
                schema: "cdml",
                table: "MensagensRecebidasDoWhatsApp",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_MensagensRecebidasDoWhatsApp_Pendentes",
                schema: "cdml",
                table: "MensagensRecebidasDoWhatsApp",
                column: "RecebidaEm",
                filter: "\"PedeAcao\" AND \"ResolvidaEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OfertasDeVaga_EsperaId",
                schema: "cdml",
                table: "OfertasDeVaga",
                column: "EsperaId");

            migrationBuilder.CreateIndex(
                name: "IX_OfertasDeVaga_ProfissionalId",
                schema: "cdml",
                table: "OfertasDeVaga",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_PrecosDoParticular_ProfissionalId",
                schema: "cdml",
                table: "PrecosDoParticular",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_PrecosDoParticular_Tipo_VigenteDe",
                schema: "cdml",
                table: "PrecosDoParticular",
                columns: new[] { "Tipo", "VigenteDe" });

            migrationBuilder.CreateIndex(
                name: "IX_RecebimentosNoBalcao_AgendamentoId",
                schema: "cdml",
                table: "RecebimentosNoBalcao",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_RecebimentosNoBalcao_ChaveDeIdempotencia",
                schema: "cdml",
                table: "RecebimentosNoBalcao",
                column: "ChaveDeIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecebimentosNoBalcao_Numero",
                schema: "cdml",
                table: "RecebimentosNoBalcao",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecebimentosNoBalcao_PacienteId",
                schema: "cdml",
                table: "RecebimentosNoBalcao",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_RecebimentosNoBalcao_RecebidoPorId_Data",
                schema: "cdml",
                table: "RecebimentosNoBalcao",
                columns: new[] { "RecebidoPorId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_RecebimentosNoBalcao_SessaoDeCaixaId",
                schema: "cdml",
                table: "RecebimentosNoBalcao",
                column: "SessaoDeCaixaId");

            migrationBuilder.CreateIndex(
                name: "IX_RecebimentosNoBalcao_TituloId",
                schema: "cdml",
                table: "RecebimentosNoBalcao",
                column: "TituloId");

            migrationBuilder.CreateIndex(
                name: "IX_SalasDeAtendimento_Nome",
                schema: "cdml",
                table: "SalasDeAtendimento",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeriesDeAgendamentos_PacienteId",
                schema: "cdml",
                table: "SeriesDeAgendamentos",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_SeriesDeAgendamentos_ProfissionalId",
                schema: "cdml",
                table: "SeriesDeAgendamentos",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_SeriesDeAgendamentos_TipoDeAtendimentoId",
                schema: "cdml",
                table: "SeriesDeAgendamentos",
                column: "TipoDeAtendimentoId");

            migrationBuilder.AddForeignKey(
                name: "FK_Agendamentos_SalasDeAtendimento_SalaId",
                schema: "cdml",
                table: "Agendamentos",
                column: "SalaId",
                principalSchema: "cdml",
                principalTable: "SalasDeAtendimento",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Agendamentos_SeriesDeAgendamentos_SerieId",
                schema: "cdml",
                table: "Agendamentos",
                column: "SerieId",
                principalSchema: "cdml",
                principalTable: "SeriesDeAgendamentos",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Agendamentos_TiposDeAtendimentoDaAgenda_TipoDeAtendimentoId",
                schema: "cdml",
                table: "Agendamentos",
                column: "TipoDeAtendimentoId",
                principalSchema: "cdml",
                principalTable: "TiposDeAtendimentoDaAgenda",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AgendasDosProfissionais_SalasDeAtendimento_SalaPadraoId",
                schema: "cdml",
                table: "AgendasDosProfissionais",
                column: "SalaPadraoId",
                principalSchema: "cdml",
                principalTable: "SalasDeAtendimento",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Agendamentos_SalasDeAtendimento_SalaId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropForeignKey(
                name: "FK_Agendamentos_SeriesDeAgendamentos_SerieId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropForeignKey(
                name: "FK_Agendamentos_TiposDeAtendimentoDaAgenda_TipoDeAtendimentoId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropForeignKey(
                name: "FK_AgendasDosProfissionais_SalasDeAtendimento_SalaPadraoId",
                schema: "cdml",
                table: "AgendasDosProfissionais");

            migrationBuilder.DropTable(
                name: "CaixasDoBalcao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ChamadasDosPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ConfiguracaoDoBalcao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ConfiguracaoDoWhatsApp",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ContatosComPacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ContatosDosAgendamentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "DeclaracoesEmitidas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "FormasDosRecebimentosNoBalcao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "MensagensRecebidasDoWhatsApp",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "OfertasDeVaga",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PrecosDoParticular",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PreferenciasDaRecepcao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "SeriesDeAgendamentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "SalasDeAtendimento",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RecebimentosNoBalcao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "MensagensDeWhatsApp",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ListaDeEspera",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "TiposDeAtendimentoDaAgenda",
                schema: "cdml");

            migrationBuilder.DropIndex(
                name: "IX_Pacientes_MescladoNoId",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropIndex(
                name: "IX_AgendasDosProfissionais_SalaPadraoId",
                schema: "cdml",
                table: "AgendasDosProfissionais");

            migrationBuilder.DropIndex(
                name: "IX_Agendamentos_SalaId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropIndex(
                name: "IX_Agendamentos_SerieId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropIndex(
                name: "IX_Agendamentos_TipoDeAtendimentoId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "MescladoEm",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "MescladoNoId",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "MescladoPorNome",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "PreCadastro",
                schema: "cdml",
                table: "Pacientes");

            migrationBuilder.DropColumn(
                name: "PorOrdemDeChegada",
                schema: "cdml",
                table: "AgendasDosProfissionais");

            migrationBuilder.DropColumn(
                name: "SalaPadraoId",
                schema: "cdml",
                table: "AgendasDosProfissionais");

            migrationBuilder.DropColumn(
                name: "Chamadas",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "ChamadoEm",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "Prioridade",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "SaidaPorNome",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "SaiuEm",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "SalaId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "SemHorario",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "SerieId",
                schema: "cdml",
                table: "Agendamentos");

            migrationBuilder.DropColumn(
                name: "TipoDeAtendimentoId",
                schema: "cdml",
                table: "Agendamentos");
        }
    }
}
