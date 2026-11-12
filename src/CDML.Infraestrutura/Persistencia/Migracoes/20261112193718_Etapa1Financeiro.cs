using System;
using System.Collections.Generic;
using CDML.Infraestrutura.Persistencia.Acesso;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa1Financeiro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cdml");

            migrationBuilder.CreateTable(
                name: "acesso_perfis",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    TodasAsPermissoes = table.Column<bool>(type: "boolean", nullable: false),
                    Partida = table.Column<int>(type: "integer", nullable: false),
                    Permissoes = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acesso_perfis", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "acesso_permissoes_conhecidas",
                schema: "cdml",
                columns: table => new
                {
                    Codigo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    VistaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acesso_permissoes_conhecidas", x => x.Codigo);
                });

            migrationBuilder.CreateTable(
                name: "acesso_trilha",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Quando = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AutorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Detalhe = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Origem = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acesso_trilha", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Anexos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Dono = table.Column<int>(type: "integer", nullable: false),
                    DonoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Chave = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    NomeOriginal = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    TipoDeConteudo = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Tamanho = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AnexadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AnexadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Anexos", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Categorias",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Natureza = table.Column<int>(type: "integer", nullable: false),
                    PaiId = table.Column<Guid>(type: "uuid", nullable: true),
                    AceitaLancamento = table.Column<bool>(type: "boolean", nullable: false),
                    Papel = table.Column<int>(type: "integer", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Categorias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Categorias_Categorias_PaiId",
                        column: x => x.PaiId,
                        principalSchema: "cdml",
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CentrosDeCusto",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Codigo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CentrosDeCusto", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_envio",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DevedorId = table.Column<Guid>(type: "uuid", nullable: false),
                    NomeDoDevedor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Canal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EtapaId = table.Column<Guid>(type: "uuid", nullable: true),
                    NomeDaEtapa = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DiasDaEtapa = table.Column<int>(type: "integer", nullable: true),
                    DiaDeReferencia = table.Column<DateOnly>(type: "date", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Manual = table.Column<bool>(type: "boolean", nullable: false),
                    Destino = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    Assunto = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Texto = table.Column<string>(type: "text", nullable: false),
                    Html = table.Column<string>(type: "text", nullable: false),
                    TextoCurto = table.Column<string>(type: "text", nullable: false),
                    LinkWhatsApp = table.Column<string>(type: "text", nullable: true),
                    MotivoDoDesvio = table.Column<string>(type: "text", nullable: true),
                    PausaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Situacao = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ChaveDeIdempotencia = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ConcluidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConcluidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_envio", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_pausa",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DevedorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Motivo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Ate = table.Column<DateOnly>(type: "date", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    RegistradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EncerradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EncerradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AvisoDeVencimentoGerado = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_pausa", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_recusa_de_contato",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DevedorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    RegistradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradaPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegistradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RetiradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RetiradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_recusa_de_contato", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_regua",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Ligada = table.Column<bool>(type: "boolean", nullable: false),
                    InicioDoEnvio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    FimDoEnvio = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    ToleranciaEmDias = table.Column<int>(type: "integer", nullable: false),
                    MaximoPorSemana = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_regua", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_trilha",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    UsuarioNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Acao = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    AlvoId = table.Column<Guid>(type: "uuid", nullable: true),
                    Detalhe = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_trilha", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ConfiguracaoDoFinanceiro",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LimiteDeAprovacao = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ChavePix = table.Column<string>(type: "character varying(77)", maxLength: 77, nullable: true),
                    NomeDoRecebedor = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    CidadeDoRecebedor = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    DocumentoDoRecebedor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    EnderecoNoRecibo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    NomeDaClinica = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    RazaoSocial = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TelefoneDaClinica = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ToleranciaDeDiasNaConciliacao = table.Column<int>(type: "integer", nullable: false),
                    HorizonteDeRecorrenciaEmMeses = table.Column<int>(type: "integer", nullable: false),
                    LimitesDasFaixasDeAtraso = table.Column<int[]>(type: "integer[]", nullable: false),
                    AlteradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlteradaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracaoDoFinanceiro", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ContasFinanceiras",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Banco = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Agencia = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    SaldoInicial = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    DataDoSaldoInicial = table.Column<DateOnly>(type: "date", nullable: false),
                    DiaDeVencimentoDaFatura = table.Column<int>(type: "integer", nullable: true),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContasFinanceiras", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Contrapartes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NomeFantasia = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TipoDeDocumento = table.Column<int>(type: "integer", nullable: true),
                    Documento = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Telefone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Endereco = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PrazoDeRecebimentoEmDias = table.Column<int>(type: "integer", nullable: true),
                    ConsenteEmail = table.Column<bool>(type: "boolean", nullable: false),
                    ConsenteWhatsApp = table.Column<bool>(type: "boolean", nullable: false),
                    ConsenteSms = table.Column<bool>(type: "boolean", nullable: false),
                    ConsentimentoRegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConsentimentoRegistradoPor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ConsentimentoOrigem = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contrapartes", x => x.Id);
                    table.CheckConstraint("CK_Contrapartes_Documento", "\"Documento\" IS NULL OR \"Documento\" ~ '^([0-9]{11}|[0-9A-Z]{12}[0-9]{2})$'");
                });

            migrationBuilder.CreateTable(
                name: "FechamentosDeMes",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Ano = table.Column<int>(type: "integer", nullable: false),
                    Mes = table.Column<int>(type: "integer", nullable: false),
                    FechadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FechadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    FechadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReabertoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReabertoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDaReabertura = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FechamentosDeMes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FeriadosLocais",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Abrangencia = table.Column<int>(type: "integer", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeriadosLocais", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FormasDePagamento",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormasDePagamento", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RegrasDeConciliacao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContaFinanceiraId = table.Column<Guid>(type: "uuid", nullable: false),
                    Padrao = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Sentido = table.Column<int>(type: "integer", nullable: false),
                    CategoriaId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContraparteId = table.Column<Guid>(type: "uuid", nullable: true),
                    VezesUsada = table.Column<int>(type: "integer", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UltimoUsoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegrasDeConciliacao", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TrilhaDoFinanceiro",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    Momento = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    UsuarioNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Acao = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Entidade = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    EntidadeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Resumo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrilhaDoFinanceiro", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "acesso_usuarios",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PerfilId = table.Column<Guid>(type: "uuid", nullable: false),
                    HashDaSenha = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SenhaProvisoriaVenceEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SegredoDoSegundoFator = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    UltimoPassoAceito = table.Column<long>(type: "bigint", nullable: false),
                    FalhasSeguidas = table.Column<int>(type: "integer", nullable: false),
                    BloqueadoAte = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    CarimboDeSeguranca = table.Column<Guid>(type: "uuid", nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UltimaEntradaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PermissoesExtras = table.Column<List<string>>(type: "text[]", nullable: false),
                    PermissoesRetiradas = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acesso_usuarios", x => x.Id);
                    table.ForeignKey(
                        name: "FK_acesso_usuarios_acesso_perfis_PerfilId",
                        column: x => x.PerfilId,
                        principalSchema: "cdml",
                        principalTable: "acesso_perfis",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_envio_item",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnvioId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParcelaId = table.Column<Guid>(type: "uuid", nullable: false),
                    EtapaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Vencimento = table.Column<DateOnly>(type: "date", nullable: false),
                    DiasEmAtraso = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_envio_item", x => x.Id);
                    table.ForeignKey(
                        name: "FK_cobranca_envio_item_cobranca_envio_EnvioId",
                        column: x => x.EnvioId,
                        principalSchema: "cdml",
                        principalTable: "cobranca_envio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_envio_tentativa",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnvioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Desfecho = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    IdentificadorNoProvedor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Mensagem = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_envio_tentativa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_cobranca_envio_tentativa_cobranca_envio_EnvioId",
                        column: x => x.EnvioId,
                        principalSchema: "cdml",
                        principalTable: "cobranca_envio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "cobranca_etapa",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReguaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    DiasEmRelacaoAoVencimento = table.Column<int>(type: "integer", nullable: false),
                    Canal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Ligada = table.Column<bool>(type: "boolean", nullable: false),
                    ModeloAssunto = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ModeloTexto = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    ModeloHtml = table.Column<string>(type: "text", nullable: true),
                    ModeloTextoCurto = table.Column<string>(type: "character varying(700)", maxLength: 700, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cobranca_etapa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_cobranca_etapa_cobranca_regua_ReguaId",
                        column: x => x.ReguaId,
                        principalSchema: "cdml",
                        principalTable: "cobranca_regua",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ExtratosImportados",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContaFinanceiraId = table.Column<Guid>(type: "uuid", nullable: false),
                    NomeDoArquivo = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                    ChaveDoArquivo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Inicio = table.Column<DateOnly>(type: "date", nullable: true),
                    Fim = table.Column<DateOnly>(type: "date", nullable: true),
                    SaldoFinal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    LinhasNovas = table.Column<int>(type: "integer", nullable: false),
                    LinhasRepetidas = table.Column<int>(type: "integer", nullable: false),
                    LinhasRecusadas = table.Column<int>(type: "integer", nullable: false),
                    ImportadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ImportadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExtratosImportados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExtratosImportados_ContasFinanceiras_ContaFinanceiraId",
                        column: x => x.ContaFinanceiraId,
                        principalSchema: "cdml",
                        principalTable: "ContasFinanceiras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SessoesDeCaixa",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContaFinanceiraId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperadorId = table.Column<Guid>(type: "uuid", nullable: true),
                    OperadorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AbertaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DataDeAbertura = table.Column<DateOnly>(type: "date", nullable: false),
                    SaldoEsperadoNaAbertura = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    ContadoNaAbertura = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    JustificativaNaAbertura = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FechadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SaldoEsperadoNoFechamento = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ContadoNoFechamento = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    JustificativaNoFechamento = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReabertaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReabertaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDaReabertura = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessoesDeCaixa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SessoesDeCaixa_ContasFinanceiras_ContaFinanceiraId",
                        column: x => x.ContaFinanceiraId,
                        principalSchema: "cdml",
                        principalTable: "ContasFinanceiras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Recorrencias",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Natureza = table.Column<int>(type: "integer", nullable: false),
                    ContraparteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CategoriaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    DiaDoVencimento = table.Column<int>(type: "integer", nullable: false),
                    IntervaloEmMeses = table.Column<int>(type: "integer", nullable: false),
                    Inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    Fim = table.Column<DateOnly>(type: "date", nullable: true),
                    VigenteDesde = table.Column<DateOnly>(type: "date", nullable: false),
                    PausadaDesde = table.Column<DateOnly>(type: "date", nullable: true),
                    GerarAPartirDe = table.Column<DateOnly>(type: "date", nullable: false),
                    Ativa = table.Column<bool>(type: "boolean", nullable: false),
                    CriadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recorrencias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recorrencias_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalSchema: "cdml",
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Recorrencias_Contrapartes_ContraparteId",
                        column: x => x.ContraparteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Titulos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Natureza = table.Column<int>(type: "integer", nullable: false),
                    ContraparteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Documento = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CategoriaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Competencia = table.Column<DateOnly>(type: "date", nullable: false),
                    Origem = table.Column<int>(type: "integer", nullable: false),
                    ChaveDeOrigem = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    RecorrenciaId = table.Column<Guid>(type: "uuid", nullable: true),
                    LinhaDigitavel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Observacao = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    MultaPercentual = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    JurosAoMesPercentual = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CriadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    CriadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CanceladoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CanceladoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDoCancelamento = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Titulos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Titulos_Categorias_CategoriaId",
                        column: x => x.CategoriaId,
                        principalSchema: "cdml",
                        principalTable: "Categorias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Titulos_Contrapartes_ContraparteId",
                        column: x => x.ContraparteId,
                        principalSchema: "cdml",
                        principalTable: "Contrapartes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "acesso_codigos_de_recuperacao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VenceEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UsadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EmitidoPeloGestor = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acesso_codigos_de_recuperacao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_acesso_codigos_de_recuperacao_acesso_usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "cdml",
                        principalTable: "acesso_usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "acesso_pedidos_de_redefinicao",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    HashDoToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CriadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VenceEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_acesso_pedidos_de_redefinicao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_acesso_pedidos_de_redefinicao_acesso_usuarios_UsuarioId",
                        column: x => x.UsuarioId,
                        principalSchema: "cdml",
                        principalTable: "acesso_usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LinhasDoExtrato",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContaFinanceiraId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExtratoImportadoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    IdentificadorNoBanco = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Documento = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    SaldoApos = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    ChaveDeDuplicidade = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Situacao = table.Column<int>(type: "integer", nullable: false),
                    ResolvidaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvidaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoIgnorada = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LinhasDoExtrato", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LinhasDoExtrato_ExtratosImportados_ExtratoImportadoId",
                        column: x => x.ExtratoImportadoId,
                        principalSchema: "cdml",
                        principalTable: "ExtratosImportados",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RecorrenciasRateio",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CentroDeCustoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Percentual = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    RecorrenciaId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecorrenciasRateio", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecorrenciasRateio_Recorrencias_RecorrenciaId",
                        column: x => x.RecorrenciaId,
                        principalSchema: "cdml",
                        principalTable: "Recorrencias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Parcelas",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<int>(type: "integer", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    VencimentoOriginal = table.Column<DateOnly>(type: "date", nullable: false),
                    Vencimento = table.Column<DateOnly>(type: "date", nullable: false),
                    ValorBaixado = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    UltimaBaixaEm = table.Column<DateOnly>(type: "date", nullable: true),
                    AprovadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AprovadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RecusadaEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RecusadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MotivoDaRecusa = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Parcelas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Parcelas_Titulos_TituloId",
                        column: x => x.TituloId,
                        principalSchema: "cdml",
                        principalTable: "Titulos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TitulosRateio",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CentroDeCustoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Percentual = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TitulosRateio", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TitulosRateio_CentrosDeCusto_CentroDeCustoId",
                        column: x => x.CentroDeCustoId,
                        principalSchema: "cdml",
                        principalTable: "CentrosDeCusto",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TitulosRateio_Titulos_TituloId",
                        column: x => x.TituloId,
                        principalSchema: "cdml",
                        principalTable: "Titulos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Movimentos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContaFinanceiraId = table.Column<Guid>(type: "uuid", nullable: false),
                    Data = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Tipo = table.Column<int>(type: "integer", nullable: false),
                    Descricao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    FormaDePagamentoId = table.Column<Guid>(type: "uuid", nullable: true),
                    TituloId = table.Column<Guid>(type: "uuid", nullable: true),
                    ParcelaId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContraparteId = table.Column<Guid>(type: "uuid", nullable: true),
                    ValorPrincipal = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Juros = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Multa = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Desconto = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    CategoriaId = table.Column<Guid>(type: "uuid", nullable: true),
                    TransferenciaId = table.Column<Guid>(type: "uuid", nullable: true),
                    EspecieDaTransferencia = table.Column<int>(type: "integer", nullable: true),
                    SessaoDeCaixaId = table.Column<Guid>(type: "uuid", nullable: true),
                    EstornoDeId = table.Column<Guid>(type: "uuid", nullable: true),
                    EstornadoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    MotivoDoEstorno = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LinhaDoExtratoId = table.Column<Guid>(type: "uuid", nullable: true),
                    ConciliadoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConciliadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ChaveDeIdempotencia = table.Column<Guid>(type: "uuid", nullable: true),
                    Observacao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RegistradoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RegistradoPorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegistradoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Movimentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Movimentos_ContasFinanceiras_ContaFinanceiraId",
                        column: x => x.ContaFinanceiraId,
                        principalSchema: "cdml",
                        principalTable: "ContasFinanceiras",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Movimentos_Movimentos_EstornoDeId",
                        column: x => x.EstornoDeId,
                        principalSchema: "cdml",
                        principalTable: "Movimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Movimentos_Parcelas_ParcelaId",
                        column: x => x.ParcelaId,
                        principalSchema: "cdml",
                        principalTable: "Parcelas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Movimentos_Titulos_TituloId",
                        column: x => x.TituloId,
                        principalSchema: "cdml",
                        principalTable: "Titulos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Recibos",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Numero = table.Column<long>(type: "bigint", nullable: false),
                    MovimentoId = table.Column<Guid>(type: "uuid", nullable: false),
                    DataDoPagamento = table.Column<DateOnly>(type: "date", nullable: false),
                    Valor = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    PagadorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PagadorDocumento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Referente = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    FormaDePagamento = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    ValorDoTitulo = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    RecebidoAntes = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    EmitidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EmitidoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recibos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recibos_Movimentos_MovimentoId",
                        column: x => x.MovimentoId,
                        principalSchema: "cdml",
                        principalTable: "Movimentos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_acesso_codigos_de_recuperacao_UsuarioId",
                schema: "cdml",
                table: "acesso_codigos_de_recuperacao",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_acesso_pedidos_de_redefinicao_HashDoToken",
                schema: "cdml",
                table: "acesso_pedidos_de_redefinicao",
                column: "HashDoToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_acesso_pedidos_de_redefinicao_UsuarioId",
                schema: "cdml",
                table: "acesso_pedidos_de_redefinicao",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_acesso_perfis_Nome",
                schema: "cdml",
                table: "acesso_perfis",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_acesso_trilha_Quando",
                schema: "cdml",
                table: "acesso_trilha",
                column: "Quando");

            migrationBuilder.CreateIndex(
                name: "IX_acesso_trilha_UsuarioId",
                schema: "cdml",
                table: "acesso_trilha",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_acesso_usuarios_Email",
                schema: "cdml",
                table: "acesso_usuarios",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_acesso_usuarios_PerfilId",
                schema: "cdml",
                table: "acesso_usuarios",
                column: "PerfilId");

            migrationBuilder.CreateIndex(
                name: "IX_Anexos_Dono_DonoId_Sha256",
                schema: "cdml",
                table: "Anexos",
                columns: new[] { "Dono", "DonoId", "Sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Categorias_Codigo",
                schema: "cdml",
                table: "Categorias",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Categorias_PaiId",
                schema: "cdml",
                table: "Categorias",
                column: "PaiId");

            migrationBuilder.CreateIndex(
                name: "IX_CentrosDeCusto_Codigo",
                schema: "cdml",
                table: "CentrosDeCusto",
                column: "Codigo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_envio_DevedorId",
                schema: "cdml",
                table: "cobranca_envio",
                column: "DevedorId");

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_envio_DiaDeReferencia_DevedorId",
                schema: "cdml",
                table: "cobranca_envio",
                columns: new[] { "DiaDeReferencia", "DevedorId" });

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_envio_Situacao_Canal",
                schema: "cdml",
                table: "cobranca_envio",
                columns: new[] { "Situacao", "Canal" });

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_envio_item_EnvioId",
                schema: "cdml",
                table: "cobranca_envio_item",
                column: "EnvioId");

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_envio_item_ParcelaId_EtapaId",
                schema: "cdml",
                table: "cobranca_envio_item",
                columns: new[] { "ParcelaId", "EtapaId" },
                unique: true,
                filter: "\"EtapaId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_envio_tentativa_EnvioId",
                schema: "cdml",
                table: "cobranca_envio_tentativa",
                column: "EnvioId");

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_etapa_ReguaId_DiasEmRelacaoAoVencimento",
                schema: "cdml",
                table: "cobranca_etapa",
                columns: new[] { "ReguaId", "DiasEmRelacaoAoVencimento" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_pausa_DevedorId",
                schema: "cdml",
                table: "cobranca_pausa",
                column: "DevedorId");

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_recusa_de_contato_DevedorId",
                schema: "cdml",
                table: "cobranca_recusa_de_contato",
                column: "DevedorId");

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_trilha_AlvoId",
                schema: "cdml",
                table: "cobranca_trilha",
                column: "AlvoId");

            migrationBuilder.CreateIndex(
                name: "IX_cobranca_trilha_Em",
                schema: "cdml",
                table: "cobranca_trilha",
                column: "Em");

            migrationBuilder.CreateIndex(
                name: "IX_Contrapartes_Documento",
                schema: "cdml",
                table: "Contrapartes",
                column: "Documento");

            migrationBuilder.CreateIndex(
                name: "IX_Contrapartes_Tipo_Nome",
                schema: "cdml",
                table: "Contrapartes",
                columns: new[] { "Tipo", "Nome" });

            migrationBuilder.CreateIndex(
                name: "IX_ExtratosImportados_ContaFinanceiraId",
                schema: "cdml",
                table: "ExtratosImportados",
                column: "ContaFinanceiraId");

            migrationBuilder.CreateIndex(
                name: "IX_FechamentosDeMes_UmVigente",
                schema: "cdml",
                table: "FechamentosDeMes",
                columns: new[] { "Ano", "Mes" },
                unique: true,
                filter: "\"ReabertoEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FeriadosLocais_Data",
                schema: "cdml",
                table: "FeriadosLocais",
                column: "Data",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FormasDePagamento_Nome",
                schema: "cdml",
                table: "FormasDePagamento",
                column: "Nome",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LinhasDoExtrato_ContaFinanceiraId_ChaveDeDuplicidade",
                schema: "cdml",
                table: "LinhasDoExtrato",
                columns: new[] { "ContaFinanceiraId", "ChaveDeDuplicidade" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LinhasDoExtrato_ContaFinanceiraId_Data",
                schema: "cdml",
                table: "LinhasDoExtrato",
                columns: new[] { "ContaFinanceiraId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_LinhasDoExtrato_ExtratoImportadoId",
                schema: "cdml",
                table: "LinhasDoExtrato",
                column: "ExtratoImportadoId");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_ChaveDeIdempotencia",
                schema: "cdml",
                table: "Movimentos",
                column: "ChaveDeIdempotencia",
                unique: true,
                filter: "\"ChaveDeIdempotencia\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_ContaFinanceiraId_Data",
                schema: "cdml",
                table: "Movimentos",
                columns: new[] { "ContaFinanceiraId", "Data" });

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_EstornoDeId",
                schema: "cdml",
                table: "Movimentos",
                column: "EstornoDeId",
                unique: true,
                filter: "\"EstornoDeId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_LinhaDoExtratoId",
                schema: "cdml",
                table: "Movimentos",
                column: "LinhaDoExtratoId");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_ParcelaId",
                schema: "cdml",
                table: "Movimentos",
                column: "ParcelaId");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_SessaoDeCaixaId",
                schema: "cdml",
                table: "Movimentos",
                column: "SessaoDeCaixaId");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_TituloId",
                schema: "cdml",
                table: "Movimentos",
                column: "TituloId");

            migrationBuilder.CreateIndex(
                name: "IX_Movimentos_TransferenciaId",
                schema: "cdml",
                table: "Movimentos",
                column: "TransferenciaId");

            migrationBuilder.CreateIndex(
                name: "IX_Parcelas_TituloId_Numero",
                schema: "cdml",
                table: "Parcelas",
                columns: new[] { "TituloId", "Numero" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Parcelas_Vencimento",
                schema: "cdml",
                table: "Parcelas",
                column: "Vencimento");

            migrationBuilder.CreateIndex(
                name: "IX_Recibos_MovimentoId",
                schema: "cdml",
                table: "Recibos",
                column: "MovimentoId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recibos_Numero",
                schema: "cdml",
                table: "Recibos",
                column: "Numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recorrencias_CategoriaId",
                schema: "cdml",
                table: "Recorrencias",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_Recorrencias_ContraparteId",
                schema: "cdml",
                table: "Recorrencias",
                column: "ContraparteId");

            migrationBuilder.CreateIndex(
                name: "IX_RecorrenciasRateio_RecorrenciaId",
                schema: "cdml",
                table: "RecorrenciasRateio",
                column: "RecorrenciaId");

            migrationBuilder.CreateIndex(
                name: "IX_RegrasDeConciliacao_ContaFinanceiraId_Padrao_Sentido",
                schema: "cdml",
                table: "RegrasDeConciliacao",
                columns: new[] { "ContaFinanceiraId", "Padrao", "Sentido" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SessoesDeCaixa_AbertaEm",
                schema: "cdml",
                table: "SessoesDeCaixa",
                column: "AbertaEm");

            migrationBuilder.CreateIndex(
                name: "IX_SessoesDeCaixa_UmaAbertaPorConta",
                schema: "cdml",
                table: "SessoesDeCaixa",
                column: "ContaFinanceiraId",
                unique: true,
                filter: "\"FechadaEm\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Titulos_CategoriaId",
                schema: "cdml",
                table: "Titulos",
                column: "CategoriaId");

            migrationBuilder.CreateIndex(
                name: "IX_Titulos_ChaveDeOrigem",
                schema: "cdml",
                table: "Titulos",
                column: "ChaveDeOrigem",
                unique: true,
                filter: "\"ChaveDeOrigem\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Titulos_ContraparteId",
                schema: "cdml",
                table: "Titulos",
                column: "ContraparteId");

            migrationBuilder.CreateIndex(
                name: "IX_Titulos_Natureza_Competencia",
                schema: "cdml",
                table: "Titulos",
                columns: new[] { "Natureza", "Competencia" });

            migrationBuilder.CreateIndex(
                name: "IX_Titulos_RecorrenciaId",
                schema: "cdml",
                table: "Titulos",
                column: "RecorrenciaId");

            migrationBuilder.CreateIndex(
                name: "IX_TitulosRateio_CentroDeCustoId",
                schema: "cdml",
                table: "TitulosRateio",
                column: "CentroDeCustoId");

            migrationBuilder.CreateIndex(
                name: "IX_TitulosRateio_TituloId",
                schema: "cdml",
                table: "TitulosRateio",
                column: "TituloId");

            migrationBuilder.CreateIndex(
                name: "IX_TrilhaDoFinanceiro_Entidade_EntidadeId",
                schema: "cdml",
                table: "TrilhaDoFinanceiro",
                columns: new[] { "Entidade", "EntidadeId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrilhaDoFinanceiro_Momento",
                schema: "cdml",
                table: "TrilhaDoFinanceiro",
                column: "Momento");

            // Escrito à mão: a trilha de acesso só acrescenta (nem UPDATE nem DELETE), garantido no banco.
            migrationBuilder.Sql(TrilhaSoAcrescenta.Criar);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(TrilhaSoAcrescenta.Remover);

            migrationBuilder.DropTable(
                name: "acesso_codigos_de_recuperacao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "acesso_pedidos_de_redefinicao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "acesso_permissoes_conhecidas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "acesso_trilha",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Anexos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_envio_item",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_envio_tentativa",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_etapa",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_pausa",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_recusa_de_contato",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_trilha",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ConfiguracaoDoFinanceiro",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "FechamentosDeMes",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "FeriadosLocais",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "FormasDePagamento",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "LinhasDoExtrato",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Recibos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RecorrenciasRateio",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "RegrasDeConciliacao",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "SessoesDeCaixa",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "TitulosRateio",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "TrilhaDoFinanceiro",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "acesso_usuarios",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_envio",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "cobranca_regua",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ExtratosImportados",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Movimentos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Recorrencias",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "CentrosDeCusto",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "acesso_perfis",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "ContasFinanceiras",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Parcelas",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Titulos",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Categorias",
                schema: "cdml");

            migrationBuilder.DropTable(
                name: "Contrapartes",
                schema: "cdml");
        }
    }
}
