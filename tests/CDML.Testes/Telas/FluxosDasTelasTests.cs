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

    private static void ReceberNaLinha(IRenderedFragment t, string devedor)
    {
        Pronto(t);
        Esperar(t, () => t.FindAll("tr[data-linha]").Any(r => r.TextContent.Contains(devedor, StringComparison.Ordinal)));
        t.FindAll("tr[data-linha]").First(r => r.TextContent.Contains(devedor, StringComparison.Ordinal)).QuerySelector("[data-acao=receber]")!.Click();
        Esperar(t, () => t.FindAll("[data-popout-recebimento] #r-valor").Count == 1 && !string.IsNullOrEmpty(t.Find("#r-valor").GetAttribute("value"))
                         && t.FindAll("[data-ultima-vez]").Count == 1);
    }

    [Fact]
    public void Recebimento_em_frase_vem_como_na_ultima_vez_e_o_parcial_mostra_o_resto_com_a_regra_do_motor()
    {
        var t = RenderComponent<ContasAReceber>();
        ReceberNaLinha(t, "Ana Paula Ferreira");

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
        var t = RenderComponent<ContasAReceber>();
        ReceberNaLinha(t, "Convênio Fictício A");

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
        var t = RenderComponent<ContasAReceber>();
        ReceberNaLinha(t, "Convênio Fictício A");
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
        var t = RenderComponent<ContasAReceber>();
        Pronto(t);
        var linha = t.FindAll("tr[data-linha]").First(r => r.QuerySelector("[data-acao=cobrar]") is not null);
        linha.QuerySelector("[data-iniciais]")!.TriggerEvent("onfocus", new Microsoft.AspNetCore.Components.Web.FocusEventArgs());
        Esperar(t, () => t.FindAll("[data-popout-iniciais]").Count == 1 && !t.Find("[data-popout-iniciais]").TextContent.Contains("carregando", StringComparison.Ordinal));
        t.Find("[data-popout-iniciais]").TextContent.Should().Contain("Em aberto");
        t.Find("[data-popout-iniciais]").TextContent.Should().MatchRegex(@"•|sem telefone", "o telefone nunca aparece inteiro");

        var nome = linha.QuerySelector("[data-devedor]")!.TextContent;
        t.FindAll("tr[data-linha]").First(r => r.TextContent.Contains(nome, StringComparison.Ordinal)).QuerySelector("[data-acao=cobrar]")!.Click();
        Esperar(t, () => Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>().Uri.Contains("cobranca", StringComparison.Ordinal));
    }

    [Fact]
    public void Sem_historico_forma_e_conta_ficam_vazias_e_marcadas_e_valor_acima_do_saldo_e_recusado()
    {
        var t = RenderComponent<ContasAReceber>();
        ReceberNaLinha(t, "Convênio Fictício A");

        Contem(t, "[data-ultima-vez]", "Primeiro recebimento");
        t.Find("#r-forma").ClassList.Should().Contain("campo-frase--marcado");
        t.Find("#r-conta").ClassList.Should().Contain("campo-frase--marcado");
        t.Find("[data-acao=confirmar-baixa]").HasAttribute("disabled").Should().BeTrue("sem forma e conta não se registra");

        t.Find("#r-valor").Input("9.999,00");
        Contem(t, "[data-popout-recebimento]", "Acima do saldo");
        EscolherNoChip(t, "r-forma", "Pix");
        t.Find("#r-conta").Click();
        Esperar(t, () => t.FindAll("[id^=r-conta-op-]").Count > 0);
        t.FindAll("[id^=r-conta-op-]")[0].Click();
        t.Find("[data-acao=confirmar-baixa]").Click();
        Esperar(t, () => t.FindAll("[data-popout-recebimento] [role=alert]").Count > 0);
        Services.GetRequiredService<Notificacoes>().Itens.Should().BeEmpty();
    }

    [Fact]
    public void Lancar_em_tres_vezes_mostra_as_parcelas_que_fecham_com_o_total_e_grava_as_tres()
    {
        var t = RenderComponent<ContasAPagar>();
        Pronto(t);
        var antes = Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Contas.Count;
        t.Find("[data-acao=lancar]").Click();
        Esperar(t, () => t.FindAll("#l-credor").Count == 1);

        EscolherNoChip(t, "l-credor", "Distribuidora Medilar");
        t.Find("#l-desc").Input("Manutenção anual do autoclave");
        EscolherNoChip(t, "l-cat", "Equipamentos");
        t.Find("#l-valor").Change("3.500,00");
        Escolher(t, "#l-vezes", "3 vezes");
        t.Find("#l-venc").Change("10/12/2026");

        Esperar(t, () => t.FindAll(".sobreposto tbody tr").Count == 3);
        var parcelas = t.FindAll(".sobreposto tbody tr");
        parcelas.Should().HaveCount(3);
        parcelas[0].TextContent.Should().Contain("1.166,68", "a diferença de arredondamento vai na primeira");
        t.Find(".sobreposto tfoot").TextContent.Should().Contain("3.500,00");
        t.Find("[data-acao=confirmar-lancar]").TextContent.Should().Be("Lançar 3 parcelas");

        t.Find("[data-acao=confirmar-lancar]").Click();
        Esperar(t, () => t.FindAll(".sobreposto").Count == 0);
        Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>().Contas.Count.Should().Be(antes + 3);
    }

    [Fact]
    public void Ja_foi_paga_lanca_e_paga_no_mesmo_ato_e_pede_forma_e_conta()
    {
        var t = RenderComponent<ContasAPagar>();
        Pronto(t);
        var banco = Services.GetRequiredService<CDML.Web.Previa.BancoDaPrevia>();
        var antes = banco.Contas.Count;
        t.Find("[data-acao=lancar]").Click();
        Esperar(t, () => t.FindAll("#l-credor").Count == 1);

        EscolherNoChip(t, "l-credor", "Distribuidora Medilar");
        t.Find("#l-desc").Input("Luvas de procedimento");
        EscolherNoChip(t, "l-cat", "Equipamentos");
        t.Find("#l-valor").Change("180,00");

        // "Já foi paga? Sim": a data (hoje) e a conta aparecem; os campos de parcelas saem.
        NaFila(t, () => t.Find("#l-ja-paga-sim").Click());
        Esperar(t, () => t.FindAll("#l-pago-em").Count == 1);
        t.FindAll("#l-vezes, #l-venc").Should().BeEmpty("conta já paga é à vista");
        t.Find("[data-acao=confirmar-lancar]").TextContent.Should().Be($"Lançar e pagar {CDML.Web.Design.Formato.Dinheiro(180m)}");

        // Forma ou conta vazias: nada grava, e o erro fica no campo.
        if (t.Find("#l-forma").TextContent.Contains("Escolha a forma", StringComparison.Ordinal))
        {
            NaFila(t, () => t.Find("[data-acao=confirmar-lancar]").Click());
            Esperar(t, () => t.FindAll("#l-forma-erro").Count == 1);
            banco.Contas.Count.Should().Be(antes);
            EscolherNoChip(t, "l-forma", "Pix");
        }

        if (t.Find("#l-conta").TextContent.Contains("Escolha a conta", StringComparison.Ordinal)) EscolherNoChip(t, "l-conta", banco.ContasFinanceiras[0].Nome);
        NaFila(t, () => t.Find("[data-acao=confirmar-lancar]").Click());
        Esperar(t, () => t.FindAll(".sobreposto").Count == 0);
        banco.Contas.Count.Should().Be(antes + 1);
        banco.Contas[^1].Situacao.Should().Be(SituacaoDaConta.Paga, "lançou e pagou no mesmo ato");
    }

    [Fact]
    public void Boleto_com_linha_errada_avisa_e_nao_preenche_nada()
    {
        var t = RenderComponent<ContasAPagar>();
        Pronto(t);
        t.Find("[data-acao=lancar]").Click();
        t.WaitForElement("#l-boleto").Input("1234");
        t.Find("[data-acao=ler-boleto]").Click();

        Contem(t, ".sobreposto", "A linha digitável do boleto tem 47 números");
        t.Find("#l-valor").GetAttribute("value").Should().BeEmpty();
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
    public void Caixa_abre_recusa_sangria_maior_que_a_gaveta_e_fechar_com_diferenca_pede_motivo()
    {
        var perguntas = ResponderSimATudo();
        var t = RenderComponent<TelaDoCaixa>();
        Pronto(t);
        t.Find("[data-acao=abrir]").Click();
        t.WaitForElement("#a-saldo").GetAttribute("value").Should().NotBeNullOrEmpty("o troco do último fechamento já vem preenchido; quem abre muda só a exceção");
        t.Find("#a-saldo").Change("200,00");
        t.Find("[data-acao=confirmar-abrir]").Click();
        Esperar(t, () => t.FindAll("[data-acao=sangria]").Count == 1);

        t.Find("[data-acao=sangria]").Click();
        t.WaitForElement("#m-valor").Change("5.000,00");
        EscolherNoChip(t, "m-conta", "Banco Pioneiro");
        t.Find("#m-motivo").Input("Depósito");
        t.Find("[data-acao=confirmar-movimento]").Click();
        Esperar(t, () => t.FindAll("#m-valor-erro").Count == 1);
        t.Find("#m-valor-erro").TextContent.Should().Contain("Maior que o dinheiro na gaveta");
        t.Find(".sobreposto .flutua__pe button:not([data-mais-acoes])").Click();

        t.Find("[data-acao=fechar]").Click();
        t.WaitForElement("#f-contado").Change("440,00");
        Contem(t, ".sobreposto", "Motivo da diferença de " + Formato.Dinheiro(10m));
        t.Find("[data-acao=confirmar-fechar]").Click();
        Esperar(t, () => t.FindAll("#f-conferir-erro").Count == 1);   // Pix e cartão ainda não conferidos: nada vai ao motor
        foreach (var forma in t.FindAll("[data-conferir]").Select(e => e.GetAttribute("data-conferir")).ToList()) t.Find($"[data-conferir={forma}]").Change(true);
        t.Find("[data-acao=confirmar-fechar]").Click();
        Esperar(t, () => t.FindAll("#f-motivo-erro").Count == 1);
        perguntas.Should().BeEmpty("faltando conferência ou motivo, o erro vem no campo, sem pergunta antes");
        t.Find("#f-motivo").Input("Troco dado a mais");
        t.Find("[data-acao=confirmar-fechar]").TextContent.Should().Be("Fechar o caixa com " + Formato.Dinheiro(440m));
        t.Find("[data-acao=confirmar-fechar]").Click();
        Esperar(t, () => t.FindAll(".sobreposto").Count == 0);
        perguntas.Should().Equal(["Fechar o caixa de hoje?"], "fechar não tem volta para quem opera: pede confirmação");
        t.Find("[role=status].aviso, .aviso").TextContent.Should().Contain("Caixa fechado");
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
    public void Dados_da_clinica_com_CNPJ_incompleto_e_recusado_no_campo_e_nao_ha_aba_de_email()
    {
        NavegarPara("configuracao/integracoes?aba=clinica");
        var t = RenderComponent<CDML.Web.Telas.Configuracao.Integracoes>();
        Esperar(t, () => t.FindAll("#cl-cnpj").Count == 1);
        t.Find("#cl-cnpj").Input("12.345");
        t.Find("[data-acao=salvar-clinica]").Click();
        Esperar(t, () => t.FindAll("#cl-cnpj-erro").Count == 1);
        t.Find("#cl-cnpj-erro").TextContent.Should().Contain("14 números");

        t.FindAll("[role=tab], .segmento").Should().NotBeEmpty().And.NotContain(b => b.TextContent.Contains("E-mail", StringComparison.Ordinal),
            "o e-mail automático é configurado no servidor, não nesta tela (dono, 19/11/2026)");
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
        Esperar(t, () => t.FindAll("[data-por-convenio]").Count == 0 && t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("tr[data-linha]").Count > 0
                         && t.FindAll("tr[data-linha]").All(l => l.TextContent.Contains(primeiro, StringComparison.Ordinal)));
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
