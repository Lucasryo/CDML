using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace CDML.Testes.Arquitetura;

/// <summary>
/// Função de aptidão: as camadas (CLAUDE.md, "Tecnologia"; DX 1). O domínio não conhece banco nem tela; a aplicação fala com o
/// mundo de fora só pelas portas (<c>CDML.Aplicacao/Portas</c>); infraestrutura e integrações não conhecem a tela; só a Web
/// junta tudo. Conferido em dois lugares: no .csproj (a referência que alguém escreveu) e no assembly compilado (o que o código
/// de fato usa, inclusive o que chegou por pacote).
/// </summary>
public partial class CamadasTests
{
    /// <summary>
    /// O desenho das referências entre os projetos da solução. Mudar esta tabela é mudar a arquitetura: pede decisão em
    /// docs/decisoes e a atualização de docs/arquitetura/README.md no mesmo PR.
    /// </summary>
    private static readonly Dictionary<string, string[]> ReferenciasPermitidas = new(StringComparer.Ordinal)
    {
        ["CDML.Dominio"] = [],
        ["CDML.Aplicacao"] = ["CDML.Dominio"],
        ["CDML.Infraestrutura"] = ["CDML.Aplicacao"],
        ["CDML.Integracoes"] = ["CDML.Aplicacao"],
        ["CDML.Web"] = ["CDML.Infraestrutura", "CDML.Integracoes"],
    };

    [GeneratedRegex(@"<ProjectReference\s+Include=""[^""]*?([^\\/""]+)\.csproj""", RegexOptions.IgnoreCase)]
    private static partial Regex ReferenciaDeProjeto();

    [Theory]
    [InlineData("CDML.Dominio")]
    [InlineData("CDML.Aplicacao")]
    [InlineData("CDML.Infraestrutura")]
    [InlineData("CDML.Integracoes")]
    [InlineData("CDML.Web")]
    public void Cada_projeto_referencia_so_a_camada_de_baixo(string projeto)
    {
        var csproj = File.ReadAllText(Path.Combine(FontesDoRepositorio.Raiz(), "src", projeto, projeto + ".csproj"));
        var referencias = ReferenciaDeProjeto().Matches(csproj).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToList();

        referencias.Should().BeEquivalentTo(ReferenciasPermitidas[projeto],
            $"{projeto} só referencia {(ReferenciasPermitidas[projeto].Length == 0 ? "a plataforma" : string.Join(" e ", ReferenciasPermitidas[projeto]))}. " +
            "Precisa de algo de uma camada de cima? Crie uma porta (interface) em CDML.Aplicacao/Portas e implemente-a em " +
            "Infraestrutura ou Integracoes; a Web liga as duas no registro");
    }

    [Fact]
    public void O_dominio_nao_usa_banco_tela_injecao_nem_outro_projeto()
    {
        var usados = Nomes(typeof(CDML.Dominio.Financeiro.Titulo).Assembly);

        usados.Where(n => !(n.StartsWith("System", StringComparison.Ordinal) || n is "netstandard" or "mscorlib")).Should().BeEmpty(
            "CDML.Dominio são regras e entidades puras, testáveis sem banco (CLAUDE.md, Tecnologia): nada de EF Core, ASP.NET, " +
            "Microsoft.Extensions nem pacote de terceiro. A regra que precisa de banco ou de hora vai para a Aplicação, pela porta");
    }

    [Fact]
    public void A_aplicacao_nao_usa_ef_core_aspnet_nem_as_camadas_de_cima()
    {
        var usados = Nomes(typeof(CDML.Aplicacao.Portas.IRelogio).Assembly);

        usados.Where(Proibido).Should().BeEmpty(
            "CDML.Aplicacao fala com o banco pela porta (IDadosDoFinanceiro, IQueryable de System.Linq) e com o mundo de fora pelas " +
            "interfaces de Portas/ (docs/decisoes/financeiro-camadas-e-acesso-a-dados.md). EF Core, Npgsql e ASP.NET ficam na " +
            "Infraestrutura e na Web");

        static bool Proibido(string nome) =>
            nome is "CDML.Infraestrutura" or "CDML.Integracoes" or "CDML.Web"
            || nome.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || nome.StartsWith("Npgsql", StringComparison.Ordinal)
            || nome.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal);
    }

    [Fact]
    public void Infraestrutura_e_integracoes_nao_conhecem_a_tela_nem_uma_a_outra()
    {
        Nomes(typeof(CDML.Infraestrutura.RegistroDaInfraestrutura).Assembly).Should().NotContain(["CDML.Web", "CDML.Integracoes"],
            "a Infraestrutura (banco, relógio, identidade, tarefas) não chama tela nem adaptador externo; quem junta é a Web");
        Nomes(typeof(CDML.Integracoes.RegistroDasIntegracoes).Assembly).Should().NotContain(["CDML.Web", "CDML.Infraestrutura"],
            "as Integrações (extrato, PIX, CNPJ, e-mail, WhatsApp, TISS, DICOM) implementam portas da Aplicação; não leem o banco direto");
    }

    private static List<string> Nomes(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();
}
