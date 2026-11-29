using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Configuracao;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Os caminhos com dinheiro, clicados como a pessoa clica, sobre os serviços da prévia: o que a tela manda
/// ao serviço, o que mostra quando ele recusa (nada gravado, erro junto do campo) e o que muda quando aceita.
/// </summary>
public class FluxosDasTelasTests : ContextoDasTelas
{
    private static void Pronto(IRenderedFragment t) => Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && !t.Markup.Contains("role=\"status\">Carregando", StringComparison.Ordinal));

    /// <summary>Espera o texto aparecer: a tela redesenha depois da resposta assíncrona do serviço.</summary>
    private static void Contem(IRenderedFragment t, string seletor, string texto)
        => Esperar(t, () => t.FindAll(seletor).Any(e => e.TextContent.Contains(texto, StringComparison.Ordinal)));

    /// <summary>O seletor de arquivo do formulário de importação, quando ele já estiver na tela.</summary>
    private static IRenderedComponent<InputFile> ArquivoNoFormulario(IRenderedComponent<Conciliacao> t)
    {
        // A conta vem antes do arquivo: sem ela, o seletor de arquivo nem aparece.
        Esperar(t, () => t.FindAll("#cc-conta-importar").Count == 1);
        t.FindComponents<InputFile>().Should().BeEmpty();
        t.Find("[data-escolha-a-conta]").TextContent.Should().Contain("Escolha a conta");
        Escolher(t, "#cc-conta-importar", "Banco Pioneiro");
        // O seletor de arquivo só entra na tela no redesenho que a escolha da conta provoca.
        Esperar(t, () => t.FindComponents<InputFile>().Count == 1);
        return t.FindComponent<InputFile>();
    }

    private static void Escolher(IRenderedFragment t, string seletor, string rotulo)
    {
        var sel = t.Find(seletor);
        var valor = sel.QuerySelectorAll("option").First(o => o.TextContent.Contains(rotulo, StringComparison.Ordinal)).GetAttribute("value");
        sel.Change(valor);
    }

    /// <summary>
    /// O recebimento em frase mora no Painel ("Registrar recebimento"); em Contas a receber o recebimento é de 1 clique, com
    /// Desfazer (rodada v84). Abre a frase e escolhe quem pagou.
    /// </summary>
    private static IRenderedComponent<Painel> ReceberNoPainel(ContextoDasTelas ctx, string devedor)
    {
        var t = ctx.RenderComponent<Painel>();
        Pronto(t);
        Esperar(t, () => t.FindAll("[data-acao=registrar-topo]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=registrar-topo]").Click());
        Esperar(t, () => t.FindAll("[data-popout-recebimento] #r-devedor").Count == 1);
        EscolherNoChip(t, "r-devedor", devedor);
        Esperar(t, () => t.FindAll("[data-popout-recebimento] #r-valor").Count == 1 && !string.IsNullOrEmpty(t.Find("#r-valor").GetAttribute("value"))
                         && t.FindAll("[data-ultima-vez]").Count == 1);
        return t;
    }

    [Fact]
    public void Recebimento_em_frase_vem_como_na_ultima_vez_e_o_parcial_mostra_o_resto_com_a_regra_do_motor()
    {
        var t = ReceberNoPainel(this, "Ana Paula Ferreira");

        t.Find("#r-valor").GetAttribute("value").Should().Be("800,00", "o valor vem com o saldo");
        Contem(t, "[data-ultima-vez]", "como na última vez");
        t.Find("#r-forma").TextContent.Should().Contain("Pix", "forma como na última vez");

        t.Find("#r-valor").Input("500");
        Contem(t, "[data-resto]", "Resta R$\u00a0300,00");
        Contem(t, "[data-regra]", "14 dias depois do recebimento");
        t.Find("#r-resto").TextContent.Should().NotContain("vence quando?", "o vencimento do resto vem sugerido pelo serviço");

        t.Find("[data-acao=confirmar-baixa]").Click();
        Esperar(t, () => t.FindAll("[data-popout-recebimento]").Count == 0);
        var aviso = Services.GetRequiredService<Notificacoes>().Itens[^1];
        aviso.Texto.Should().StartWith("R$\u00a0500,00 de Ana").And.Contain("Recebimento de R$\u00a0500,00 registrado");
        aviso.Desfazer.Should().NotBeNull("a prévia pode estornar: o aviso traz Desfazer");
    }

    [Fact]
    public void Chip_da_frase_abre_com_Enter_anda_com_as_setas_escolhe_com_Enter_e_fecha_com_Esc()
    {
        var t = ReceberNoPainel(this, "Convênio Fictício A");

        t.Find("#r-forma").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });
        Esperar(t, () => t.FindAll("[role=listbox][aria-label=Forma]").Count == 1);
        t.Find("[role=listbox][aria-label=Forma]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowDown" });
        t.Find("[role=listbox][aria-label=Forma]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Enter" });
        Esperar(t, () => t.FindAll("[role=listbox][aria-label=Forma]").Count == 0);
        t.Find("#r-forma").TextContent.Should().Contain(CDML.Web.Telas.Rotulos.Formas[1].Rotulo, "↓ andou uma opção e Enter escolheu");

        t.Find("#r-conta").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowDown" });
        Esperar(t, () => t.FindAll("[role=listbox][aria-label=Conta]").Count == 1);
        t.Find("[role=listbox][aria-label=Conta]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Esperar(t, () => t.FindAll("[role=listbox][aria-label=Conta]").Count == 0);
        t.Find("#r-conta").GetAttribute("aria-label").Should().Be("Conta: não escolhido");
        t.FindAll("[data-popout-recebimento]").Should().ContainSingle("Esc no menu do chip fecha só o menu, não o recebimento");
    }

    [Fact]
    public void Data_tem_hoje_ontem_e_escolher_data_no_calendario_do_componente()
    {
        var t = ReceberNoPainel(this, "Convênio Fictício A");
        t.Find("#r-data").TextContent.Should().Contain("hoje");

        t.Find("#r-data").Click();
        Esperar(t, () => t.FindAll("[id^=r-data-op-]").Count == 3);
        t.FindAll("[id^=r-data-op-]").Select(o => o.TextContent).Should().Equal("hoje", "ontem", "escolher data…");
        t.FindAll("[id^=r-data-op-]")[2].Click();
        Esperar(t, () => t.FindAll(".calendario [data-dia]").Count > 0);
        t.FindAll(".calendario [data-dia]").Where(b => b.HasAttribute("disabled")).Should().OnlyContain(b => string.CompareOrdinal(b.GetAttribute("data-dia"), "2026-11-12") > 0, "data futura não entra");
        t.Find(".calendario [data-dia='2026-11-05']").Click();
        Esperar(t, () => t.FindAll(".calendario").Count == 0);
        t.Find("#r-data").TextContent.Should().Contain("05/11");
    }

    [Fact]
    public void Iniciais_mostram_o_telefone_mascarado_e_Cobrar_leva_a_regua_do_devedor()
    {
        NavegarPara("receber?situacao=vencido");
        var t = RenderComponent<ContasAReceber>();
        Pronto(t);
        Esperar(t, () => t.FindAll("tr[data-linha] [data-acao=cobrar]").Count > 0);
        var linha = t.FindAll("tr[data-linha]").First(r => r.QuerySelector("[data-acao=cobrar]") is not null);
        linha.QuerySelector("[data-iniciais]")!.TriggerEvent("onfocus", new Microsoft.AspNetCore.Components.Web.FocusEventArgs());
        Esperar(t, () => t.FindAll("[data-popout-iniciais]").Count == 1 && !t.Find("[data-popout-iniciais]").TextContent.Contains("carregando", StringComparison.Ordinal));
        t.Find("[data-popout-iniciais]").TextContent.Should().Contain("Em aberto");
        t.Find("[data-popout-iniciais]").TextContent.Should().MatchRegex(@"•|sem telefone", "o telefone nunca aparece inteiro");

        var particular = t.FindAll("tr[data-linha]").FirstOrDefault(r => r.QuerySelector("[data-acao=cobrar]") is not null && !r.GetAttribute("data-conta")!.Contains("Convênio", StringComparison.Ordinal));
        particular.Should().NotBeNull("a prévia tem paciente com conta vencida");
        NaFila(t, () => particular!.QuerySelector("[data-acao=cobrar]")!.Click());
        Esperar(t, () => Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>().Uri.Contains("cobranca", StringComparison.Ordinal));
    }

    [Fact]
    public void Sem_historico_forma_e_conta_ficam_vazias_e_marcadas_e_valor_acima_do_saldo_e_recusado()
    {
        var t = ReceberNoPainel(this, "Convênio Fictício A");

        Contem(t, "[data-ultima-vez]", "Primeiro recebimento");
        t.Find("#r-forma").ClassList.Should().Contain("campo-frase--marcado");
        t.Find("#r-conta").ClassList.Should().Contain("campo-frase--marcado");
        t.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled").Should().BeTrue("sem forma e conta não se registra");

        t.Find("#r-valor").Input("9.999,00");
        Contem(t, "[data-popout-recebimento]", "Acima do saldo");
        EscolherNoChip(t, "r-forma", "Pix");
        NaFila(t, () => t.Find("#r-conta").Click());
        Esperar(t, () => t.FindAll("[id^=r-conta-op-]").Count > 0);
        NaFila(t, () => t.FindAll("[id^=r-conta-op-]")[0].Click());
        Esperar(t, () => !t.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled"));
        NaFila(t, () => t.Find("[data-acao=confirmar-baixa]").Click());
        Esperar(t, () => t.FindAll("[data-popout-recebimento] [role=alert]").Count > 0);
        Services.GetRequiredService<Notificacoes>().Itens.Should().BeEmpty();
    }

    /// <summary>
    /// v96 (instável no CI da v95, #290): a frase aparece com o devedor antes de a "última vez" chegar do serviço. Quem escolhe
    /// forma e conta nesse meio-tempo não pode ter a escolha apagada pela resposta que chega depois (sem histórico, ela é vazia).
    /// O portão segura a resposta até as duas escolhas estarem feitas: a corrida que o CI carregado pegava, agora sempre.
    /// </summary>
    [Fact]
    public void Forma_e_conta_escolhidas_antes_da_ultima_vez_chegar_ficam_escolhidas()
    {
        var portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var restos = 0;
        Services.AddScoped<IContasAReceber>(sp =>
        {
            var real = sp.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().ContasAReceber(sp, sp.GetRequiredService<CDML.Web.Previa.ContasAReceberDaPrevia>());
            var ouvida = Espia.De<IContasAReceber>(real, nameof(IContasAReceber.VencimentoDoRestoAsync), _ => Interlocked.Increment(ref restos));
            return Espia.De<IContasAReceber>(ouvida, nameof(IContasAReceber.UltimaVezAsync), _ => { }, a => UltimaVezDepoisDo(portao.Task, real, (Guid)a[0]!));
        });
        var t = ReceberNoPainel(this, "Convênio Fictício A");

        EscolherNoChip(t, "r-forma", "Pix");
        NaFila(t, () => t.Find("#r-conta").Click());
        Esperar(t, () => t.FindAll("[id^=r-conta-op-]").Count > 0);
        NaFila(t, () => t.FindAll("[id^=r-conta-op-]")[0].Click());
        Esperar(t, () => !t.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled"));

        portao.SetResult();
        // A tela pede o vencimento do resto logo depois de aplicar a "última vez": daí em diante, a resposta já entrou.
        Esperar(t, () => Volatile.Read(ref restos) > 0);
        NaFila(t, () => { });
        t.Find("#r-forma").TextContent.Should().Contain("Pix", "a resposta atrasada não apaga a forma escolhida");
        t.Find("#r-conta").ClassList.Should().NotContain("campo-frase--marcado", "nem a conta");
        t.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>
    /// v96.1 (CI do #291, Recebimento_em_frase_vem_como_na_ultima_vez): do topo, a pessoa escolhe o devedor antes de as contas
    /// chegarem. A conta da última vez não pode cair por isso: a "última vez" espera as contas. O portão segura as contas até
    /// depois da escolha, a ordem que o CI carregado pegava às vezes.
    /// </summary>
    [Fact]
    public void Conta_da_ultima_vez_vem_mesmo_com_as_contas_chegando_depois_do_devedor()
    {
        var portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var armado = false;
        Services.AddScoped<ICadastros>(sp =>
        {
            var real = ActivatorUtilities.CreateInstance<CDML.Web.Previa.CadastrosDaPrevia>(sp);
            return Espia.De<ICadastros>(real, nameof(ICadastros.ContasAsync), _ => { }, _ => Volatile.Read(ref armado) ? ContasDepoisDo(portao.Task, real) : null);
        });
        var t = RenderComponent<Painel>();
        Pronto(t);
        Esperar(t, () => t.FindAll("[data-acao=registrar-topo]").Count == 1);
        Volatile.Write(ref armado, true);
        NaFila(t, () => t.Find("[data-acao=registrar-topo]").Click());
        Esperar(t, () => t.FindAll("[data-popout-recebimento] #r-devedor").Count == 1);
        EscolherNoChip(t, "r-devedor", "Ana Paula Ferreira");

        portao.SetResult();
        Contem(t, "[data-ultima-vez]", "como na última vez");
        NaFila(t, () => { });
        t.Find("#r-forma").TextContent.Should().Contain("Pix");
        t.Find("#r-conta").ClassList.Should().NotContain("campo-frase--marcado", "a conta da última vez vem mesmo com as contas chegando depois");
        t.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled").Should().BeFalse();
    }

    private static async Task<IReadOnlyList<ContaFinanceira>> ContasDepoisDo(Task portao, CDML.Web.Previa.CadastrosDaPrevia real)
    {
        await portao;
        return await real.ContasAsync();
    }

    private static async Task<UltimaVezDoDevedor?> UltimaVezDepoisDo(Task portao, IContasAReceber real, Guid contraparte)
    {
        await portao;
        return await real.UltimaVezAsync(contraparte);
    }

    /// <summary>
    /// A Nova conta manda ao serviço as 3 parcelas com o total, e com a conta aceita fecha e relê a lista. A divisão (centavos na
    /// primeira) é do motor: Financeiro/Banco/TitulosEBaixasTests. Aqui o serviço é ouvido e responde "feito", porque na prévia os
    /// cadastros da escolha (CadastrosDaPrevia) não são os do motor das contas simples.
    /// </summary>
    [Fact]
    public void Lancar_em_tres_vezes_manda_as_tres_parcelas_com_o_total_e_rele_a_lista()
    {
        var pedidos = new List<CDML.Aplicacao.Financeiro.Contas.ContaNova>();
        var listas = 0;
        Services.AddScoped<IContasSimplesNaTela>(sp =>
        {
            var real = sp.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().ContasSimples(sp);
            var ouvido = Espia.De<IContasSimplesNaTela>(real, nameof(IContasSimplesNaTela.ListarAsync), _ => listas++);
            return Espia.De<IContasSimplesNaTela>(ouvido, nameof(IContasSimplesNaTela.CriarAsync), a => pedidos.Add((CDML.Aplicacao.Financeiro.Contas.ContaNova)a[0]!),
                _ => Task.FromResult(ResultadoDaAcao.Feito("3 parcelas lançadas.", Guid.NewGuid())));
        });
        NavegarPara("pagar");
        var t = RenderComponent<ContasAPagar>();
        Pronto(t);
        NaFila(t, () => t.Find("[data-acao=lancar]").Click());
        Esperar(t, () => t.FindAll("#nc-quem").Count == 1);

        EscolherNoChip(t, "nc-quem", "Distribuidora Medilar");
        NaFila(t, () => t.Find("#nc-valor").Change("3.500,00"));
        NaFila(t, () => t.Find("#nc-parcelas").Change("3"));
        NaFila(t, () => t.Find("#nc-venc").Change("10/12/2026"));
        if (t.Find("#nc-cat").TextContent.Contains("Escolha a categoria", StringComparison.Ordinal)) EscolherNoChip(t, "nc-cat", "Equipamentos");
        Esperar(t, () => t.Find("[data-acao=confirmar-nova-conta]").TextContent.Trim() == "Lançar 3 parcelas");

        var antes = listas;
        NaFila(t, () => t.Find("[data-acao=confirmar-nova-conta]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=nova-conta]").Count == 0 && listas > antes);
        pedidos.Should().ContainSingle().Which.Should().Match<CDML.Aplicacao.Financeiro.Contas.ContaNova>(c =>
            c.Natureza == CDML.Dominio.Financeiro.NaturezaDoTitulo.Pagar && c.Valor == 3500m && c.Parcelas == 3 && c.Vencimento == new DateOnly(2026, 12, 10));
    }

    [Fact]
    public void Boleto_com_linha_errada_avisa_e_nao_preenche_nada()
    {
        NavegarPara("pagar");
        var t = RenderComponent<ContasAPagar>();
        Pronto(t);
        NaFila(t, () => t.Find("[data-acao=lancar]").Click());
        t.WaitForElement("#l-boleto").Input("1234");
        NaFila(t, () => t.Find("[data-acao=ler-boleto]").Click());

        Contem(t, "[data-flutuante=nova-conta]", "47 números");
        t.Find("#nc-valor").GetAttribute("value").Should().BeNullOrEmpty();
    }

    [Fact]
    public void Importar_OFX_mostra_a_previa_com_as_recusadas_e_o_motivo_antes_de_gravar()
    {
        var t = RenderComponent<Conciliacao>();
        Pronto(t);
        var semParAntes = Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Pares.Count(p => p.Estado == EstadoDoPar.SemPar);
        t.Find("[data-acao=importar]").Click();
        ArquivoNoFormulario(t).UploadFiles(InputFileContent.CreateFromText("<OFX></OFX>", "extrato-pioneiro.ofx"));
        Esperar(t, () => t.FindAll(".contagem").Count == 1);

        t.Find(".contagem").TextContent.Should().Contain("3").And.Contain("linhas novas entram").And.Contain("recusadas, com o motivo");
        t.Find("[data-linha-previa='5']").TextContent.Should().Contain("Recusada").And.Contain("sem data");
        Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Pares.Count(p => p.Estado == EstadoDoPar.SemPar).Should().Be(semParAntes, "a prévia não grava");

        t.Find("[data-acao=confirmar-importar]").Click();
        Esperar(t, () => t.FindAll(".sobreposto").Count == 0);
        Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Pares.Count(p => p.Estado == EstadoDoPar.SemPar).Should().Be(semParAntes + 3);
    }

    [Fact]
    public void Arquivo_que_nao_e_extrato_e_recusado_com_a_saida()
    {
        var t = RenderComponent<Conciliacao>();
        Pronto(t);
        t.Find("[data-acao=importar]").Click();
        ArquivoNoFormulario(t).UploadFiles(InputFileContent.CreateFromText("%PDF", "extrato-novembro.pdf"));

        Esperar(t, () => t.FindAll(".sobreposto [role=alert]").Count == 1);
        t.Find(".sobreposto [role=alert]").TextContent.Should().Contain("Arquivo não reconhecido: extrato-novembro.pdf").And.Contain("formato OFX").And.Contain("Nenhuma linha foi importada");
    }

    [Fact]
    public void Planilha_pede_o_mapeamento_das_colunas_antes_da_previa()
    {
        var t = RenderComponent<Conciliacao>();
        Pronto(t);
        t.Find("[data-acao=importar]").Click();
        ArquivoNoFormulario(t).UploadFiles(InputFileContent.CreateFromText("Data;Histórico", "extrato.csv"));
        Esperar(t, () => t.FindAll("#m-data").Count == 1);

        t.Find("[data-acao=ver-previa]").Click();
        Esperar(t, () => t.FindAll(".sobreposto [role=alert]").Count == 1);
        t.Find(".sobreposto [role=alert]").TextContent.Should().Contain("colunas de data, descrição e valor");
        Escolher(t, "#m-data", "Data");
        Escolher(t, "#m-desc", "Histórico");
        Escolher(t, "#m-ent", "Crédito");
        Escolher(t, "#m-sai", "Débito");
        t.Find("[data-acao=ver-previa]").Click();
        Esperar(t, () => t.FindAll(".contagem").Count == 1);
    }

    [Fact]
    public void Consulta_de_CNPJ_preenche_e_pede_conferencia_e_documento_errado_e_recusado_no_campo()
    {
        NavegarPara("configuracao/cadastros?aba=contrapartes");
        var t = RenderComponent<Cadastros>();
        Pronto(t);
        t.Find("[data-acao=novo]").Click();
        t.WaitForElement("[data-acao=consultar-cnpj]").HasAttribute("disabled").Should().BeTrue("sem 14 números não há o que consultar");
        t.Find("#f-doc").Input("00.000.000/0009-10");
        t.Find("[data-acao=consultar-cnpj]").Click();
        Esperar(t, () => t.Find("#f-nome").GetAttribute("value") == "FORNECEDORA EXEMPLO DE MATERIAIS LTDA");
        Contem(t, ".sobreposto", "Confira antes de salvar");

        t.Find("#f-doc").Input("123");
        t.Find("[data-acao=salvar]").Click();
        Esperar(t, () => t.FindAll("#f-doc-erro").Count == 1);
        t.Find("#f-doc-erro").TextContent.Should().Contain("CPF tem 11 números e CNPJ tem 14");
    }

    [Fact]
    public void Previa_da_etapa_troca_as_variaveis_e_acusa_descricao_e_tom_e_sempre_termina_com_PARAR()
    {
        NavegarPara("cobranca?aba=etapas");
        var t = RenderComponent<TelaDaRegua>();
        Esperar(t, () => t.FindAll("[data-acao=editar-etapa]").Count == 6);
        t.FindAll("[data-acao=editar-etapa]")[0].Click();

        t.WaitForElement("#e-texto").Input("Oi {primeiro_nome}, vence {vencimento}: {valor}.");
        Contem(t, "[data-previa-etapa]", "Oi Ana, vence 07/11/2026: R$ 700,00.");
        Contem(t, "[data-previa-etapa]", "Para não receber, responda PARAR.");

        t.Find("#e-texto").Input("PAGUE HOJE SEM FALTA, {primeiro_nome}, ou vai para o SPC. {descricao}");
        Contem(t, "[data-previa-etapa]", "{descricao} não existe");
        Esperar(t, () => t.FindAll("[data-tom]").Count == 2);
    }

    [Fact]
    public void Horario_com_inicio_depois_do_fim_e_recusado_junto_do_campo()
    {
        NavegarPara("cobranca?aba=etapas");
        var t = RenderComponent<TelaDaRegua>();
        Esperar(t, () => t.FindAll("[data-acao=horario]").Count == 1);
        t.Find("[data-acao=horario]").Click();
        t.WaitForElement("#h-inicio").Change("18");
        t.Find("#h-fim").Change("9");
        t.Find("[data-acao=salvar-horario]").Click();
        Contem(t, "#h-inicio-erro", "depois do início");
    }

    [Fact]
    public void Tarefa_de_WhatsApp_marcada_como_enviada_sai_da_lista_e_nao_consegui_pede_motivo()
    {
        NavegarPara("cobranca?aba=tarefas");
        var t = RenderComponent<TelaDaRegua>();
        Esperar(t, () => t.FindAll("[data-acao=marcar-enviada]").Count == 2);
        t.FindAll("[data-acao=marcar-enviada]")[0].Click();
        Esperar(t, () => t.FindAll("[data-acao=marcar-enviada]").Count == 1);

        t.Find("[data-acao=nao-conseguiu]").Click();
        t.WaitForElement("[data-acao=salvar-nao-conseguiu]").Click();
        Esperar(t, () => t.FindAll("#n-motivo-erro").Count == 1);
        Escolher(t, "#n-motivo", "Número errado");
        t.Find("[data-acao=salvar-nao-conseguiu]").Click();
        Esperar(t, () => t.FindAll("[data-acao=marcar-enviada]").Count == 0);
    }

    [Fact]
    public void Clique_duplo_em_Enviei_marca_so_a_tarefa_clicada()
    {
        // Achado do robô do roteiro: a lista recarregava na hora, a tarefa seguinte subia para o lugar e o segundo clique
        // do duplo marcava como enviada a mensagem de OUTRO devedor. Agora o "✓ Enviada" fica parado no lugar antes de sair.
        NavegarPara("cobranca?aba=tarefas");
        var t = RenderComponent<TelaDaRegua>();
        Esperar(t, () => t.FindAll("[data-acao=marcar-enviada]").Count == 2);

        t.FindAll("[data-acao=marcar-enviada]")[0].Click();
        Esperar(t, () => t.FindAll("[data-acao=marcar-enviada][data-estado=feito]").Count == 1);
        t.FindAll("[data-acao=marcar-enviada]")[0].Click();   // o segundo clique do duplo, no mesmo lugar

        Esperar(t, () => t.FindAll("[data-acao=marcar-enviada]").Count == 1);
        t.FindAll("[data-acao=marcar-enviada]")[0].GetAttribute("data-estado").Should().BeNull("a tarefa que sobrou continua por enviar");
    }

    [Fact]
    public void Promessa_de_pagamento_pausa_o_devedor_e_o_historico_mostra_quem_marcou()
    {
        var t = RenderComponent<TelaDaRegua>();
        Esperar(t, () => t.Markup.Contains("Carlos Eduardo Silva", StringComparison.Ordinal));
        t.FindAll("tbody tr").First(l => l.TextContent.Contains("Carlos Eduardo Silva", StringComparison.Ordinal)).Click();
        Contem(t, "[data-historico]", "marcado por Diego Carvalho");

        t.FindAll("tbody tr").First(l => l.TextContent.Contains("Luciana Pereira", StringComparison.Ordinal)).Click();
        Esperar(t, () => t.FindAll("[data-historico] [data-acao=promessa]").Count == 1);
        t.Find("[data-historico] [data-acao=promessa]").Click();
        t.WaitForElement("[data-acao=salvar-pausa]").Click();
        Esperar(t, () => t.FindAll("#p-ate-erro").Count == 1);
        t.Find("#p-ate").Change("30/11/2026");
        t.Find("[data-acao=salvar-pausa]").Click();
        Esperar(t, () => t.Markup.Contains("Pausada até 30 nov", StringComparison.Ordinal));
    }

    [Fact]
    public void Pacote_do_contador_so_sai_de_mes_fechado_e_mostra_o_que_vai_no_arquivo()
    {
        NavegarPara("fechamento/pacote?mes=2026-11");
        var t = RenderComponent<TelaDoPacote>();
        Esperar(t, () => t.FindAll("[data-so-fechado]").Count == 1);
        t.FindAll("[data-acao=gerar-pacote]").Should().BeEmpty("novembro está em aberto");

        t.Find("#pacote-mes").Change("2026-09");
        Esperar(t, () => t.FindAll("[data-acao=gerar-pacote]").Count == 1);
        t.Find("[data-acao=gerar-pacote]").TextContent.Should().Contain("setembro");
        t.FindAll("[data-conteudo-pacote] li").Should().NotBeEmpty();
    }

    [Fact]
    public void Fechamento_lista_os_meses_fechados_com_o_caminho_ao_pacote()
    {
        var t = RenderComponent<TelaDoFechamento>();
        Pronto(t);
        Contem(t, "[data-meses-fechados]", "Setembro de 2026");
        t.Find("[data-meses-fechados] a").GetAttribute("href").Should().StartWith("fechamento/pacote?mes=");
        t.Find("#fechamento-mes").TextContent.Should().Contain("em aberto");
    }

    [Fact]
    public void Integracoes_so_tem_o_WhatsApp_sem_aba_de_email_nem_dados_da_clinica()
    {
        // v93 (adendo A): os dados da clínica foram para A clínica › Dados e timbre (o CNPJ incompleto é recusado lá: AClinicaTelaTests).
        NavegarPara("configuracao/integracoes?aba=whatsapp");
        var t = RenderComponent<CDML.Web.Telas.Configuracao.Integracoes>();
        Esperar(t, () => t.FindAll("[role=tab], .segmento").Count > 0);
        t.FindAll("#cl-cnpj").Should().BeEmpty("os dados da clínica saíram de Integrações");
        t.FindAll("[role=tab], .segmento").Should().NotContain(b => b.TextContent.Contains("E-mail", StringComparison.Ordinal),
            "o e-mail automático é configurado no servidor, não nesta tela (dono, 19/11/2026)");
        t.FindAll("[role=tab], .segmento").Should().NotContain(b => b.TextContent.Contains("Dados da clínica", StringComparison.Ordinal) || b.TextContent.Contains("PIX", StringComparison.Ordinal));
    }

    [Fact]
    public void Por_convenio_mostra_o_saldo_de_cada_convenio_e_leva_aos_titulos_dele()
    {
        NavegarPara("receber?visao=convenio");
        var t = RenderComponent<ContasAReceber>();
        Esperar(t, () => t.FindAll("[data-por-convenio] tbody tr").Count > 0);
        var linhas = t.FindAll("[data-por-convenio] tbody tr");
        linhas.Should().OnlyContain(l => l.TextContent.Contains("Em dia", StringComparison.Ordinal) || l.TextContent.Contains("Com vencido", StringComparison.Ordinal));
        var primeiro = linhas[0].QuerySelector("td")!.TextContent.Trim();

        linhas[0].QuerySelector("button")!.Click();
        // A lista simples busca pelo nome do convênio. Na prévia, as contas simples (motor) ainda não têm título de convênio: a lista
        // pode vir vazia, com "Nenhuma conta com estes filtros"; com título, só os do convênio.
        Esperar(t, () => t.FindAll("[data-por-convenio]").Count == 0 && t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("#cs-busca").Count == 1
                         && t.Find("#cs-busca").GetAttribute("value") == primeiro && (t.FindAll("tr[data-linha]").Count > 0 || t.FindAll("[data-contas-vazia]").Count == 1));
        t.FindAll("tr[data-linha]").All(l => l.TextContent.Contains(primeiro, StringComparison.Ordinal)).Should().BeTrue("Ver títulos abre a lista buscando o convênio");
    }

    [Fact]
    public void Fechar_o_mes_com_pendencia_diz_o_motivo_no_botao_antes_de_perguntar()
    {
        var t = RenderComponent<TelaDoFechamento>();
        Pronto(t);
        // B18 (v13): com item pendente, o botão diz o que falta e não abre a pergunta; o mês anterior em aberto aparece como aviso.
        var b = t.Find("[data-acao=fechar-mes]");
        b.HasAttribute("disabled").Should().BeTrue();
        (b.GetAttribute("title") ?? t.Markup).Should().Contain("resolva antes de fechar");
        t.Find("[data-itens-do-mes]").TextContent.Should().Contain("ainda está aberto");
        t.FindAll("[data-acao=fechar-mes]").Should().HaveCount(1);
    }

    /// <summary>G16 (Bot Gerente, 19/11): reabrir com motivo sumia da tela ("Meses fechados 0", sem quem nem por quê).</summary>
    [Fact]
    public void Mes_reaberto_mostra_quem_reabriu_quando_e_o_motivo()
    {
        NavegarPara("fechamento?mes=2026-09");
        var t = RenderComponent<TelaDoFechamento>();
        Pronto(t);
        Esperar(t, () => t.FindAll("[data-acao=reabrir]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=reabrir]").Click());
        Esperar(t, () => t.FindAll("#r-motivo").Count == 1);
        t.Find("#r-motivo").Input("Nota de fornecedor chegou atrasada");
        NaFila(t, () => t.Find("[data-acao=confirmar-reabrir]").Click());

        Contem(t, "[data-reaberto]", "Setembro de 2026 reaberto");
        t.Find("[data-reaberto]").TextContent.Should().Contain("Camila Rodrigues").And.Contain("Motivo: Nota de fornecedor chegou atrasada");
        Contem(t, "[data-meses-fechados]", "Reaberto");
        t.Find("[data-motivo-reabertura]").TextContent.Should().Contain("Nota de fornecedor chegou atrasada");
        t.Find("[data-meses-fechados] .secao__cab").TextContent.Should().Contain("1 reaberto");
        t.Find("#fechamento-mes").TextContent.Should().Contain("Setembro de 2026 · reaberto");
    }

    private void NavegarPara(string endereco) => Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(endereco);
}
