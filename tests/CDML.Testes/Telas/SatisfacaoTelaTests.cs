using Bunit;
using CDML.Aplicacao.Analise.Satisfacao;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Dominio.Recursos;
using CDML.Web.Moldura;
using CDML.Web.Telas.Analise;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, a visão Satisfação (bUnit, dados fictícios entregues por um serviço de teste): o NPS com a conta à vista, por mês e por
/// profissional, os termos, os comentários com o de nota baixa primeiro e "Abrir ficha", o vazio e a falha; e a porta: a visão
/// é uma aba de "Números e relatórios" que só abre para quem tem Satisfacao.Ver.
/// </summary>
public class SatisfacaoTelaTests : ContextoDasTelas
{
    private static readonly Guid Detrator = Guid.NewGuid();
    private static readonly Guid Promotora = Guid.NewGuid();
    private static readonly Guid Dra = Guid.NewGuid();

    private sealed class ServicoDeTeste : IServicoDaSatisfacao
    {
        public Resultado<PainelDaSatisfacao>? Resposta { get; set; }

        public List<(DateOnly De, DateOnly Ate)> Pedidos { get; } = [];

        public Task<Resultado<PainelDaSatisfacao>> LerAsync(DateOnly de, DateOnly ate, CancellationToken ct = default)
        {
            Pedidos.Add((de, ate));
            return Task.FromResult(Resposta ?? Resultado.Ok(Painel(de, ate)));
        }
    }

    private sealed class Pessoa(Func<string, bool> pode) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa Fictícia";
        public bool Pode(string permissao) => pode(permissao);
    }

    private readonly ServicoDeTeste _servico = new();

    public SatisfacaoTelaTests() => Services.AddScoped<IServicoDaSatisfacao>(_ => _servico);

    private static PainelDaSatisfacao Painel(DateOnly de, DateOnly ate)
    {
        var conta = new ContaDoNps(6, 2, 2);
        var agora = new DateTimeOffset(2026, 11, 11, 15, 0, 0, TimeSpan.FromHours(-3));
        return new PainelDaSatisfacao(de, ate, conta, 1,
            [new NpsDoMes(2026, 10, new ContaDoNps(1, 1, 2)), new NpsDoMes(2026, 11, new ContaDoNps(5, 1, 0))],
            [new NpsDoProfissional(Dra, "Dra. Lívia Exemplo", conta)],
            [
                new ComentarioDoPaciente(Guid.NewGuid(), 2, "Esperei mais de uma hora.", new DateOnly(2026, 10, 20), "Dra. Lívia Exemplo", Detrator, "Carlos Fictício", agora),
                new ComentarioDoPaciente(Guid.NewGuid(), 10, "Recepção atenciosa.", new DateOnly(2026, 11, 10), "Dra. Lívia Exemplo", Promotora, "Ana Fictícia", agora),
            ],
            7, [new TermoCitado("espera", 3), new TermoCitado("recepcao", 2)]);
    }

    private IRenderedComponent<Satisfacao> Abrir(string marca = "[data-numero=nps]")
    {
        var t = RenderComponent<Satisfacao>();
        Esperar(t, () => t.FindAll(marca).Count > 0);
        return t;
    }

    [Fact]
    public void Mostra_o_nps_com_a_conta_visivel_por_mes_e_por_profissional()
    {
        var t = Abrir();

        t.Find("h1").TextContent.Should().Be("Satisfação");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("cada tela tem o seu \"?\"");
        _servico.Pedidos.Should().ContainSingle("abre nos últimos 90 dias").Which.Should().Be((new DateOnly(2026, 8, 14), new DateOnly(2026, 11, 12)));
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("NPS", "Promotores (9 e 10)", "Neutros (7 e 8)", "Detratores (0 a 6)");
        t.FindAll("[data-numero] [data-conta]").Select(n => n.TextContent).Should().Equal("+40", "6", "2", "2");
        t.Find("[data-numero=nps]").TextContent.Should().Contain("10 respostas");
        t.Find("[data-conta-do-nps]").TextContent.Should().StartWith("NPS = 60% de promotores (notas 9 e 10) − 20% de detratores (notas 0 a 6) = +40.")
            .And.Contain("2 de neutros").And.Contain("1 paciente escolheu \"Agora não\"");
        t.FindAll("[data-por-mes] tr[data-mes]").Select(l => (l.GetAttribute("data-mes"), l.QuerySelector("[data-rotulo=NPS]")!.TextContent))
            .Should().Equal(("2026-10", "−25"), ("2026-11", "+83"));
        var prof = t.Find("[data-por-profissional] tr[data-profissional]");
        prof.TextContent.Should().Contain("Dra. Lívia Exemplo");
        prof.QuerySelector("[data-rotulo=Respostas]")!.TextContent.Should().Be("10");
    }

    [Fact]
    public void O_comentario_de_nota_baixa_vem_primeiro_com_abrir_ficha_e_os_termos_tem_a_contagem()
    {
        var t = Abrir();

        var comentarios = t.FindAll("[data-comentario]");
        comentarios.Select(c => c.GetAttribute("data-nota-baixa")).Should().Equal("sim", "nao");
        comentarios[0].QuerySelector("[data-nota]")!.TextContent.Should().Be("Nota 2");
        comentarios[0].QuerySelector("[data-paciente]")!.TextContent.Should().Be("Carlos Fictício");
        comentarios[0].QuerySelector("[data-acao=ficha]")!.GetAttribute("href").Should().Be($"recepcao/pacientes?paciente={Detrator}");
        comentarios[0].QuerySelector("[data-acao=ficha]")!.TextContent.Trim().Should().Be("Abrir ficha");
        comentarios[1].QuerySelectorAll("[data-acao=ficha]").Should().BeEmpty("a ação é do comentário de nota baixa");
        t.FindAll("[data-termo]").Select(x => x.TextContent).Should().Equal("espera · 3", "recepcao · 2");
        t.Find("[data-quantos-comentarios]").TextContent.Should().StartWith("Mostrando 2 de 7");
    }

    [Fact]
    public void Trocar_o_periodo_rele_e_sem_nota_ou_com_falha_a_tela_diz_o_que_houve()
    {
        var t = Abrir();
        NaFila(t, () => t.FindAll("[role=tab]").First(a => a.TextContent.Contains("30 dias", StringComparison.Ordinal)).Click());
        Esperar(t, () => _servico.Pedidos.Count == 2);
        _servico.Pedidos[1].Should().Be((new DateOnly(2026, 10, 13), new DateOnly(2026, 11, 12)));

        _servico.Resposta = Resultado.Ok(new PainelDaSatisfacao(new DateOnly(2026, 8, 14), new DateOnly(2026, 11, 12), new ContaDoNps(0, 0, 0), 0, [], [], [], 0, []));
        var vazia = Abrir("[data-satisfacao-vazia]");
        vazia.Find("[data-satisfacao-vazia]").TextContent.Should().Contain("Nenhuma nota no período").And.Contain("até 7 dias depois da consulta");
        vazia.FindAll("[data-numero]").Should().BeEmpty("sem resposta, nenhum zero inventado");

        _servico.Resposta = Resultado.Falha<PainelDaSatisfacao>(ServicoDaSatisfacao.FraseSemPermissao, null, MotivoDaFalha.SemPermissao);
        var negada = RenderComponent<Satisfacao>();
        Esperar(negada, () => negada.Markup.Contains(ServicoDaSatisfacao.FraseSemPermissao, StringComparison.Ordinal));
        negada.FindAll("[data-comentario], [data-numero]").Should().BeEmpty("sem a permissão, nenhum dado chega à tela");
    }

    [Fact]
    public void A_visao_e_uma_aba_de_numeros_e_relatorios_e_so_abre_com_a_permissao_da_satisfacao()
    {
        PortasDaAnaliseEGestao.NumerosERelatorios.Visoes.Select(v => (v.Id, v.Endereco)).Should().Contain(("satisfacao", "satisfacao"));
        MenuDoSistema.Grupos.SelectMany(g => g.Itens).Select(i => i.Href).Should().NotContain("satisfacao", "nada novo solto no menu: a visão mora na porta");
        PermissaoDasTelas.PodeAbrir(new Pessoa(p => p == PermissoesDaSatisfacao.Ver), "satisfacao").Should().BeTrue();
        PermissaoDasTelas.PodeAbrir(new Pessoa(p => p != PermissoesDaSatisfacao.Ver), "satisfacao").Should().BeFalse("o profissional, a recepção e o financeiro não abrem");
        RotasDosRecursos.ChaveDa("satisfacao").Should().Be(RecursosDoPortalDepois.Satisfacao, "desligada em Configuração › Recursos, a rota some");
        RotasDosRecursos.ChaveDa("portal/depois/" + Guid.NewGuid()).Should().Be(RecursosDoPortalDepois.DepoisDaConsulta);
        CatalogoDeRecursos.CadeiaDe(RecursosDoPortalDepois.ComoFoiAConsulta).Should().Equal(RecursosDoPortalDepois.ComoFoiAConsulta, RecursosDoPortalDepois.DepoisDaConsulta, CatalogoDeRecursos.PortalDoPaciente);
        CatalogoDeRecursos.Todos.Where(r => r.Chave is RecursosDoPortalDepois.DepoisDaConsulta or RecursosDoPortalDepois.ComoFoiAConsulta or RecursosDoPortalDepois.Satisfacao)
            .Should().HaveCount(3).And.OnlyContain(r => r.LigadoPorPadrao && r.NovoDesde == "v111");
    }

    [Fact]
    public void Na_previa_a_visao_abre_sobre_o_servico_de_verdade()
    {
        using var previa = new ContextoDasTelas();
        var t = previa.RenderComponent<Satisfacao>();
        Esperar(t, () => t.FindAll("[data-numero=nps], [data-satisfacao-vazia]").Count > 0);
        t.Markup.Should().NotContain("não foi lida");
    }
}
