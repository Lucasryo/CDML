using Bunit;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Contas a pagar e a receber, simples (dono, 27/11/2026; rodada v84, CONTRATO.md §2 e §3): as abas A vencer · Vencidas · Pagas
/// (Recebidas) com contagem e soma, pagar ou receber em 1 clique com Desfazer, a Nova conta enxuta e a importação de notas com
/// prévia. Sobre os dados da prévia: o teste não fixa nomes nem valores, só a forma.
/// </summary>
public class ContasSimplesTelaTests : ContextoDasTelas
{
    private static void Pronta(IRenderedFragment t) =>
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && (t.FindAll("tr[data-linha]").Count > 0 || t.FindAll("[data-contas-vazia], .falha").Count > 0));

    private IRenderedComponent<T> Abrir<T>(string endereco) where T : IComponent
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(endereco);
        var t = RenderComponent<T>();
        Pronta(t);
        return t;
    }

    [Theory]
    [InlineData("Energia Fictícia S.A. · fatura", "Energia Fictícia S.A.", "fatura")]
    [InlineData("Energia Fictícia S.A.", "Energia Fictícia S.A.", null)]
    [InlineData("Aluguel da sala 2", "Aluguel Fictício Imóveis", "Aluguel da sala 2")]
    [InlineData(null, "Quem", null)]
    public void A_linha_nao_repete_o_nome_na_descricao(string? descricao, string quem, string? esperado) =>
        ContasSimples.SemOQuem(descricao, quem).Should().Be(esperado);

    [Theory]
    [InlineData("8.99 Outras despesas", "Outras despesas")]
    [InlineData("1.01 Consultas", "Consultas")]
    [InlineData("Material de escritório", "Material de escritório")]
    [InlineData("—", null)]
    public void A_linha_mostra_a_categoria_sem_o_codigo_do_plano_de_contas(string categoria, string? esperado) =>
        ContasSimples.SemCodigo(categoria).Should().Be(esperado);

    private static CDML.Aplicacao.Financeiro.Contas.ContaNaLista Conta(int diasParaVencer, bool dePaciente) =>
        new(Guid.NewGuid(), Guid.NewGuid(), CDML.Dominio.Financeiro.NaturezaDoTitulo.Receber, "Quem Exemplo", "Conta fictícia", null, "Consultas", 1, 1,
            new DateOnly(2026, 11, 16).AddDays(diasParaVencer), diasParaVencer, 100m, 100m, null, null, false, null, null, null, null, false, dePaciente);

    /// <summary>v117: em Receber a primeira aba tem a conta de paciente de dias passados (que não vence): chama "Em aberto"; em Pagar segue "A vencer".</summary>
    [Fact]
    public void A_primeira_aba_de_Receber_chama_Em_aberto_e_a_de_Pagar_A_vencer()
    {
        Abrir<ContasAReceber>("receber").Find("#aba-AVencer").TextContent.Should().Contain("Em aberto");
        Abrir<ContasAPagar>("pagar").Find("#aba-AVencer").TextContent.Should().Contain("A vencer");
    }

    /// <summary>v122 (A7): em Receber a aba Vencidas diz que é só convênio e empresa e onde fica a conta do paciente; em Pagar, não.</summary>
    [Fact]
    public void Vencidas_de_Receber_diz_onde_fica_a_conta_do_paciente()
    {
        var receber = Abrir<ContasAReceber>("receber?aba=Vencidas");
        receber.Find("[data-regra-das-vencidas], [data-contas-vazia]").TextContent.Should().Contain("Em aberto").And.Contain("paciente");

        // Prova negativa: em Pagar não há paciente, a frase não aparece.
        var pagar = Abrir<ContasAPagar>("pagar?aba=Vencidas");
        pagar.FindAll("[data-regra-das-vencidas]").Should().BeEmpty();
        pagar.Markup.Should().NotContain(ContasSimples.RegraDasVencidas);
    }

    /// <summary>v117: com devolução no dia, o "Entrou" diz que já está sem o devolvido (por isso pode até ficar negativo).</summary>
    [Fact]
    public void Com_devolucao_no_dia_o_Entrou_diz_que_ja_esta_sem_o_devolvido()
    {
        var dia = new CDML.Aplicacao.Recepcao.DiaDasEntradasESaidas(new DateOnly(2026, 12, 7), -370m, 0m, -370m, [], [], [], false, null, 370m);
        CDML.Web.Telas.Recepcao.EntradasESaidas.ApoioDoEntrou(dia).Should().StartWith("já tirando ").And.Contain("370,00").And.Contain("devolvidos hoje");
        CDML.Web.Telas.Recepcao.EntradasESaidas.ApoioDoEntrou(dia with { Estornado = 0m }).Should().BeNull();
    }

    [Fact]
    public void Conta_de_paciente_em_aberto_diz_em_aberto_desde_e_nunca_atrasada_e_a_de_convenio_segue_atrasada()
    {
        ContasSimples.PrazoDe(Conta(-3, dePaciente: true)).Should().Be("Paciente · em aberto desde 13/11", "o paciente paga no ato: não existe conta de paciente atrasada; o rótulo diz por que está em A vencer (Chefe, D10)");
        ContasSimples.PrazoDe(Conta(-1, dePaciente: true)).Should().Be("Paciente · em aberto desde 15/11");
        ContasSimples.PrazoDe(Conta(-3, dePaciente: false)).Should().Be("atrasada há 3 dias", "convênio e fornecedor seguem como estavam");
        ContasSimples.PrazoDe(Conta(-1, dePaciente: false)).Should().Be("atrasada há 1 dia");
        ContasSimples.PrazoDe(Conta(0, dePaciente: true)).Should().Be("vence hoje");
        ContasSimples.PrazoDe(Conta(5, dePaciente: true)).Should().Be("em 5 dias");
    }

    [Fact]
    public void Pagar_tem_as_tres_abas_com_contagem_e_soma_e_Nova_conta_e_a_acao_principal()
    {
        var t = Abrir<ContasAPagar>("pagar");
        var abas = t.FindAll("[role=tab]").Select(a => a.TextContent).ToList();
        abas.Should().HaveCount(3);
        abas[0].Should().StartWith("A vencer");
        abas[1].Should().StartWith("Vencidas");
        abas[2].Should().StartWith("Pagas");
        t.FindAll("[role=tab] [data-aba-apoio]").Should().HaveCount(3, "cada aba traz a soma").And.OnlyContain(a => a.TextContent.Contains("R$", StringComparison.Ordinal));
        t.Find("[data-acao=lancar]").ClassList.Should().Contain("botao--principal", "uma ação principal por tela");
        t.FindAll("[data-acao=importar-notas]").Should().ContainSingle();
        t.FindAll("[data-acao=exportar-notas]").Should().ContainSingle();
    }

    [Fact]
    public void Receber_chama_a_terceira_aba_de_Recebidas_e_mantem_a_visao_por_convenio()
    {
        var t = Abrir<ContasAReceber>("receber");
        t.FindAll("[role=tab]").Select(a => a.TextContent).Should().Contain(x => x.StartsWith("Recebidas", StringComparison.Ordinal));
        t.FindAll("#aba-convenio").Should().ContainSingle("a visão Por convênio continua");
    }

    [Fact]
    public void No_celular_o_pagar_guarda_as_notas_atras_de_um_botao_e_a_lista_sobe()
    {
        // L11/D7 (v117, Chefe): a 390 o cabeçalho era alto e a primeira conta começava embaixo do botão flutuante.
        var t = Abrir<ContasAPagar>("pagar");
        var acoes = t.Find("[data-acoes-da-pagina]");
        var chave = acoes.QuerySelector("input[data-notas-celular]");
        chave.Should().NotBeNull("Exportar e Importar notas ficam atrás de um botão \"Notas\" no celular");
        acoes.QuerySelector($"label[for='{chave!.Id}']")!.TextContent.Should().Contain("Notas");
        acoes.QuerySelectorAll("[data-acao=exportar-notas], [data-acao=importar-notas]").Should().HaveCount(2, "os botões continuam um só cada, sem cópia para o celular");

        var css = CssDoCelular();
        css.Should().Contain("[data-acoes-da-pagina]:has(> .acoes-celular__chave:not(:checked)) > .botao:is([data-acao=exportar-notas], [data-acao=importar-notas]) { display: none; }")
           .And.Contain(".visoes-juntas { display: flex;")
           .And.Contain(".barra-filtros[data-barra-filtros=\"cs\"] .barra-filtros__conta { position: absolute;");
    }

    [Fact]
    public void No_celular_o_receber_mostra_Importar_notas_e_leva_Por_convenio_para_os_filtros()
    {
        // v123 (R3-9): o botão "Notas" se confundia com a pílula "Notas fiscais"; quatro camadas de abas antes da lista.
        var t = Abrir<ContasAReceber>("receber");
        var acoes = t.Find("[data-acoes-da-pagina]");
        acoes.QuerySelector("input[data-notas-celular]").Should().BeNull("sem o botão \"Notas\" no Contas a receber");
        acoes.QuerySelector("[data-acao=importar-notas]")!.TextContent.Trim().Should().Be("Importar notas");
        acoes.QuerySelectorAll("[data-acao=exportar-notas]").Should().ContainSingle();

        t.Find("[data-visoes-juntas]").GetAttribute("data-visao").Should().Be("titulos");
        var porConvenio = t.Find("[data-barra-filtros=cs] [data-so-no-celular] [data-acao=ver-por-convenio]");
        porConvenio.TextContent.Trim().Should().Be("Por convênio");
        NaFila(t, () => porConvenio.Click());
        Esperar(t, () => t.Find("[data-visoes-juntas]").GetAttribute("data-visao") == "convenio");
        t.FindAll("[data-barra-filtros=cs]").Should().BeEmpty("na visão Por convênio a lista de títulos sai");
        t.FindAll("#aba-titulos").Should().ContainSingle("as abas voltam para a pessoa voltar aos títulos");

        var css = CssDoCelular();
        css.Should().Contain(".visoes-juntas[data-visao=\"titulos\"] > .segmentado--abas { display: none; }")
           .And.Contain(".barra-filtros__linha:has(> .filtros-celular__chave:checked) > .barra-filtros__so-celular { display: inline-flex; }")
           .And.Contain(".barra-filtros__so-celular { display: none; }");
    }

    private static string CssDoCelular()
    {
        var raiz = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(raiz, "CDML.sln"))) raiz = Path.GetDirectoryName(raiz)!;
        return File.ReadAllText(Path.Combine(raiz, "src", "CDML.Web", "wwwroot", "css", "celular.css"));
    }

    [Fact]
    public void Pagar_confirma_a_data_de_hoje_tira_a_conta_de_A_vencer_e_oferece_Desfazer_que_a_devolve()
    {
        var t = Abrir<ContasAPagar>("pagar");
        var antes = t.FindAll("tr[data-linha]").Count;
        antes.Should().BeGreaterThan(0, "a prévia tem contas a vencer");
        var quem = t.FindAll("tr[data-linha]")[0].GetAttribute("data-conta");
        NaFila(t, () => t.FindAll("[data-acao=pagar-na-linha]")[0].Click());
        // v118 (M3): antes de gravar, a data do pagamento, com hoje já marcado.
        Esperar(t, () => t.FindAll("[data-confirmar-baixa] #cb-data").Count == 1);
        t.Find("#cb-data").GetAttribute("value").Should().Be(Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture), "hoje já vem marcado");
        t.FindAll("[data-pago-agora]").Should().BeEmpty("nada foi pago antes de confirmar");
        NaFila(t, () => t.Find("[data-acao=confirmar-pagamento]").Click());
        Esperar(t, () => t.FindAll("[data-pago-agora]").Count == 1);
        t.Find("[data-pago-agora]").TextContent.Should().Contain(quem!);
        t.FindAll("tr[data-linha]").Count.Should().Be(antes - 1);

        NaFila(t, () => t.Find("[data-acao=desfazer-pagamento]").Click());
        Esperar(t, () => t.FindAll("[data-pago-agora]").Count == 0);
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == antes);
    }

    [Fact]
    public void O_recibo_formal_abre_da_linha_recebida_e_do_aviso_logo_depois_de_receber()
    {
        var t = Abrir<ContasAReceber>("receber?aba=Pagas");
        Esperar(t, () => t.FindAll("tr[data-linha] [data-acao=recibo]").Count > 0);
        t.FindAll("tr[data-linha]").Should().OnlyContain(l => !l.TextContent.Contains("R$ 0,00"), "a conta recebida mostra o valor recebido, não o saldo zero");
        NaFila(t, () => t.FindAll("tr[data-linha] [data-acao=recibo]")[0].Click());
        Esperar(t, () => t.FindAll("[data-recibo-formal]").Count == 1);

        var r = Abrir<ContasAReceber>("receber");
        r.FindAll("tr[data-linha] [data-acao=recibo]").Should().BeEmpty("em aberto não há recibo de quitação na linha; o de cobrança com PIX fica no detalhe");
        NaFila(r, () => r.FindAll("[data-acao=pagar-na-linha]")[0].Click());
        // TOP5 item 5 (v117): o receber pergunta "Como pagou?" antes de gravar (a forma nunca é adivinhada).
        Esperar(r, () => r.FindAll("[data-formas-do-receber] [data-forma]").Count > 0);
        r.FindAll("[data-pago-agora]").Should().BeEmpty("nada foi recebido antes de escolher a forma");
        NaFila(r, () => r.FindAll("[data-formas-do-receber] [data-forma]")[0].Click());
        Esperar(r, () => r.FindAll("[data-pago-agora] [data-acao=recibo-do-recebido]").Count == 1);
        NaFila(r, () => r.Find("[data-acao=recibo-do-recebido]").Click());
        Esperar(r, () => r.FindAll("[data-recibo-formal]").Count == 1);
    }

    /// <summary>v118 (M4): parte do valor, e o desfazer do recebimento só com motivo.</summary>
    [Fact]
    public void Receber_uma_parte_deixa_o_resto_em_aberto_e_desfazer_pede_o_motivo()
    {
        var t = Abrir<ContasAReceber>("receber");
        var antes = t.FindAll("tr[data-linha]").Count;
        NaFila(t, () => t.FindAll("[data-acao=pagar-na-linha]")[0].Click());
        Esperar(t, () => t.FindAll("#cb-valor").Count == 1);
        t.Find("#cb-valor").GetAttribute("value").Should().NotBeNullOrEmpty("o saldo já vem preenchido");
        NaFila(t, () => t.Find("#cb-valor").Change("1,00"));
        NaFila(t, () => t.FindAll("[data-formas-do-receber] [data-forma]")[0].Click());
        Esperar(t, () => t.FindAll("[data-pago-agora]").Count == 1);
        t.Find("[data-pago-agora]").TextContent.Should().Contain("Faltam");
        t.FindAll("tr[data-linha]").Count.Should().Be(antes, "recebida só uma parte, a conta continua em aberto");

        NaFila(t, () => t.Find("[data-acao=desfazer-pagamento]").Click());
        Esperar(t, () => t.FindAll("#dr-motivo").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-desfazer]").Click());
        Esperar(t, () => t.Markup.Contains("Escreva por que"));
        NaFila(t, () => t.Find("#dr-motivo").Input("Cliquei na conta errada"));
        NaFila(t, () => t.Find("[data-acao=confirmar-desfazer]").Click());
        Esperar(t, () => t.FindAll("#dr-motivo").Count == 0 && t.FindAll("[data-pago-agora]").Count == 0);
    }

    /// <summary>v116: a prévia tem recebidas com devolução de parte. A linha segue sendo o recebimento: mostra o devolvido, abre o recibo e não oferece o Desfazer.</summary>
    [Fact]
    public async Task Recebida_com_devolucao_de_parte_mostra_o_devolvido_abre_o_recibo_e_nao_oferece_desfazer()
    {
        var contas = Services.GetRequiredService<CDML.Web.Contratos.IContasSimplesNaTela>();
        var devolvida = (await contas.ListarAsync(new CDML.Aplicacao.Financeiro.Contas.FiltroDasContas(CDML.Dominio.Financeiro.NaturezaDoTitulo.Receber, CDML.Aplicacao.Financeiro.Contas.AbaDasContas.Pagas)))
            .Linhas.Where(l => l.Devolvido > 0).ToList();
        devolvida.Should().NotBeEmpty("a prévia semeia recebidas com devolução de parte");
        var recibo = await Services.GetRequiredService<CDML.Web.Contratos.IReciboDaConta>().ReciboDoRecebimentoAsync(devolvida[0].MovimentoId!.Value);
        recibo.Should().NotBeNull("o movimento da linha é o do recebimento, não o da devolução");

        var t = Abrir<ContasAReceber>("receber?aba=Pagas");
        Esperar(t, () => t.FindAll("tr[data-linha] [data-devolvido]").Count > 0);
        var linha = t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-devolvido]") is not null);
        linha.TextContent.Should().Contain("devolvido");
        linha.QuerySelector("[data-acao=desfazer-na-linha]").Should().BeNull("depois da devolução o Desfazer não vale");
        NaFila(t, () => linha.QuerySelector("[data-acao=recibo]")!.Click());
        Esperar(t, () => t.FindAll("[data-recibo-formal]").Count == 1);
    }

    [Fact]
    public void Na_lista_de_contas_a_pagar_o_valor_fica_neutro_sem_sinal_nem_vermelho()
    {
        // v117 (QA de Design, teste de leigo): toda linha de contas a pagar é saída; "−" e vermelho em todas eram alarme em tudo.
        var t = Abrir<ContasAPagar>("pagar");
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        var valores = t.FindAll("tr[data-linha] [data-valor]");
        valores.Should().NotBeEmpty().And.OnlyContain(v => !v.ClassList.Contains("valor--saida") && !v.TextContent.Contains('−'));
    }

    [Fact]
    public void O_prazo_vem_escrito_na_linha_e_nao_so_na_cor()
    {
        var t = Abrir<ContasAPagar>("pagar?aba=Vencidas");
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("tr[data-linha]").Should().OnlyContain(l => l.TextContent.Contains("atrasada há", StringComparison.Ordinal));
    }

    [Fact]
    public void Nova_conta_sem_quem_marca_o_campo_e_nada_e_lancado()
    {
        var t = Abrir<ContasAPagar>("pagar");
        NaFila(t, () => t.Find("[data-acao=lancar]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=nova-conta]").Count == 1);
        t.Find("[data-flutuante=nova-conta]").ClassList.Should().Contain("modal--detalhe", "formulário em pop-out grande");
        Esperar(t, () => t.FindAll("#nc-quem").Count == 1);
        t.FindAll("[data-mais-detalhes] #nc-desc").Should().ContainSingle("descrição, documento e competência ficam em Mais detalhes");
        NaFila(t, () => t.Find("[data-acao=confirmar-nova-conta]").Click());
        Esperar(t, () => t.Markup.Contains("Escolha quem recebe", StringComparison.Ordinal));
        t.FindAll("[data-flutuante=nova-conta]").Should().ContainSingle("a janela fica aberta para corrigir");
    }

    [Fact]
    public void Importar_notas_mostra_a_previa_com_o_que_entra_e_o_que_fica_de_fora_antes_de_gravar()
    {
        var t = Abrir<ContasAPagar>("pagar");
        NaFila(t, () => t.Find("[data-acao=importar-notas]").Click());
        Esperar(t, () => t.FindAll("[data-soltar-notas]").Count == 1);
        var entrada = t.FindComponent<InputFile>();
        NaFila(t, () => entrada.UploadFiles(InputFileContent.CreateFromText("<nfeProc/>", "nota.xml")));
        Esperar(t, () => t.FindAll("[data-previa-notas] li").Count > 0);
        t.FindAll("[data-previa-notas] [data-motivo]").Should().OnlyContain(m => m.TextContent.Length > 0, "o que fica de fora diz por quê");
        t.Find("[data-acao=confirmar-importar]").TextContent.Should().StartWith("Importar");
    }
}
