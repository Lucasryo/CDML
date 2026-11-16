using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa6Recepcao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Agendamentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    DuracaoEmMinutos = table.Column<int>(type: "integer", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    ConvenioId = table.Column<Guid>(type: "uuid", nullable: true),
                    Encaixe = table.Column<bool>(type: "boolean", nullable: false),
                    CodigoDoProcedimento = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Remarcacoes = table.Column<int>(type: "integer", nullable: false),
                    ConfirmadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConfirmadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ChegouEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ChegadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AtendimentoIniciadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AtendidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AtendidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    FaltaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FaltaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CanceladoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Guia = table.Column<int>(type: "integer", nullable: false),
                    GuiaId = table.Column<Guid>(type: "uuid", nullable: true),
                    MotivoDaGuiaPendente = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Agendamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Agendamentos_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Agendamentos_ConveniosDeFaturamento_ConvenioId",
                        column: x => x.ConvenioId,
                        principalSchema: "cdml",
                        principalTable: "ConveniosDeFaturamento",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Agendamentos_Guias_GuiaId",
                        column: x => x.GuiaId,
                        principalSchema: "cdml",
                        principalTable: "Guias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Agendamentos_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AgendasDosProfissionais",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DuracaoEmMinutos = table.Column<int>(type: "integer", nullable: false),
                    ProcedimentoDaConsulta = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AgendasDosProfissionais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AgendasDosProfissionais_ProfissionaisDaClinica_Id",
                        column: x => x.Id,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AgendasDosProfissionais_acesso_usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "cdml",
                        principalTable: "acesso_usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BloqueiosDaAgenda",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfissionalId = table.Column<Guid>(type: "uuid", nullable: true),
                    De = table.Column<DateOnly>(type: "date", nullable: false),
                    Ate = table.Column<DateOnly>(type: "date", nullable: false),
                    HoraDe = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    HoraAte = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    Motivo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RemovidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RemovidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BloqueiosDaAgenda", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BloqueiosDaAgenda_ProfissionaisDaClinica_ProfissionalId",
                        column: x => x.ProfissionalId,
                        principalSchema: "cdml",
                        principalTable: "ProfissionaisDaClinica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Pacientes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NomeSocial = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DataDeNascimento = table.Column<DateOnly>(type: "date", nullable: true),
                    Sexo = table.Column<int>(type: "integer", nullable: false),
                    TelefoneSecundario = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ResponsavelNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ResponsavelParentesco = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ResponsavelTelefone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ResponsavelCpf = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    ObservacaoAdministrativa = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pacientes", x => x.Id);
                    table.CheckConstraint("CK_Pacientes_ResponsavelCpf", "\"ResponsavelCpf\" IS NULL OR \"ResponsavelCpf\" ~ '^[0-9]{11}$'");
                    table.ForeignKey(
                        name: "FK_Pacientes_Contrapartes_Id",
                        column: x => x.Id,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TurnosDaAgenda",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Dia = table.Column<int>(type: "integer", nullable: false),
                    Inicio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Fim = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    PausaDe = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    PausaAte = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    AgendaId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TurnosDaAgenda", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TurnosDaAgenda_AgendasDosProfissionais_AgendaId",
                        column: x => x.AgendaId,
                        principalSchema: "cdml",
                        principalTable: "AgendasDosProfissionais",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_ConvenioId",
                schema: "cdml",
                table: "Agendamentos",
                column: "ConvenioId");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_Data",
                schema: "cdml",
                table: "Agendamentos",
                column: "Data");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_Guia",
                schema: "cdml",
                table: "Agendamentos",
                column: "Guia",
                filter: "\"Guia\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_GuiaId",
                schema: "cdml",
                table: "Agendamentos",
                column: "GuiaId");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_PacienteId",
                schema: "cdml",
                table: "Agendamentos",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Agendamentos_ProfissionalId_Data_Inicio",
                schema: "cdml",
                table: "Agendamentos",
                columns: new[] { "ProfissionalId", "Data", "Inicio" });

            migrationBuilder.CreateIndex(
                name: "IX_AgendasDosProfissionais_UsuarioId",
                schema: "cdml",
                table: "AgendasDosProfissionais",
                column: "UsuarioId",
                unique: true,
                filter: "\"UsuarioId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BloqueiosDaAgenda_De_Ate",
                schema: "cdml",
                table: "BloqueiosDaAgenda",
                columns: new[] { "De", "Ate" });

            migrationBuilder.CreateIndex(
                name: "IX_BloqueiosDaAgenda_ProfissionalId",
                schema: "cdml",
                table: "BloqueiosDaAgenda",
                column: "ProfissionalId");

            migrationBuilder.CreateIndex(
                name: "IX_Pacientes_DataDeNascimento",
                schema: "cdml",
                table: "Pacientes",
                column: "DataDeNascimento");

            migrationBuilder.CreateIndex(
                name: "IX_TurnosDaAgenda_AgendaId",
                schema: "cdml",
                table: "TurnosDaAgenda",
                column: "AgendaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Agendamentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "BloqueiosDaAgenda",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Pacientes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "TurnosDaAgenda",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "AgendasDosProfissionais",
                schema: "cdml");
        }
    }
}
