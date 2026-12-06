using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Função de aptidão: migração de banco só acrescenta (CLAUDE.md, DX 6), conferida nos ARQUIVOS das migrações já geradas.
/// Complementa o <see cref="CDML.Testes.Fundacao.MigracaoTests"/>, que confere a mudança do modelo AINDA sem migração (o PR de
/// frente). Este pega o que entra pela integração: o <c>Up</c> de uma migração não remove nem renomeia tabela ou coluna, não
/// muda coluna existente e não faz o mesmo por SQL escrito à mão. Remover ou renomear coluna em uso pede plano e aviso:
/// entra na <see cref="Excecoes"/> com o motivo, na mesma revisão que aprovou o plano.
/// </summary>
public partial class MigracoesSoAcrescentamTests
{
    /// <summary>Migração (nome do arquivo) com operação que não acrescenta, e o motivo de ter entrado. Histórico: não cresce sem plano.</summary>
    private static readonly Dictionary<string, string> Excecoes = new(StringComparer.Ordinal)
    {
        ["20261120133504_Etapa18DocumentoSemAtendimento.cs"] =
            "AlterColumn só afrouxa: AtendimentoId de receita, pedido de exame, documento e atestado passa a opcional (documento sem atendimento). Nenhum dado se perde.",
        ["20261203185807_Etapa46AcrescentarProcedimento.cs"] =
            "AlterColumn só afrouxa: AtendimentoId do procedimento passa a opcional (procedimento acrescentado na recepção). Nenhum dado se perde.",
    };

    [GeneratedRegex(@"migrationBuilder\s*\.\s*(DropTable|DropColumn|RenameColumn|RenameTable|AlterColumn|DropSchema)\b")]
    private static partial Regex OperacaoQueNaoAcrescenta();

    [GeneratedRegex(@"\bDROP\s+(TABLE|COLUMN|SCHEMA)\b|\bRENAME\s+(TO|COLUMN)\b|\bALTER\s+COLUMN\b|\bTRUNCATE\b", RegexOptions.IgnoreCase)]
    private static partial Regex SqlQueNaoAcrescenta();

    [Fact]
    public void O_up_de_cada_migracao_so_acrescenta()
    {
        var pasta = Path.Combine(FontesDoRepositorio.Raiz(), "src", "CDML.Infraestrutura", "Persistencia", "Migracoes");
        var migracoes = Directory.EnumerateFiles(pasta, "*.cs")
            .Where(f => !f.EndsWith(".Designer.cs", StringComparison.Ordinal) && !f.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
            .ToList();
        migracoes.Should().NotBeEmpty("a pasta das migrações existe");

        var achados = new List<string>();
        foreach (var arquivo in migracoes)
        {
            var nome = Path.GetFileName(arquivo);
            if (Excecoes.ContainsKey(nome)) continue;
            var up = Up(FontesDoRepositorio.SemComentarios(File.ReadAllText(arquivo)));
            achados.AddRange(OperacaoQueNaoAcrescenta().Matches(up).Select(m => $"{nome}: {m.Groups[1].Value}"));
            achados.AddRange(SqlQueNaoAcrescenta().Matches(up).Select(m => $"{nome}: SQL \"{m.Value}\""));
        }

        achados.Should().BeEmpty(
            "o Up de uma migração só acrescenta tabela, coluna, índice e chave (CLAUDE.md, DX 6). Para tirar ou renomear: acrescente " +
            "o novo, copie os dados, deixe o velho sem uso por uma versão e só depois remova, com plano escrito e aviso ao dono; " +
            "aprovado o plano, a migração entra em MigracoesSoAcrescentamTests.Excecoes com o motivo");
    }

    [Fact]
    public void As_excecoes_existem_e_ainda_precisam_estar_na_lista()
    {
        var pasta = Path.Combine(FontesDoRepositorio.Raiz(), "src", "CDML.Infraestrutura", "Persistencia", "Migracoes");
        foreach (var (nome, _) in Excecoes)
        {
            var arquivo = Path.Combine(pasta, nome);
            File.Exists(arquivo).Should().BeTrue($"a exceção {nome} aponta para uma migração que existe");
            var up = Up(FontesDoRepositorio.SemComentarios(File.ReadAllText(arquivo)));
            OperacaoQueNaoAcrescenta().IsMatch(up).Should().BeTrue($"{nome} ainda tem a operação que a pôs na lista; se não tem, tire-a");
        }
    }

    [Fact]
    public void A_regra_olha_so_o_up()
    {
        const string migracao = """
            protected override void Up(MigrationBuilder migrationBuilder)
            {
                migrationBuilder.AddColumn<bool>(name: "Novo", table: "T");
            }

            protected override void Down(MigrationBuilder migrationBuilder)
            {
                migrationBuilder.DropColumn(name: "Novo", table: "T");
            }
            """;
        OperacaoQueNaoAcrescenta().IsMatch(Up(migracao)).Should().BeFalse("o Down desfaz, e desfazer remove");
        OperacaoQueNaoAcrescenta().IsMatch(migracao).Should().BeTrue();
        SqlQueNaoAcrescenta().IsMatch("ALTER TABLE cdml.\"T\" DROP COLUMN \"X\"").Should().BeTrue();
        SqlQueNaoAcrescenta().IsMatch("UPDATE cdml.\"T\" SET \"X\" = 1").Should().BeFalse();
    }

    /// <summary>O corpo do Up: do "void Up(" até o "void Down(" (ou o fim, se não houver Down).</summary>
    private static string Up(string migracao)
    {
        var inicio = migracao.IndexOf("void Up(", StringComparison.Ordinal);
        inicio.Should().BeGreaterThanOrEqualTo(0, "toda migração tem Up");
        var fim = migracao.IndexOf("void Down(", inicio, StringComparison.Ordinal);
        return fim < 0 ? migracao[inicio..] : migracao[inicio..fim];
    }
}
