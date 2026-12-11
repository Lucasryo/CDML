using System.Text.RegularExpressions;
using Bunit;
using CDML.Web.Design;
using CDML.Web.Estaticos;
using CDML.Web.Moldura;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace CDML.Testes.Telas;

/// <summary>
/// v98 (plano "páginas grandes", item 17): o manual vivo. Ele não envelhece porque os testes o prendem ao código: todo token de
/// cor tem família, todo par de texto passa no AA nos dois temas, todo componente do Design está no manual ou na lista "nas
/// telas", e as palavras são as mesmas da regra do conferir-padroes. Cada regra tem a sua prova negativa.
/// </summary>
public class ManualVisualTests : ContextoDasTelas
{
    private static readonly string Raiz = RaizDoRepositorio();
    private static string Tokens => File.ReadAllText(Path.Combine(Raiz, "src", "CDML.Web", "wwwroot", "css", "tokens.css"));

    [Fact]
    public void Todo_token_de_cor_tem_familia_no_manual()
    {
        var cores = ManualVivo.LerCores(Tokens);
        cores.Should().HaveCountGreaterThan(40);
        cores.Where(c => ManualVivo.GrupoDe(c.Nome) is null).Select(c => c.Nome).Should().BeEmpty("cor nova entra numa família do manual");
        ManualVivo.GrupoDe("--cor-roxo-novo").Should().BeNull("prova negativa: token sem família é achado");
        ManualVivo.GrupoDe("--cor-acao-forte")!.Titulo.Should().Be("Ação");
        ManualVivo.GrupoDe("--cor-sobre-acao")!.Titulo.Should().Be("Ação", "o prefixo mais longo vence");
    }

    [Fact]
    public void Os_dois_temas_sao_lidos_com_var_resolvido()
    {
        var cores = ManualVivo.LerCores(Tokens).ToDictionary(c => c.Nome);
        cores["--cor-acao"].Claro.Should().Be("#017CA7");
        cores["--cor-fundo"].Escuro.Should().NotBe(cores["--cor-fundo"].Claro, "o bloco do escuro só vale no escuro");
        cores["--cor-logo"].Claro.Should().Be(cores["--cor-marca"].Claro, "var(--cor-marca) resolvido");
    }

    [Fact]
    public void Todo_par_de_texto_passa_no_AA_nos_dois_temas()
    {
        var medidos = ManualVivo.Medir(ManualVivo.LerCores(Tokens));
        medidos.Should().OnlyContain(m => m.Claro != null && m.Escuro != null, "todo par do manual é hex nos dois temas");
        medidos.Where(m => !m.Passa).Select(m => $"{m.Par.Onde}: {m.Claro:0.00}/{m.Escuro:0.00}").Should().BeEmpty();

        ManualVivo.Contraste("#777777", "#888888").Should().BeLessThan(3, "prova negativa: cinza sobre cinza reprova");
        ManualVivo.Contraste("#000", "#FFFFFF").Should().BeApproximately(21, 0.01);
        ManualVivo.Contraste("rgb(0 0 0 / 0.6)", "#FFFFFF").Should().BeNull("o que não é hex não vira número inventado");
        var plantado = ManualVivo.Medir([new("--cor-texto", "#BBBBBB", "#BBBBBB"), new("--cor-fundo", "#FFFFFF", "#FFFFFF")]);
        plantado.First(m => m.Par.Frente == "--cor-texto" && m.Par.Fundo == "--cor-fundo").Passa.Should().BeFalse("prova negativa: texto claro na tela branca");
    }

    [Fact]
    public void Todo_componente_do_Design_esta_no_manual_ou_nas_telas()
    {
        var pasta = Path.Combine(Raiz, "src", "CDML.Web", "Design");
        // As subpastas do Design (Escrita, Pix…) contam também: o componente que mudou de pasta segue no manual (v119).
        var componentes = Directory.GetFiles(pasta, "*.razor", SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension).ToHashSet();
        var documentados = ManualVivo.Mostrados.Concat(ManualVivo.NasTelas.Keys).ToList();
        documentados.Should().OnlyHaveUniqueItems("um componente fica num lugar só");
        componentes.Except(documentados).Should().BeEmpty("componente novo entra no manual (Mostrados) ou em NasTelas, com o porquê");
        documentados.Except(componentes!).Should().BeEmpty("componente que saiu, sai do manual também");

        var tela = File.ReadAllText(Path.Combine(Raiz, "src", "CDML.Web", "Telas", "Configuracao", "ManualVisual.razor"));
        ManualVivo.Mostrados.Where(n => !Regex.IsMatch(tela, "<" + n + @"[\s/>]")).Should().BeEmpty("cada componente mostrado é desenhado de verdade na tela");
        Regex.IsMatch(tela, @"<ComponenteQueNaoExiste[\s/>]").Should().BeFalse("prova negativa: a busca não acha o que não está lá");
    }

    [Fact]
    public void As_palavras_sao_as_mesmas_da_regra_do_conferir_padroes()
    {
        var py = File.ReadAllText(Path.Combine(Raiz, "tools", "conferir-padroes.py"));
        var inicio = py.IndexOf("PALAVRAS = [", StringComparison.Ordinal);
        var fim = py.IndexOf("\n]\n", inicio, StringComparison.Ordinal);
        var daRegra = Regex.Matches(py[inicio..fim], "\"((?:[^\"\\\\]|\\\\.)*→(?:[^\"\\\\]|\\\\.)*)\"\\)")
            .Select(m => m.Groups[1].Value.Replace("\\\"", "\"", StringComparison.Ordinal)).ToList();
        daRegra.Should().NotBeEmpty();
        ManualVivo.Palavras.Should().Equal(daRegra, "uma regra, um lugar: o manual mostra a lista do conferir-padroes");
    }

    [Fact]
    public void A_tela_desenha_cores_contraste_componentes_icones_e_palavras()
    {
        Services.AddSingleton(new ArquivosComVersao(new PhysicalFileProvider(Path.Combine(Raiz, "src", "CDML.Web", "wwwroot"))));
        var t = RenderComponent<ManualVisual>();
        Esperar(t, () => t.FindAll("[data-token]").Count > 40);

        t.FindAll("[data-manual-grupo]").Should().HaveCount(ManualVivo.Grupos.Count);
        t.FindAll("[data-par]").Should().HaveCount(ManualVivo.Pares.Count);
        t.FindAll("[data-par] .selo--erro").Should().BeEmpty("nenhum par abaixo do AA");
        t.FindAll("[data-icone]").Should().HaveCount(Icones.Desenhos.Count);
        t.FindAll("[data-palavra]").Should().HaveCount(ManualVivo.Palavras.Count);
        t.FindAll("[data-parte-quebrada]").Should().BeEmpty("nenhuma peça do manual quebrou");
        t.Find("[data-token='--cor-acao'] .manual__amostra").GetAttribute("style").Should().Be("--amostra: var(--cor-acao)", "a cor chega como dado; o estilo mora no manual.css");
    }

    [Fact]
    public void Sem_o_wwwroot_as_cores_vem_da_copia_embutida_e_nunca_da_falha()
    {
        Services.AddSingleton(new ArquivosComVersao(new NullFileProvider()));
        var t = RenderComponent<ManualVisual>();
        Esperar(t, () => t.FindAll("[data-token]").Count > 40);
        t.FindAll("[data-estado=falha]").Should().BeEmpty();
        ManualVivo.TokensEmbutidos().Should().Be(Tokens, "a cópia embutida é o próprio tokens.css do build");
    }

    [Fact]
    public void O_manual_abre_pelo_O_que_a_clinica_usa_e_nao_aumenta_o_menu()
    {
        MenuDoSistema.Do("configuracao/manual")!.Href.Should().Be("configuracao/recursos", "o manual acende o item da Configuração, sem item novo");
        MenuDoSistema.Todos.Should().NotContain(i => i.Href == "configuracao/manual", "o menu fica com os 30 itens do dono (v88/v93)");
        File.ReadAllText(Path.Combine(Raiz, "src", "CDML.Web", "Telas", "Configuracao", "Recursos.razor"))
            .Should().Contain("Href=\"configuracao/manual\"", "a porta do manual é a tela de recursos, do mesmo Master");
    }

    private static string RaizDoRepositorio()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CDML.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("CDML.sln não encontrado");
    }
}
