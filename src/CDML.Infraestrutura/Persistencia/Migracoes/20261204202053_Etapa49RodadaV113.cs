using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CDML.Infraestrutura.Persistencia.Migracoes
{
    /// <inheritdoc />
    public partial class Etapa49RodadaV113 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // v113, busca que perdoa erro de digitação: as duas extensões ficam no esquema padrão (public), porque a consulta chama
            // unaccent e word_similarity sem esquema. Servidor sem o pacote contrib, ou usuário sem direito de criar extensão,
            // NÃO derruba a publicação: fica o aviso, e o sistema segue com a busca de sempre até a extensão existir.
            migrationBuilder.Sql("""
                DO $cdml$
                BEGIN
                    BEGIN
                        CREATE EXTENSION IF NOT EXISTS unaccent WITH SCHEMA public;
                    EXCEPTION WHEN OTHERS THEN
                        RAISE NOTICE 'CDML: extensao unaccent nao criada (%). A busca parecida fica desligada.', SQLERRM;
                    END;
                    BEGIN
                        CREATE EXTENSION IF NOT EXISTS pg_trgm WITH SCHEMA public;
                    EXCEPTION WHEN OTHERS THEN
                        RAISE NOTICE 'CDML: extensao pg_trgm nao criada (%). A busca parecida fica desligada.', SQLERRM;
                    END;
                END
                $cdml$;
                """);

            migrationBuilder.CreateTable(
                name: "ErrosDoSistema",
                schema: "cdml",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Assinatura = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Tipo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Local = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Pilha = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Tela = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Versao = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Contagem = table.Column<long>(type: "bigint", nullable: false),
                    PrimeiraVez = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UltimaVez = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvidoEm = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvidoPor = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Reaberturas = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ErrosDoSistema", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ErrosDoSistema_Assinatura",
                schema: "cdml",
                table: "ErrosDoSistema",
                column: "Assinatura",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ErrosDoSistema_UltimaVez",
                schema: "cdml",
                table: "ErrosDoSistema",
                column: "UltimaVez");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ErrosDoSistema",
                schema: "cdml");
        }
    }
}
