using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa23CrmChatERecursos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HorasDeAntecedencia",
                schema: "cdml",
                table: "ConfiguracaoDoWhatsApp",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ConversasDoCrm",
                schema: "cdml",
                columns: table => new
                {
                    Chave = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    LidaAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ResponsavelId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResponsavelNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EncerradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncerradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConversasDoCrm", x => x.Chave);
                });

            migrationBuilder.CreateTable(
                name: "EnviosDoCrm",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChaveDeIdempotencia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ModeloId = table.Column<Guid>(type: "uuid", nullable: false),
                    Modelo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Idioma = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Para = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    VariaveisJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Texto = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    Simulado = table.Column<bool>(type: "boolean", nullable: false),
                    Incerto = table.Column<bool>(type: "boolean", nullable: false),
                    IdNaMeta = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Tentativas = table.Column<int>(type: "integer", nullable: false),
                    Intencao = table.Column<int>(type: "integer", nullable: true),
                    TextoDaResposta = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EnfileiradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EnfileiradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EnviadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EntregueEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RespondidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FalhouEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    TextoLivre = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnviosDoCrm", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "equipe_conversas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CriadaPorNome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    UltimaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipe_conversas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EtapasDoFunil",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Gatilho = table.Column<int>(type: "integer", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EtapasDoFunil", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ModelosDoCrm",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Idioma = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Categoria = table.Column<int>(type: "integer", nullable: false),
                    Finalidade = table.Column<int>(type: "integer", nullable: false),
                    Corpo = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    Botoes = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelosDoCrm", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "equipe_conversas_membros",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversaId = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    EntrouEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LidaAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipe_conversas_membros", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipe_conversas_membros_equipe_conversas_ConversaId",
                        column: x => x.ConversaId,
                        principalSchema: "cdml",
                        principalTable: "equipe_conversas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "equipe_mensagens",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConversaId = table.Column<Guid>(type: "uuid", nullable: false),
                    AutorId = table.Column<Guid>(type: "uuid", nullable: true),
                    AutorNome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Texto = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EnviadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_equipe_mensagens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_equipe_mensagens_equipe_conversas_ConversaId",
                        column: x => x.ConversaId,
                        principalSchema: "cdml",
                        principalTable: "equipe_conversas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContatosDoCrm",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uuid", nullable: true),
                    Nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Telefone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Origem = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ResponsavelId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResponsavelNome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Etiquetas = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EtapaId = table.Column<Guid>(type: "uuid", nullable: false),
                    EtapaDesde = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AlteradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContatosDoCrm", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContatosDoCrm_Contrapartes_PacienteId",
                        column: x => x.PacienteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContatosDoCrm_EtapasDoFunil_EtapaId",
                        column: x => x.EtapaId,
                        principalSchema: "cdml",
                        principalTable: "EtapasDoFunil",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InteracoesDoCrm",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContatoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Texto = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AutorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AgendamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Chave = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Envio = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InteracoesDoCrm", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InteracoesDoCrm_ContatosDoCrm_ContatoId",
                        column: x => x.ContatoId,
                        principalSchema: "cdml",
                        principalTable: "ContatosDoCrm",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContatosDoCrm_EtapaId",
                schema: "cdml",
                table: "ContatosDoCrm",
                column: "EtapaId");

            migrationBuilder.CreateIndex(
                name: "IX_ContatosDoCrm_PacienteId",
                schema: "cdml",
                table: "ContatosDoCrm",
                column: "PacienteId",
                unique: true,
                filter: "\"PacienteId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EnviosDoCrm_AgendamentoId",
                schema: "cdml",
                table: "EnviosDoCrm",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_EnviosDoCrm_ChaveDeIdempotencia",
                schema: "cdml",
                table: "EnviosDoCrm",
                column: "ChaveDeIdempotencia",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnviosDoCrm_EnfileiradoEm",
                schema: "cdml",
                table: "EnviosDoCrm",
                column: "EnfileiradoEm");

            migrationBuilder.CreateIndex(
                name: "IX_EnviosDoCrm_IdNaMeta",
                schema: "cdml",
                table: "EnviosDoCrm",
                column: "IdNaMeta");

            migrationBuilder.CreateIndex(
                name: "IX_equipe_conversas_UltimaEm",
                schema: "cdml",
                table: "equipe_conversas",
                column: "UltimaEm");

            migrationBuilder.CreateIndex(
                name: "IX_equipe_conversas_membros_ConversaId_UsuarioId",
                schema: "cdml",
                table: "equipe_conversas_membros",
                columns: new[] { "ConversaId", "UsuarioId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_equipe_conversas_membros_UsuarioId",
                schema: "cdml",
                table: "equipe_conversas_membros",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_equipe_mensagens_ConversaId_EnviadaEm",
                schema: "cdml",
                table: "equipe_mensagens",
                columns: new[] { "ConversaId", "EnviadaEm" });

            migrationBuilder.CreateIndex(
                name: "IX_EtapasDoFunil_Ordem",
                schema: "cdml",
                table: "EtapasDoFunil",
                column: "Ordem");

            migrationBuilder.CreateIndex(
                name: "IX_InteracoesDoCrm_AgendamentoId",
                schema: "cdml",
                table: "InteracoesDoCrm",
                column: "AgendamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_InteracoesDoCrm_ContatoId_Chave",
                schema: "cdml",
                table: "InteracoesDoCrm",
                columns: new[] { "ContatoId", "Chave" },
                unique: true,
                filter: "\"Chave\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InteracoesDoCrm_ContatoId_Em",
                schema: "cdml",
                table: "InteracoesDoCrm",
                columns: new[] { "ContatoId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_ModelosDoCrm_Nome",
                schema: "cdml",
                table: "ModelosDoCrm",
                column: "Nome",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConversasDoCrm",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "EnviosDoCrm",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "equipe_conversas_membros",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "equipe_mensagens",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "InteracoesDoCrm",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ModelosDoCrm",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "equipe_conversas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ContatosDoCrm",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "EtapasDoFunil",
                schema: "cdml");

            migrationBuilder.DropColumn(
                name: "HorasDeAntecedencia",
                schema: "cdml",
                table: "ConfiguracaoDoWhatsApp");
        }
    }
}
