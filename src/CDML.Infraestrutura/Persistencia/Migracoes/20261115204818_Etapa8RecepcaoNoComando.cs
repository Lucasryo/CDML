using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa8RecepcaoNoComando : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AutorizacoesDosAgendamentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: false),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Protocolo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    PedidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PedidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Pedidos = table.Column<int>(type: "integer", nullable: false),
                    Senha = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    DataDaAutorizacao = table.Column<DateOnly>(type: "date", nullable: true),
                    ValidadeDaSenha = table.Column<DateOnly>(type: "date", nullable: true),
                    MotivoDaNegativa = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RespondidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RespondidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AutorizacoesDosAgendamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AutorizacoesDosAgendamentos_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AutorizacoesDosAgendamentos_ConveniosDeFaturamento_Convenio~",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocumentosParaEntregar",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Protocolo = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    PrometidoPara = table.Column<DateOnly>(type: "date", nullable: true),
                    Observacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PedidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PedidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NaClinicaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NaClinicaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AvisadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AvisadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MeioDoAviso = table.Column<int>(type: "integer", nullable: true),
                    EntregueEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EntreguePorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Forma = table.Column<int>(type: "integer", nullable: true),
                    QuemRetirou = table.Column<int>(type: "integer", nullable: true),
                    RetiradoPorNome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    DocumentoDeQuemRetirou = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    EnviadoPara = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CanceladoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentosParaEntregar", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentosParaEntregar_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentosParaEntregar_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ImprevistosDosProfissionais",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    MinutosDeAtraso = table.Column<int>(type: "integer", nullable: true),
                    ChegadaPrevista = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    SaiAs = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EncerradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncerradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoEncerramento = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    BloqueioId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImprevistosDosProfissionais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImprevistosDosProfissionais_BloqueiosDaAgenda_BloqueioId",
                        column: x => x.BloqueioId,
                        principalSchema: "cdml",
                        principalTable: "BloqueiosDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ImprevistosDosProfissionais_ProfissionaisDaClinica_Profissi~",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LigacoesRecebidas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecebidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    Motivo = table.Column<int>(type: "integer", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Observacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LigacoesRecebidas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LigacoesRecebidas_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LigacoesRecebidas_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PassagensDeTurno",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    RegistradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Agendados = table.Column<int>(type: "integer", nullable: false),
                    Atendidos = table.Column<int>(type: "integer", nullable: false),
                    Faltas = table.Column<int>(type: "integer", nullable: false),
                    Cancelados = table.Column<int>(type: "integer", nullable: false),
                    NaClinica = table.Column<int>(type: "integer", nullable: false),
                    AChegar = table.Column<int>(type: "integer", nullable: false),
                    PendenciasAbertas = table.Column<int>(type: "integer", nullable: false),
                    Recebimentos = table.Column<int>(type: "integer", nullable: false),
                    RecebimentosPorForma = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CaixaAberto = table.Column<bool>(type: "boolean", nullable: false),
                    Pendencias = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SubstituiId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PassagensDeTurno", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PassagensDeTurno_PassagensDeTurno_SubstituiId",
                        column: x => x.SubstituiId,
                        principalSchema: "cdml",
                        principalTable: "PassagensDeTurno",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PrazosDeRetorno",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TipoDeAtendimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: true),
                    Dias = table.Column<int>(type: "integer", nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    DefinidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DefinidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DesativadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DesativadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrazosDeRetorno", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrazosDeRetorno_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PrazosDeRetorno_TiposDeAtendimentoDaAgenda_TipoDeAtendiment~",
                        column: x => x.TipoDeAtendimentoId,
                        principalSchema: "cdml",
                        principalTable: "TiposDeAtendimentoDaAgenda",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PresencasDosProfissionais",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Movimento = table.Column<int>(type: "integer", nullable: false),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PresencasDosProfissionais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PresencasDosProfissionais_ProfissionaisDaClinica_Profission~",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Recados",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeQuem = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Telefone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Assunto = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Texto = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SobreSaude = table.Column<bool>(type: "boolean", nullable: false),
                    Destino = table.Column<int>(type: "integer", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Urgencia = table.Column<int>(type: "integer", nullable: false),
                    Prazo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    AnotadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AnotadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    AnotadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RespondidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Desfecho = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recados_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Recados_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RetornosDevidos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Especialidade = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    PedidoPorProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    AgendamentoDeOrigemId = table.Column<Guid>(type: "uuid", nullable: true),
                    Origem = table.Column<int>(type: "integer", nullable: false),
                    DataDeOrigem = table.Column<DateOnly>(type: "date", nullable: false),
                    APartirDe = table.Column<DateOnly>(type: "date", nullable: false),
                    Prazo = table.Column<DateOnly>(type: "date", nullable: false),
                    Orientacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Tentativas = table.Column<int>(type: "integer", nullable: false),
                    UltimoContatoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UltimoContatoResumo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DispensadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DispensadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDaDispensa = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RetornosDevidos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RetornosDevidos_Agendamentos_AgendamentoDeOrigemId",
                        column: x => x.AgendamentoDeOrigemId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RetornosDevidos_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RetornosDevidos_ProfissionaisDaClinica_PedidoPorProfissiona~",
                        column: x => x.PedidoPorProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RetornosDevidos_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PacientesAfetadosPorImprevisto",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ImprevistoId = table.Column<Guid>(type: "uuid", nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    InicioOriginal = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    AtrasoPrevisto = table.Column<int>(type: "integer", nullable: true),
                    JaNaClinica = table.Column<bool>(type: "boolean", nullable: false),
                    AvisadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AvisadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MeioDoAviso = table.Column<int>(type: "integer", nullable: true),
                    Falou = table.Column<bool>(type: "boolean", nullable: true),
                    Decisao = table.Column<int>(type: "integer", nullable: true),
                    DetalheDaDecisao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecididoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecididoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PacientesAfetadosPorImprevisto", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PacientesAfetadosPorImprevisto_Agendamentos_AgendamentoId",
                        column: x => x.AgendamentoId,
                        principalSchema: "cdml",
                        principalTable: "Agendamentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PacientesAfetadosPorImprevisto_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PacientesAfetadosPorImprevisto_ImprevistosDosProfissionais_~",
                        column: x => x.ImprevistoId,
                        principalSchema: "cdml",
                        principalTable: "ImprevistosDosProfissionais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AndamentosDosRecados",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecadoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Texto = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Meio = table.Column<int>(type: "integer", nullable: true),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorId = table.Column<Guid>(type: "uuid", nullable: true),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AndamentosDosRecados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AndamentosDosRecados_Recados_RecadoId",
                        column: x => x.RecadoId,
                        principalSchema: "cdml",
                        principalTable: "Recados",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AndamentosDosRecados_RecadoId",
                schema: "cdml",
                table: "AndamentosDosRecados",
                column: "RecadoId");

            migrationBuilder.CreateIndex(
                name: "IX_AutorizacoesDosAgendamentos_AgendamentoId",
                schema: "cdml",
                table: "AutorizacoesDosAgendamentos",
                column: "AgendamentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AutorizacoesDosAgendamentos_ConvenioId",
                schema: "cdml",
                table: "AutorizacoesDosAgendamentos",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosParaEntregar_PacienteId",
                schema: "cdml",
                table: "DocumentosParaEntregar",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosParaEntregar_ProfissionalId",
                schema: "cdml",
                table: "DocumentosParaEntregar",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosParaEntregar_Protocolo",
                schema: "cdml",
                table: "DocumentosParaEntregar",
                column: "Protocolo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentosParaEntregar_Situacao",
                schema: "cdml",
                table: "DocumentosParaEntregar",
                column: "Situacao",
                filter: "\"Situacao\" < 5");

            migrationBuilder.CreateIndex(
                name: "IX_ImprevistosDosProfissionais_BloqueioId",
                schema: "cdml",
                table: "ImprevistosDosProfissionais",
                column: "BloqueioId");

            migrationBuilder.CreateIndex(
                name: "IX_ImprevistosDosProfissionais_Data_ProfissionalId",
                schema: "cdml",
                table: "ImprevistosDosProfissionais",
                columns: new[] { "Data", "ProfissionalId" });

            migrationBuilder.CreateIndex(
                name: "IX_ImprevistosDosProfissionais_ProfissionalId",
                schema: "cdml",
                table: "ImprevistosDosProfissionais",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_LigacoesRecebidas_AgendamentoId",
                schema: "cdml",
                table: "LigacoesRecebidas",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_LigacoesRecebidas_PacienteId",
                schema: "cdml",
                table: "LigacoesRecebidas",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_LigacoesRecebidas_RecebidaEm",
                schema: "cdml",
                table: "LigacoesRecebidas",
                column: "RecebidaEm");

            migrationBuilder.CreateIndex(
                name: "IX_PacientesAfetadosPorImprevisto_AgendamentoId",
                schema: "cdml",
                table: "PacientesAfetadosPorImprevisto",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_PacientesAfetadosPorImprevisto_ImprevistoId",
                schema: "cdml",
                table: "PacientesAfetadosPorImprevisto",
                column: "ImprevistoId");

            migrationBuilder.CreateIndex(
                name: "IX_PacientesAfetadosPorImprevisto_PacienteId",
                schema: "cdml",
                table: "PacientesAfetadosPorImprevisto",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_PassagensDeTurno_Data_RegistradaEm",
                schema: "cdml",
                table: "PassagensDeTurno",
                columns: new[] { "Data", "RegistradaEm" });

            migrationBuilder.CreateIndex(
                name: "IX_PassagensDeTurno_SubstituiId",
                schema: "cdml",
                table: "PassagensDeTurno",
                column: "SubstituiId");

            migrationBuilder.CreateIndex(
                name: "IX_PrazosDeRetorno_ConvenioId",
                schema: "cdml",
                table: "PrazosDeRetorno",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_PrazosDeRetorno_TipoDeAtendimentoId_ConvenioId",
                schema: "cdml",
                table: "PrazosDeRetorno",
                columns: new[] { "TipoDeAtendimentoId", "ConvenioId" },
                filter: "\"Ativo\"");

            migrationBuilder.CreateIndex(
                name: "IX_PresencasDosProfissionais_Data_ProfissionalId",
                schema: "cdml",
                table: "PresencasDosProfissionais",
                columns: new[] { "Data", "ProfissionalId" });

            migrationBuilder.CreateIndex(
                name: "IX_PresencasDosProfissionais_ProfissionalId",
                schema: "cdml",
                table: "PresencasDosProfissionais",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_Recados_PacienteId",
                schema: "cdml",
                table: "Recados",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Recados_ProfissionalId",
                schema: "cdml",
                table: "Recados",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_Recados_Situacao",
                schema: "cdml",
                table: "Recados",
                column: "Situacao",
                filter: "\"Situacao\" <> 3");

            migrationBuilder.CreateIndex(
                name: "IX_RetornosDevidos_AgendamentoDeOrigemId",
                schema: "cdml",
                table: "RetornosDevidos",
                column: "AgendamentoDeOrigemId");

            migrationBuilder.CreateIndex(
                name: "IX_RetornosDevidos_PacienteId",
                schema: "cdml",
                table: "RetornosDevidos",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_RetornosDevidos_PedidoPorProfissionalId",
                schema: "cdml",
                table: "RetornosDevidos",
                column: "PedidoPorProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_RetornosDevidos_Prazo",
                schema: "cdml",
                table: "RetornosDevidos",
                column: "Prazo",
                filter: "\"Situacao\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_RetornosDevidos_ProfissionalId",
                schema: "cdml",
                table: "RetornosDevidos",
                column: "ProfissionalId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AndamentosDosRecados",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "AutorizacoesDosAgendamentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "DocumentosParaEntregar",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "LigacoesRecebidas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PacientesAfetadosPorImprevisto",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PassagensDeTurno",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PrazosDeRetorno",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "PresencasDosProfissionais",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RetornosDevidos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Recados",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ImprevistosDosProfissionais",
                schema: "cdml");
        }
    }
}
