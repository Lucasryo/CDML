using System.Reflection;
using Bunit;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Moldura;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v118 (dono): a aba Consultório › Documentos › Documentos emitidos para a Recepção, com as permissões de partida de verdade. Ela
/// chega pelo menu, vê só a aba de abrir e imprimir (as de emitir somem), abre a folha e imprime; nunca edita, cancela nem emite.
/// Sem "ver e imprimir documentos emitidos", não vê a aba nem abre a rota (prova negativa).
/// </summary>
public class DocumentosEmitidosTelaTests : ContextoDasTelas
{
    private static readonly CatalogoDePermissoes Catalogo = new(CatalogoDePermissoes.AssembliesDoSistema()
        .Concat([typeof(PerfisDoSistema).Assembly, typeof(Perfil).Assembly, typeof(CDML.Web.RegistroDasTelas).Assembly]).Distinct());

    private static readonly Guid Laudo = new("6a1b2c3d-0000-4000-8000-000000000001");
    private static readonly Guid Controlada = new("6a1b2c3d-0000-4000-8000-000000000002");

    private sealed class Recepcionista(params string[] sem) : IUsuarioAtual
    {
        private readonly HashSet<string> _permissoes = PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, Catalogo)
            .Except(sem).ToHashSet(StringComparer.Ordinal);

        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Joana Recepção";
        public bool Pode(string permissao) => _permissoes.Contains(permissao);
    }

    /// <summary>Um laudo válido e uma receita de controle especial (que a recepção não imprime); o resto vai ao serviço da prévia.</summary>
    public class DoisEmitidos : DispatchProxy
    {
        internal IDocumentosNaTela? Real;
        internal List<Guid> Impressos = [];
        internal bool SemPapel, RegistroCai;

        private static readonly DateTimeOffset Em = new(2026, 11, 12, 9, 30, 0, TimeSpan.FromHours(-3));

        private static LinhaDeEmitido Linha(Guid id, TipoNaCentral tipo, string titulo, bool imprime) =>
            new(id, tipo, titulo, "2026/0042", Guid.NewGuid(), Guid.NewGuid(), "Lívia Exemplo Prado", "Dra. Ana Exemplo", null, Em, SituacaoNaCentral.Valido, imprime);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            return targetMethod.Name switch
            {
                nameof(IDocumentosNaTela.EmitidosAsync) => Task.FromResult(new EmitidosNaTela(new Pagina<LinhaDeEmitido>(
                    [Linha(Laudo, TipoNaCentral.Laudo, "Laudo de ultrassonografia", true), Linha(Controlada, TipoNaCentral.ReceitaDeControleEspecial, "Receita de controle especial", false)],
                    2, 1, 20), true, [new OpcaoDeLista(Guid.NewGuid(), "Dra. Ana Exemplo")])),
                nameof(IDocumentosNaTela.FolhaDoEmitidoAsync) => Task.FromResult<FolhaDoEmitido?>(new FolhaDoEmitido(Laudo, TipoNaCentral.Laudo, "Laudo de ultrassonografia",
                    "2026/0042", "K7Q2-9XPA", "Lívia Exemplo Prado", "Ultrassonografia de abdome total sem alterações.", "Dra. Ana Exemplo", Guid.NewGuid(), "CRM 112233/SP",
                    "Clínica geral", new DateOnly(2026, 11, 12), SituacaoNaCentral.Valido, !SemPapel, null)),
                nameof(IDocumentosNaTela.RegistrarImpressaoDoEmitidoAsync) => Registrar((Guid)args![0]!),
                _ => targetMethod.Invoke(Real, args),
            };
        }

        private Task<bool> Registrar(Guid id)
        {
            if (RegistroCai) throw new InvalidOperationException("banco fora (teste)");
            Impressos.Add(id);
            return Task.FromResult(true);
        }
    }

    private DoisEmitidos ComDoisEmitidos(IUsuarioAtual pessoa)
    {
        Services.AddScoped(_ => pessoa);
        var original = Services.Last(d => d.ServiceType == typeof(IDocumentosNaTela));
        var proxy = DispatchProxy.Create<IDocumentosNaTela, DoisEmitidos>();
        var c = (DoisEmitidos)(object)proxy;
        Services.Replace(ServiceDescriptor.Scoped<IDocumentosNaTela>(sp =>
        {
            c.Real ??= (IDocumentosNaTela)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!));
            return proxy;
        }));
        return c;
    }

    [Fact]
    public void A_recepcao_chega_pelo_menu_a_aba_ve_so_abrir_e_imprimir_e_imprime_a_folha()
    {
        var pessoa = new Recepcionista();
        var fake = ComDoisEmitidos(pessoa);
        pessoa.Pode(PermissoesDoConsultorio.VerEImprimirDocumentos).Should().BeTrue("a Recepção nasce com a permissão (perfil de partida)");

        // O menu: a porta Documentos leva direto à aba de documentos emitidos (a de emitir não abre para ela).
        var porta = MenuDoSistema.VisiveisPara(pessoa).Single(g => g.Titulo == "Consultório").Itens.Single(i => i.Rotulo == "Documentos");
        porta.Href.Should().Be("consultorio/documentos/emitidos");
        PermissaoDasTelas.PodeAbrir(pessoa, "consultorio/documentos").Should().BeFalse("a recepção não emite documento");
        PermissaoDasTelas.PodeAbrir(pessoa, $"consultorio/documentos/emitidos/{Laudo}").Should().BeTrue();

        var tela = RenderComponent<DocumentosEmitidos>();
        Esperar(tela, () => tela.FindAll("tr[data-emitido]").Count == 2);
        tela.FindAll("[role=tab], .abas a, .abas button").Select(a => a.TextContent.Trim()).Should().NotContain(t => t.StartsWith("Documentos", StringComparison.Ordinal) && t != "Documentos emitidos",
            "a aba de emitir some para a recepção");
        tela.Markup.Should().Contain("Documentos emitidos");
        tela.FindAll("td[data-sem-emissor]").Should().HaveCount(2, "sem quem emitiu, a célula leva a marca que o celular esconde (revisão do Design [C])");
        tela.FindAll("[data-acao=abrir-emitido]").Should().HaveCount(2);
        tela.FindAll("[data-acao=imprimir-emitido]").Should().ContainSingle("a receita de controle especial não sai pela recepção")
            .Which.GetAttribute("href").Should().Be($"consultorio/documentos/emitidos/{Laudo}?imprimir=1");
        tela.FindAll("[data-acao*=cancelar], [data-acao*=editar], [data-acao*=emitir-], [data-acao=novo-documento]").Should().BeEmpty("a recepção nunca edita, cancela nem emite pela aba");
        tela.Markup.Should().NotContain(">Cancelar<").And.NotContain(">Editar<");

        // Abrir: o pop-out grande com a folha A4 e o Imprimir no rodapé.
        tela.FindAll("[data-acao=abrir-emitido]")[0].Click();
        Esperar(tela, () => tela.FindAll("[data-folha-emitido]").Count == 1);
        tela.Find("[data-folha-emitido]").TextContent.Should().Contain("Ultrassonografia de abdome total sem alterações.").And.Contain("Dra. Ana Exemplo");
        tela.Find("[data-acao=imprimir-aberto]").GetAttribute("href").Should().Be($"consultorio/documentos/emitidos/{Laudo}?imprimir=1");

        // Imprimir: a página limpa registra a impressão (Quem leu o prontuário) antes de ir ao papel.
        JSInterop.SetupVoid("cdml.folha.imprimir");
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo($"consultorio/documentos/emitidos/{Laudo}?imprimir=1");
        var impressao = RenderComponent<ImpressaoDoEmitido>(p => p.Add(x => x.Id, Laudo));
        Esperar(impressao, () => fake.Impressos.Count == 1);
        fake.Impressos.Should().Equal(Laudo);
        impressao.FindAll("[data-documento-emitido]").Should().ContainSingle();
        impressao.FindAll("[data-acao*=cancelar], [data-acao*=editar]").Should().BeEmpty();
    }

    [Fact]
    public void Sem_a_permissao_a_recepcao_nao_ve_a_aba_nem_abre_a_rota()
    {
        var pessoa = new Recepcionista(PermissoesDoConsultorio.VerEImprimirDocumentos);
        ComDoisEmitidos(pessoa);

        PermissaoDasTelas.PodeAbrir(pessoa, "consultorio/documentos/emitidos").Should().BeFalse();
        PermissaoDasTelas.PodeAbrir(pessoa, $"consultorio/documentos/emitidos/{Laudo}").Should().BeFalse();
        typeof(DocumentosEmitidos).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao.Should().Contain(PermissoesDoConsultorio.VerEImprimirDocumentos);
        typeof(ImpressaoDoEmitido).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao
            .Should().Be(typeof(DocumentosEmitidos).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao, "a impressão abre para os mesmos da lista");

        var abas = RenderComponent<PortaComVisoes>(p => p.Add(x => x.Grupo, PortasDaClinica.Documentos).Add(x => x.Ativa, "conferir"));
        abas.Markup.Should().NotContain("Documentos emitidos");
        MenuDoSistema.VisiveisPara(pessoa).SelectMany(g => g.Itens).Should().NotContain(i => i.Href == "consultorio/documentos/emitidos");
    }

    /// <summary>Revisão da Qualidade (v118): se o registro da impressão falha, a tela diz o que fazer e não vai ao papel; o
    /// "?imprimir=1" sai do endereço, para o F5 não imprimir de novo.</summary>
    [Fact]
    public void Se_o_registro_da_impressao_falha_a_tela_avisa_e_nao_vai_ao_papel()
    {
        var fake = ComDoisEmitidos(new Recepcionista());
        fake.RegistroCai = true;
        JSInterop.SetupVoid("cdml.folha.imprimir");
        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo($"consultorio/documentos/emitidos/{Laudo}?imprimir=1");

        var impressao = RenderComponent<ImpressaoDoEmitido>(p => p.Add(x => x.Id, Laudo));
        Esperar(impressao, () => impressao.FindAll("[data-impressao-falhou]").Count == 1);
        impressao.Find("[data-impressao-falhou]").TextContent.Should().Contain("Não consegui registrar a impressão. Tente de novo");
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdml.folha.imprimir", "sem registro na trilha, nada vai ao papel");
        nav.Uri.Should().NotContain("imprimir=1", "o F5 depois não imprime de novo");

        // Tentar de novo com o banco de volta: o aviso some e a impressão sai.
        fake.RegistroCai = false;
        impressao.Find("[data-acao=imprimir]").Click();
        Esperar(impressao, () => fake.Impressos.Count == 1);
        impressao.FindAll("[data-impressao-falhou]").Should().BeEmpty();
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.folha.imprimir");
    }

    /// <summary>Revisão da Qualidade (v118): a folha que a pessoa não imprime nunca vai ao papel; o Ctrl+P sai só com a frase.</summary>
    [Fact]
    public void A_folha_que_nao_se_imprime_leva_a_marca_e_a_frase_do_papel()
    {
        var fake = ComDoisEmitidos(new Recepcionista());
        fake.SemPapel = true;

        var impressao = RenderComponent<ImpressaoDoEmitido>(p => p.Add(x => x.Id, Laudo));
        Esperar(impressao, () => impressao.FindAll("[data-documento-emitido]").Count == 1);
        impressao.FindAll("[data-acao=imprimir]").Should().BeEmpty();
        impressao.Find("[data-folha-sem-papel]").GetAttribute("data-folha-sem-papel").Should().Be("controle-especial");
        impressao.Find(".emitido-sem-papel__frase").TextContent.Should().Contain("impressa só por quem lê o prontuário");

        // Prova negativa: a folha que se imprime não leva nem a marca nem a frase.
        fake.SemPapel = false;
        var outra = RenderComponent<ImpressaoDoEmitido>(p => p.Add(x => x.Id, Laudo));
        Esperar(outra, () => outra.FindAll("[data-documento-emitido]").Count == 1);
        outra.FindAll("[data-folha-sem-papel]").Should().BeEmpty();
        outra.FindAll(".emitido-sem-papel__frase").Should().BeEmpty();
    }
}
