using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v114, segunda parte (dono, 05/12/2026, com a cliente): a clínica atende quase tudo por uma assistência sem ANS (particular por
/// outra tabela) e as telas nasciam em "Particular" com a escolha escondida: o valor saía errado. "Vai por" fica sempre aberto e em
/// destaque (até quatro opções, botões lado a lado), o valor muda na hora da escolha, a forma nova é gravada antes de receber, a
/// última forma do paciente vem sugerida e o botão principal travado diz por quê e leva ao que falta (o PIX conferido mora junto do
/// botão). Sobre a prévia (quinta, 12/11/2026, 10h; o sem ANS é o "Cartão Fictício Mais": consulta a R$ 173, contra R$ 350).
/// Prova negativa: na main ff6743ec estes fatos caem (o campo atrás de "É por convênio?", o valor antigo no resumo e no receber,
/// a marca do PIX fora do pé, o botão mudo).
/// </summary>
public class VaiPorTelaTests : ContextoDasTelas
{
    private const string Cartao = "Cartão Fictício Mais";

    private static readonly IReadOnlyList<ConvenioDaRecepcao> Poucos =
        [new(Guid.Parse("00000000-0000-0000-0000-00000000a001"), "Assistência Exemplo", EhOperadoraAns: false), new(Guid.Parse("00000000-0000-0000-0000-00000000a002"), "Convênio Fictício A")];

    /// <summary>O serviço de recursos com um recurso ligado a mais (o piloto), o resto como o catálogo diz.</summary>
    private sealed class ComLigado(string chave) : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string c, CancellationToken ct = default) => Task.FromResult(c == chave || CatalogoDeRecursos.Achar(c)?.LigadoPorPadrao != false);
        public Task<bool> EstaLigadoParaAsync(string c, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(c, ct);
        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(CatalogoDeRecursos.Todos.Where(d => !d.LigadoPorPadrao && d.Chave != chave).Select(d => d.Chave).ToHashSet());
    }

    private IRenderedComponent<RecepcaoDoDia> Recepcao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    /// <summary>Um particular a caminho, a receber pela tabela do particular (sem pacote).</summary>
    private static IElement ParticularACaminho(IRenderedFragment t) =>
        t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=chegada]") is not null && l.TextContent.Contains("Particular", StringComparison.Ordinal)
            && l.QuerySelector("[data-pagamento]")?.GetAttribute("data-pagamento")?.StartsWith("A receber R$", StringComparison.Ordinal) == true);

    [Fact]
    public void Ate_quatro_opcoes_o_vai_por_sao_botoes_lado_a_lado_e_com_mais_e_a_lista_com_busca()
    {
        string? escolhido = null;
        var poucas = RenderComponent<CampoVaiPor>(p => p.Add(x => x.Id, "vp").Add(x => x.Convenios, Poucos).Add(x => x.Valor, "particular")
            .Add(x => x.ValorChanged, EventCallback.Factory.Create<string?>(this, v => escolhido = v)));
        poucas.Find("[data-vai-por]").GetAttribute("data-vai-por").Should().Be("lado-a-lado");
        poucas.FindAll("[role=radio]").Select(b => b.TextContent.Trim()).Should().Equal("Particular", "Assistência Exemplo", "Convênio Fictício A");
        poucas.Find("[role=radio][aria-checked=true]").TextContent.Trim().Should().Be("Particular");
        poucas.Markup.Should().Contain(VaiPorNaTela.Rotulo);
        poucas.FindAll("[role=radio]")[1].Click();
        escolhido.Should().Be(Poucos[0].ConvenioId.ToString());

        var muitos = Poucos.Concat(Enumerable.Range(3, 3).Select(n => new ConvenioDaRecepcao(Guid.NewGuid(), $"Convênio Fictício {n}"))).ToList();
        var muitas = RenderComponent<CampoVaiPor>(p => p.Add(x => x.Id, "vp2").Add(x => x.Convenios, muitos).Add(x => x.Valor, "particular"));
        muitas.FindAll("[role=radio]").Should().BeEmpty("com mais de quatro opções, o campo abre a lista com busca");
        muitas.Find("#vp2").GetAttribute("data-valor").Should().Be("particular");

        RenderComponent<CampoVaiPor>(p => p.Add(x => x.Id, "vp3").Add(x => x.Valor, "particular")).Markup.Trim().Should().BeEmpty("sem convênio nem assistência não há o que escolher");
    }

    [Fact]
    public async Task Quem_veio_por_um_convenio_da_ultima_vez_ja_vem_com_ele_sugerido_e_a_pessoa_pode_trocar()
    {
        var pacientes = Services.GetRequiredService<IPacientesNaTela>();
        var convenios = await pacientes.ConveniosAsync();
        var fila = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje)).Itens;
        (Guid Paciente, Guid Convenio)? achado = null;
        foreach (var a in fila)
        {
            if (await pacientes.ConvenioDaUltimaVezAsync(a.PacienteId) is { } c && convenios.Any(x => x.ConvenioId == c)) { achado = (a.PacienteId, c); break; }
        }

        achado.Should().NotBeNull("a prévia tem paciente de hoje que já veio por convênio");
        string? valor = "particular";
        var t = RenderComponent<CampoVaiPor>(p => p.Add(x => x.Id, "vp").Add(x => x.Convenios, convenios).Add(x => x.Valor, valor).Add(x => x.PacienteId, achado!.Value.Paciente)
            .Add(x => x.Sugerir, true).Add(x => x.ValorChanged, EventCallback.Factory.Create<string?>(this, v => valor = v)));
        Esperar(t, () => valor == achado!.Value.Convenio.ToString());
        t.SetParametersAndRender(q => q.Add(x => x.Valor, valor));
        t.Markup.Should().Contain("da última vez", "a sugestão diz de onde veio (selo nos botões, frase na lista)");

        // Na chegada (Sugerir falso) o horário já tem a forma dele: a última vez só é dita, nada muda sozinho.
        string? naChegada = "particular";
        var c2 = RenderComponent<CampoVaiPor>(p => p.Add(x => x.Id, "vp2").Add(x => x.Convenios, convenios).Add(x => x.Valor, naChegada).Add(x => x.PacienteId, achado!.Value.Paciente)
            .Add(x => x.ValorChanged, EventCallback.Factory.Create<string?>(this, v => naChegada = v)));
        Esperar(c2, () => c2.Markup.Contains("Da última vez veio por", StringComparison.Ordinal));
        naChegada.Should().Be("particular");
    }

    [Fact]
    public void Na_chegada_o_vai_por_fica_aberto_o_valor_muda_na_hora_e_o_receber_ja_vem_pela_tabela_escolhida()
    {
        var t = Recepcao();
        var linha = ParticularACaminho(t);
        var antes = linha.QuerySelector("[data-pagamento]")!.GetAttribute("data-pagamento")!;
        NaFila(t, () => linha.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada] [data-chegada][data-chegada-lida]").Count == 1 && t.FindAll("#ch-convenio").Count == 1);
        t.FindAll("[data-acao=por-convenio]").Should().BeEmpty("o \"Vai por\" não fica mais atrás de um link");
        t.Find("#ch-convenio").GetAttribute("data-valor").Should().Be("particular");
        t.Find("[data-pagamento-da-chegada]").TextContent.Should().Contain(antes);

        EscolherNoChip(t, "ch-convenio", Cartao);
        Esperar(t, () => t.Find("[data-pagamento-da-chegada]").TextContent.Contains("173,00", StringComparison.Ordinal));
        t.Find("[data-pagamento-da-chegada]").TextContent.Should().Contain("A receber").And.Contain("173,00").And.NotContain("350,00", "o valor muda na hora, antes de gravar");
        t.Find("[data-fluxo-lado] [data-resumo-acao]").TextContent.Should().Contain(Cartao);
        t.Find("#ch-convenio-dica").TextContent.Should().Contain("para").And.Contain("173,00");

        NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-receber-no-fluxo] [data-acao=receber]").Count == 1);
        t.Find("[data-receber-no-fluxo] [data-acao=receber]").TextContent.Should().Contain("173,00", "a forma nova é gravada antes de receber: o recebimento lê a conta nova")
            .And.NotContain("350,00");
    }

    [Fact]
    public void No_detalhe_do_paciente_a_troca_e_gravada_antes_de_receber()
    {
        var t = Recepcao();
        var linha = ParticularACaminho(t);
        NaFila(t, () => linha.Click());
        Esperar(t, () => t.FindAll("[data-chegada][data-chegada-lida] #ch-convenio").Count == 1 && t.FindAll("[data-receber-na-chegada] [data-acao=receber]").Count == 1);
        EscolherNoChip(t, "ch-convenio", Cartao);
        Esperar(t, () => t.FindAll("[data-troca-de-forma]").Count == 1 && t.Find("[data-troca-de-forma]").TextContent.Contains("173,00", StringComparison.Ordinal));
        t.FindAll("[data-receber-na-chegada]").Should().BeEmpty("enquanto a troca não é gravada, o recebimento da conta antiga não aparece");
        t.Find("[data-acao=aplicar-forma]").TextContent.Should().StartWith("Trocar e receber").And.Contain("173,00");

        NaFila(t, () => t.Find("[data-acao=aplicar-forma]").Click());
        Esperar(t, () => t.FindAll("[data-receber-na-chegada] [data-acao=receber]").Count == 1 && t.Find("[data-receber-na-chegada] [data-acao=receber]").TextContent.Contains("173,00", StringComparison.Ordinal));
        t.FindAll("[data-troca-de-forma]").Should().BeEmpty();
        t.Find("#ch-convenio").TextContent.Should().Contain(Cartao);
    }

    [Fact]
    public async Task No_encaixe_o_vai_por_fica_aberto_e_o_valor_do_resumo_muda_na_escolha()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = Recepcao();
        NaFila(t, () => t.Find("[data-acao=encaixe]").Click());
        Esperar(t, () => t.FindAll("#ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => !t.Find("[data-fluxo=encaixe] [data-acao=fluxo-principal]").Travado());
        NaFila(t, () => t.Find("[data-fluxo=encaixe] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=encaixe][data-passo='2'] #en-convenio").Count == 1);

        IrPorParticular(t, "en-convenio");
        Esperar(t, () => t.Find("[data-vai-por-do-encaixe]").TextContent.Contains("Particular", StringComparison.Ordinal) && decimal.TryParse(t.Find("[data-preco-previsto]").GetAttribute("data-preco-previsto"), out _));
        var particular = t.Find("[data-preco-previsto]").GetAttribute("data-preco-previsto");

        EscolherNoChip(t, "en-convenio", Cartao);
        Esperar(t, () => t.Find("[data-vai-por-do-encaixe]").TextContent.Contains(Cartao, StringComparison.Ordinal) && t.Find("[data-preco-previsto]").GetAttribute("data-preco-previsto") is { } v && v != particular
            && decimal.TryParse(v, out _));
        t.Find("[data-preco-previsto]").TextContent.Should().Contain("R$").And.Contain(Cartao, "o rótulo do valor diz de que tabela ele vem");
    }

    [Fact]
    public async Task No_receber_o_pix_conferido_mora_junto_do_botao_e_o_botao_travado_leva_ate_ele()
    {
        var marta = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje)).Itens.Single(a => a.Paciente == "Marta Coelho Dias");
        var t = RenderComponent<ReceberNoBalcao>(p => p.Add(x => x.AgendamentoId, marta.AgendamentoId));
        Esperar(t, () => t.FindAll("[data-forma=pix]").Count == 1);
        NaFila(t, () => t.Find("[data-forma=pix]").Click());
        Esperar(t, () => t.FindAll("#rb-pix-conferido").Count == 1);

        var marca = t.Find("#rb-pix-conferido");
        marca.Closest("[data-extra=pix]").Should().BeNull("a marca saiu de perto do QR, onde ficava fora da vista");
        marca.Closest("[data-pix-conferido]")!.GetAttribute("data-falta").Should().Be("sim", "enquanto falta marcar, a caixa vem em atenção");
        var botao = t.Find("[data-acao=receber]");
        botao.Closest(".balcao-pe__pix").Should().NotBeNull("a marca e o botão moram juntos, num bloco só do pé");
        marca.Closest("[data-pix-conferido]")!.NextElementSibling!.GetAttribute("data-acao").Should().Be("receber", "a marca logo acima do botão");
        botao.HasAttribute("disabled").Should().BeFalse("o botão travado continua recebendo o clique e o foco");
        botao.GetAttribute("aria-disabled").Should().Be("true");
        botao.GetAttribute("data-leva-a").Should().Be(PixConferido.Seletor);
        t.Find("[data-falta-pix]").TextContent.Should().Contain("marque");

        NaFila(t, () => botao.Click());
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.levarAte" && (string?)i.Arguments[0] == PixConferido.Seletor, "o clique no botão travado leva à marca");
        t.FindAll("[data-estado=gravando]").Should().BeEmpty("travado, nada é gravado");

        NaFila(t, () => t.Find("#rb-pix-conferido").Change(true));
        Esperar(t, () => t.Find("[data-acao=receber]").GetAttribute("aria-disabled") is null);
        t.Find("[data-acao=receber]").Travado().Should().BeFalse();
        t.Find("[data-pix-conferido]").HasAttribute("data-falta").Should().BeFalse();
    }

    [Fact]
    public void O_botao_travado_com_leva_a_diz_o_motivo_em_atencao_e_nao_roda_a_acao()
    {
        var cliques = 0;
        var t = RenderComponent<Botao>(p => p.Add(x => x.Tipo, "principal").Add(x => x.Desabilitado, true).Add(x => x.Dica, "Escolha o horário.").Add(x => x.LevaA, "#fa-quando")
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, () => cliques++)).AddChildContent("Próximo"));
        var botao = t.Find("button");
        botao.HasAttribute("disabled").Should().BeFalse();
        botao.GetAttribute("aria-disabled").Should().Be("true");
        var motivo = t.Find("[data-motivo-do-botao]");
        motivo.ClassList.Should().Contain("botao__motivo--atencao");
        motivo.TextContent.Should().Contain("Escolha o horário.");
        motivo.QuerySelector("svg, .icone").Should().NotBeNull("atenção não é só cor: tem ícone");
        botao.GetAttribute("aria-describedby").Should().Be(motivo.Id);
        botao.Click();
        cliques.Should().Be(0);
        JSInterop.Invocations.Should().Contain(i => i.Identifier == "cdml.levarAte" && (string?)i.Arguments[0] == "#fa-quando");

        // Sem LevaA, o botão desligado segue como era (disabled, motivo em texto de apoio).
        var comum = RenderComponent<Botao>(p => p.Add(x => x.Desabilitado, true).Add(x => x.Dica, "Sem permissão.").AddChildContent("Salvar"));
        comum.Find("button").HasAttribute("disabled").Should().BeTrue();
        comum.Find("[data-motivo-do-botao]").ClassList.Should().NotContain("botao__motivo--atencao");
    }

    [Fact]
    public void O_piloto_escolher_por_onde_vai_nasce_desligado_e_ligado_o_campo_nasce_sem_nada_marcado()
    {
        CatalogoDeRecursos.Achar(RecursosDoDesign.EscolherPorOndeVai).Should().Match<DefinicaoDeRecurso>(x => !x.LigadoPorPadrao && x.NovoDesde == "v114" && x.Area == "Recepção");

        Services.AddScoped<IServicoDeRecursos>(_ => new ComLigado(RecursosDoDesign.EscolherPorOndeVai));
        string? valor = "particular";
        var semHistorico = Guid.NewGuid();   // paciente que nunca veio: sem sugestão
        var t = RenderComponent<CampoVaiPor>(p => p.Add(x => x.Id, "vp").Add(x => x.Convenios, Poucos).Add(x => x.Valor, valor).Add(x => x.PacienteId, semHistorico).Add(x => x.Sugerir, true)
            .Add(x => x.ValorChanged, EventCallback.Factory.Create<string?>(this, v => valor = v)));
        Esperar(t, () => valor is null);
        t.SetParametersAndRender(p => p.Add(x => x.Valor, valor).Add(x => x.Erro, VaiPorNaTela.FaltaEscolher));
        t.FindAll("[role=radio][aria-checked=true]").Should().BeEmpty("nada vem marcado: a recepção escolhe");
        t.Find("[data-erro-campo]").TextContent.Should().Contain("Escolha por onde vai");
    }
}
