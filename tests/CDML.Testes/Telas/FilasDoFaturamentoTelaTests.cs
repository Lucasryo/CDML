using Bunit;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;

namespace CDML.Testes.Telas;

/// <summary>Quem só vê o faturamento: não informa senha nem aprova perda.</summary>
internal sealed class SoVeOFaturamento : IUsuarioAtual
{
    public Guid? Id { get; } = Guid.NewGuid();
    public string Nome => "Pessoa Fictícia Só Leitura";
    public bool Pode(string permissao) => permissao == P.Ver;
}

/// <summary>
/// A tela Autorizações sobre a prévia (hoje: 12/11/2026). Na fila: 159 (rascunho, acupuntura sem senha), 157 (pronta,
/// senha que vence em 4 dias) e 156 (pronta, senha em dia).
/// </summary>
public class AutorizacoesTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Autorizacoes> Abrir()
    {
        var t = RenderComponent<Autorizacoes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static string[] Numeros(IRenderedFragment t) => t.FindAll("[data-numero] [data-conta]").Select(n => n.TextContent).ToArray();

    private static string[] Abas(IRenderedFragment t) => t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Replace(" ", "", StringComparison.Ordinal)).ToArray();

    [Fact]
    public void Abre_com_os_numeros_as_abas_e_a_fila_da_que_mais_pede_acao_a_que_esta_em_dia()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Autorizações");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("toda tela tem o ? que diz para que ela serve");
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Sem senha", "Vencidas", "Vencendo", "Em dia");
        Numeros(t).Should().Equal("1", "0", "1", "1");
        Abas(t).Should().Equal("Sem senha1", "Vencidas0", "Vencendo1", "Em dia1", "Todas3");

        var linhas = t.FindAll("tr[data-linha]");
        linhas.Select(l => l.GetAttribute("data-guia-numero")).Should().Equal("159", "157", "156");
        linhas.Select(l => l.GetAttribute("data-autorizacao")).Should().Equal("sem-senha", "vencendo", "em-dia");
        linhas.Select(l => l.QuerySelector(".selo")!.TextContent).Should().Equal("Sem senha", "Vence em 4 dias", "Em dia");
        linhas[0].QuerySelector("[data-senha]")!.TextContent.Should().Be("Sem senha");
        linhas[0].TextContent.Should().Contain("Lucas Henrique Barros").And.Contain("Convênio Fictício A").And.Contain("Acupuntura por sessão");
        linhas[1].TextContent.Should().Contain("A7740215").And.Contain("válida até 16/11/2026");
        t.FindAll(".botao--principal").Should().BeEmpty("sem guia escolhida não há ação principal na tela");
        t.FindAll(".detalhe__vazio, [data-detalhe-grande]").Should().BeEmpty("telas grandes: sem painel ao lado e sem pop-out até escolher (B31)");

        NaFila(t, () => t.Find("#aba-vencendo").Click());
        t.FindAll("tr[data-linha]").Select(l => l.GetAttribute("data-guia-numero")).Should().Equal("157");
        NaFila(t, () => t.Find("#aba-vencidas").Click());
        t.Find("[data-estado=vazio]").TextContent.Should().Contain("Nenhuma guia nesta situação");
    }

    [Fact]
    public void Informar_senha_recusa_junto_do_campo_grava_inteiro_e_a_guia_fica_em_dia()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("tr[data-guia-numero='159']").Click());
        t.Find("[data-detalhe-grande] .flutua__cab h2").TextContent.Should().Be("Lucas Henrique Barros");
        t.Find("[data-detalhe] [data-pendencia]").TextContent.Should().Contain("O convênio exige autorização para 31601014");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.TextContent.Should().Be("Informar senha");
        t.Find("#au-senha").GetAttribute("value").Should().BeNullOrEmpty("o que o sistema não sabe fica em branco");
        t.Find("[data-acao=abrir-guia]").GetAttribute("href").Should().StartWith("faturamento/guias?guia=");

        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => t.FindAll("#au-senha-erro").Count == 1);
        t.Find("#au-senha-erro").TextContent.Should().Be("Informe a senha da autorização (está no portal).");
        Numeros(t).Should().Equal(["1", "0", "1", "1"], "recusa não grava nada");

        NaFila(t, () => t.Find("#au-senha").Input("A7751190"));
        NaFila(t, () => t.Find("#au-data").Change("13/11/2026"));
        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => t.FindAll("#au-data-erro").Count == 1);
        t.Find("#au-data-erro").TextContent.Should().Be("A data da autorização não pode ser futura.");

        NaFila(t, () => t.Find("#au-data").Change("09/11/2026"));
        NaFila(t, () => t.Find("#au-validade").Change("01/11/2026"));
        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => t.FindAll("#au-validade-erro").Count == 1);
        t.Find("#au-validade-erro").TextContent.Should().StartWith("A validade da senha não pode ser antes da data da autorização");

        NaFila(t, () => t.Find("#au-validade").Change("30/11/2026"));
        NaFila(t, () => t.Find("[data-acao=informar]").Click());
        Esperar(t, () => Numeros(t).SequenceEqual(["0", "0", "1", "2"]));
        Services.GetRequiredService<Notificacoes>().Itens[^1].Texto.Should().Be("Autorização informada. Guia 159, Lucas Henrique Barros.");
        var linha = t.Find("tr[data-guia-numero='159']");
        linha.GetAttribute("data-autorizacao").Should().Be("em-dia");
        linha.GetAttribute("aria-selected").Should().Be("true", "a guia continua escolhida depois de gravar");
        linha.TextContent.Should().Contain("A7751190").And.Contain("válida até 30/11/2026");
        t.FindAll("[data-detalhe] [data-pendencia]").Should().BeEmpty();
        t.Find("[data-acao=informar]").TextContent.Should().Be("Atualizar senha");

        // A mesma guia, na trilha e na conferência de Guias: a pendência de autorização saiu.
        var banco = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = banco.Guias.Single(g => g.Numero == 159);
        banco.Pendencias(guia).Should().BeEmpty();
        banco.Historico[guia.Id][^1].Frase.Should().Be("Autorização da guia 159 informada: de 09/11/2026, válida até 30/11/2026");
    }

    [Fact]
    public async Task Contador_do_menu_soma_sem_senha_vencidas_e_vencendo()
    {
        (await Services.GetRequiredService<IContagensDoMenu>().LerAsync())["autorizacoes"].Should().Be(2);
        var fila = await Services.GetRequiredService<IAutorizacoesNaTela>().ListarAsync();
        var semSenha = fila.Itens.Single(l => l.Situacao == SituacaoDaAutorizacao.SemSenha);
        (await Services.GetRequiredService<IAutorizacoesNaTela>().InformarAsync(semSenha.GuiaId, new DadosDaAutorizacao("A7751190", new DateOnly(2026, 11, 9), new DateOnly(2026, 12, 20)))).Ok.Should().BeTrue();
        (await Services.GetRequiredService<IContagensDoMenu>().LerAsync())["autorizacoes"].Should().Be(1);
    }
}

public class AutorizacoesSoLeituraTests : ContextoDasTelas
{
    [Fact]
    public void Quem_so_ve_nao_tem_o_formulario_da_senha()
    {
        Services.AddScoped<IUsuarioAtual, SoVeOFaturamento>();
        var t = RenderComponent<Autorizacoes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == 3);
        NaFila(t, () => t.Find("tr[data-guia-numero='159']").Click());
        t.FindAll("[data-acao=informar], #au-senha").Should().BeEmpty();
        t.FindAll("[data-acao=abrir-guia]").Should().ContainSingle();
    }
}

/// <summary>
/// A tela Glosas e recursos sobre a prévia (hoje: 12/11/2026). Na vez da clínica: 144 (venceu há 2 dias), 143 (vence em 3 dias) e
/// 148 (recurso em preparo, convênio sem prazo cadastrado). Aguardando o convênio: 145 (enviado em 09/11). Respondidas: 139
/// (acatado em parte, o resto segue em recurso) e 140 (acatado, paga). Perda: 151.
/// </summary>
public class GlosasTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Glosas> Abrir()
    {
        var t = RenderComponent<Glosas>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static string[] Abas(IRenderedFragment t) => t.FindAll(".segmentado--abas [role=tab]").Select(a => new string(a.TextContent.Where(c => !char.IsWhiteSpace(c)).ToArray())).ToArray();

    private static string[] Guias(IRenderedFragment t) => t.FindAll("tr[data-linha]").Select(l => l.GetAttribute("data-guia-numero")!).ToArray();

    private static void Escolher(IRenderedFragment t, string numero)
    {
        NaFila(t, () => t.Find($"tr[data-guia-numero='{numero}']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-dados-da-glosa]").Count == 1);
    }

    [Fact]
    public void Abre_no_que_e_da_clinica_com_os_numeros_do_prototipo_e_a_etapa_de_cada_recurso()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Glosas e recursos");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Glosado em novembro", "Em recurso", "Recuperado em 2026", "Prazo vencendo");
        t.Find("[data-numero=mes]").TextContent.Should().Contain("120,75").And.Contain("2 guias");
        t.Find("[data-numero=recurso]").TextContent.Should().Contain("273,90").And.Contain("5 guias em 3 convênios", "a 139 conta só os R$ 21,07 que ainda estão em recurso");
        t.Find("[data-numero=recuperado]").TextContent.Should().Contain("57,08").And.Contain("73% do que foi recorrido");
        t.Find("[data-numero=vencendo] [data-conta]").TextContent.Should().Be("1");
        string.Join(' ', t.Find("[data-numero=vencendo] .indicador__apoio").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Should().Be("em até 5 dias · 1 já vencido");
        t.Find("[data-sem-prazo]").TextContent.Should().Contain("1 glosa a recorrer é de convênio sem prazo de recurso cadastrado");
        t.Find("[data-sem-prazo] a").GetAttribute("href").Should().Be("configuracao/convenios");

        Abas(t).Should().Equal("Paraagir3", "Aguardandooconvênio1", "Respondidas2", "Todas7");
        t.Find("#aba-agir").GetAttribute("aria-selected").Should().Be("true");
        Guias(t).Should().Equal("144", "143", "148");
        t.FindAll("tr[data-linha] .selo").Select(s => s.TextContent).Should().Equal("Venceu há 2 dias", "Vence em 3 dias", "Prazo não informado");
        t.FindAll("tr[data-linha] [data-etapa-texto]").Select(s => s.TextContent).Should().Equal("Glosa recebida", "Glosa recebida", "Recurso em preparo");
        t.FindAll("tr[data-linha] [data-passos]").Select(s => s.GetAttribute("data-passos")).Should().Equal("1", "1", "2");
        t.Find("tr[data-guia-numero='144']").TextContent.Should().Contain("Marta Coelho Dias").And.Contain("Convênio Fictício B · Falta o pedido médico").And.Contain("12,08").And.Contain("até 10/11/2026");
        t.Find("[data-total-da-lista]").TextContent.Should().Contain("198,48");

        NaFila(t, () => t.Find("#aba-aguardando").Click());
        Guias(t).Should().Equal("145");
        t.Find("tr[data-linha] .selo").TextContent.Should().Be("Aguardando o convênio");
        t.Find("tr[data-linha]").TextContent.Should().Contain("enviado em 09/11/2026");
        NaFila(t, () => t.Find("#aba-respondidas").Click());
        Guias(t).Should().Equal("139", "140");
        t.FindAll("tr[data-linha] .selo").Select(s => s.TextContent).Should().Equal("Recuperada em parte", "Recuperada");
        t.FindAll("tr[data-linha] [data-etapa-texto]").Select(s => s.TextContent).Should().Equal("Respondido: acatado em parte", "Respondido: acatado");
        NaFila(t, () => t.Find("#aba-todas").Click());
        Guias(t).Should().Equal("144", "143", "148", "145", "139", "140", "151");
        t.Find("tr[data-guia-numero='151']").TextContent.Should().Contain("Perda aprovada").And.Contain("em 31/10/2026");

        // O sistema não envia nada ao convênio: nenhum botão diz "Enviar recurso".
        t.Markup.Should().NotContain("Enviar recurso");
    }

    [Fact]
    public void Painel_mostra_a_trilha_do_recurso_os_valores_e_a_acao_do_passo_atual_no_pe()
    {
        var t = Abrir();
        Escolher(t, "143");
        Esperar(t, () => t.FindAll("[data-detalhe] [data-historico] li").Count > 0);
        t.Find("[data-detalhe-grande] .flutua__cab h2").TextContent.Should().Be("Paulo Sérgio Antunes");
        t.Find("[data-dados-da-glosa]").TextContent.Should().Contain("Cobrança em duplicidade").And.Contain("16/10/2026").And.Contain("15/11/2026");
        t.FindAll("[data-trilha-recurso] .etapa .etapa__rot").Select(e => e.TextContent).Should().Equal("Glosa recebida", "Recurso em preparo", "Enviado ao convênio", "Resposta do convênio");
        t.FindAll("[data-trilha-recurso] .etapa--espera").Select(e => e.GetAttribute("data-id")).Should().Equal("preparo");
        t.FindAll("[data-trilha-recurso] [data-acao-trilha]").Should().BeEmpty("a ação do passo fica no pé, uma vez só");
        var principal = t.FindAll("[data-detalhe-grande] .botao--principal").Should().ContainSingle().Subject;
        principal.TextContent.Should().Be("Preparar recurso");
        t.Find("[data-acao=perda]").ClassList.Should().NotContain("botao--principal");
        t.Find("[data-acao=abrir-guia]").GetAttribute("href").Should().Be($"faturamento/guias?guia={t.Find("tr[data-guia-numero='143']").GetAttribute("data-linha")}");

        Escolher(t, "148");
        Esperar(t, () => t.Find("[data-detalhe-grande] .flutua__cab h2").TextContent == "Vera Lúcia Pacheco");
        t.Find("[data-prazo-do-recurso]").TextContent.Should().Be("Não informado no cadastro do convênio", "sem prazo cadastrado, a tela não inventa um");
        t.Find("[data-justificativa]").TextContent.Should().StartWith("O valor cobrado é o da tabela vigente");
        t.Find("[data-detalhe-grande] .botao--principal").TextContent.Should().Be("Registrar envio");
        t.FindAll("[data-acao=reescrever]").Should().ContainSingle();

        NaFila(t, () => t.Find("#aba-aguardando").Click());
        Escolher(t, "145");
        t.Find("[data-protocolo]").TextContent.Should().Be("4820-R-02077, em 09/11/2026");
        t.Find("[data-detalhe-grande] .botao--principal").TextContent.Should().Be("Registrar resposta");
        t.FindAll("[data-acao=perda]").Should().BeEmpty("recurso enviado e sem resposta não se dá como perda");

        NaFila(t, () => t.Find("#aba-respondidas").Click());
        Escolher(t, "139");
        t.Find("[data-recuperado]").TextContent.Should().Be(Formato.Dinheiro(21.08m));
        t.FindAll("[data-detalhe-grande] .botao--principal").Should().BeEmpty("respondido: a clínica não tem passo de recurso; só a gestora decide o resto");
        t.Find("[data-acao=perda]").TextContent.Should().Be("Dar como perda");
        t.FindAll("[data-trilha-recurso] .etapa--feita").Should().HaveCount(4);

        Escolher(t, "140");
        t.FindAll("[data-acao=perda]").Should().BeEmpty("guia paga não tem perda");
        t.FindAll("[data-detalhe-grande] .botao--principal").Should().BeEmpty();

        NaFila(t, () => t.Find("#aba-todas").Click());
        Escolher(t, "151");
        Esperar(t, () => t.FindAll("[data-motivo-da-perda]").Count == 1);
        t.Find("[data-dados-da-glosa]").TextContent.Should().Contain("O prazo de envio da operadora já tinha passado").And.Contain("Marina Albuquerque, em 31/10/2026");
        t.FindAll("[data-acao=perda]").Should().BeEmpty("perda já dada não se dá de novo");
    }

    [Fact]
    public async Task Recurso_anda_pelos_tres_passos_em_modal_com_recusa_junto_do_campo()
    {
        var t = Abrir();
        var banco = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = banco.Guias.Single(g => g.Numero == 143);

        // 1. Preparar: justificativa obrigatória; o texto conta os caracteres e diz que nada vai ao convênio.
        Escolher(t, "143");
        NaFila(t, () => t.Find("[data-acao=preparar]").Click());
        // Nunca pop-out sobre pop-out: o passo abre NO LUGAR do detalhe grande (um só .sobreposto).
        var modal = t.Find(".sobreposto [data-no-lugar=recurso]");
        t.FindAll(".sobreposto").Should().ContainSingle();
        modal.TextContent.Should().Contain("Preparar o recurso").And.Contain("Paulo Sérgio Antunes, guia 143");
        t.Find("[data-contador]").TextContent.Should().Contain("0 de 500 caracteres").And.Contain("o sistema não envia");
        NaFila(t, () => t.Find("[data-acao=confirmar-passo]").Click());
        Esperar(t, () => t.FindAll("#rec-justificativa-erro").Count == 1);
        t.Find("#rec-justificativa-erro").TextContent.Should().Be("Escreva a justificativa do recurso (o que vai no portal do convênio).");
        banco.Recursos.ContainsKey(guia.Id).Should().BeFalse("recusa não grava nada");
        NaFila(t, () => t.Find("#rec-justificativa").Input("A consulta foi cobrada uma vez só: segue o comprovante no portal."));
        NaFila(t, () => t.Find("[data-acao=confirmar-passo]").Click());
        Esperar(t, () => t.FindAll("[data-acao=confirmar-passo]").Count == 0);
        banco.Recursos[guia.Id].Etapa.Should().Be(EtapaDoRecurso.EmPreparo);
        Services.GetRequiredService<Notificacoes>().Itens[^1].Texto.Should().Be("Recurso preparado. Guia 143, Paulo Sérgio Antunes.");
        Esperar(t, () => t.FindAll("[data-detalhe-grande] .botao--principal").Count == 1 && t.Find("[data-detalhe-grande] .botao--principal").TextContent == "Registrar envio");

        // 2. Registrar envio: data (hoje, preenchida) e protocolo copiado do portal.
        NaFila(t, () => t.Find("[data-acao=envio]").Click());
        t.Find("#rec-data").GetAttribute("value").Should().Be("12/11/2026", "o sistema preenche o que sabe");
        NaFila(t, () => t.Find("[data-acao=confirmar-passo]").Click());
        Esperar(t, () => t.FindAll("#rec-protocolo-erro").Count == 1);
        t.Find("#rec-protocolo-erro").TextContent.Should().Be("Informe o protocolo que o portal do convênio deu ao recurso.");
        NaFila(t, () => t.Find("#rec-protocolo").Input("4820-R-03001"));
        NaFila(t, () => t.Find("[data-acao=confirmar-passo]").Click());
        Esperar(t, () => t.FindAll("[data-acao=confirmar-passo]").Count == 0);
        Esperar(t, () => Abas(t).SequenceEqual(["Paraagir2", "Aguardandooconvênio2", "Respondidas2", "Todas7"]));
        t.FindAll("[data-detalhe]").Should().BeEmpty("a guia saiu da aba Para agir: o painel não fica preso a ela");
        (await Services.GetRequiredService<IContagensDoMenu>().LerAsync())["glosas"].Should().Be(1, "recurso enviado cumpriu o prazo: não pede mais ação");

        // 3. Registrar resposta: em parte pede o valor; o que volta ao a receber está em frase antes do clique.
        NaFila(t, () => t.Find("#aba-aguardando").Click());
        Escolher(t, "143");
        NaFila(t, () => t.Find("[data-acao=resposta]").Click());
        NaFila(t, () => t.Find("[data-acao=confirmar-passo]").Click());
        Esperar(t, () => t.FindAll("#rec-resultado-erro").Count == 1);
        t.Find("#rec-resultado-erro").TextContent.Should().Be("Escolha a resposta do convênio.");
        NaFila(t, () => t.Find("#rec-resultado").Change(nameof(ResultadoDoRecurso.AcatadoEmParte)));
        NaFila(t, () => t.Find("#rec-valor").Change("150,00"));
        NaFila(t, () => t.Find("[data-acao=confirmar-passo]").Click());
        Esperar(t, () => t.FindAll("#rec-valor-erro").Count == 1);
        t.Find("#rec-valor-erro").TextContent.Should().Contain("menos que a glosa");
        NaFila(t, () => t.Find("#rec-valor").Change("80,00"));
        t.Find("[data-frase-da-resposta]").TextContent.Should().Be($"{Formato.Dinheiro(80m)} voltam ao a receber do convênio; {Formato.Dinheiro(40m)} continuam em recurso até a gestora decidir.");
        NaFila(t, () => t.Find("[data-acao=confirmar-passo]").Click());
        Esperar(t, () => t.FindAll("[data-acao=confirmar-passo]").Count == 0);
        (guia.Situacao, guia.ValorRecuperado, guia.GlosaEmAberto).Should().Be((SituacaoDaGuia.EmRecurso, 80m, 40m));
        Esperar(t, () => Abas(t).SequenceEqual(["Paraagir2", "Aguardandooconvênio1", "Respondidas3", "Todas7"]));
        t.Markup.Should().NotContain("Enviar recurso");
    }

    [Fact]
    public async Task Dar_como_perda_pede_confirmacao_em_modal_com_motivo_e_tira_a_guia_do_recurso()
    {
        var t = Abrir();
        Escolher(t, "144");
        t.FindAll(".modal--dialogo").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-acao=perda]").Click());
        var modal = t.FindAll(".sobreposto [role=alertdialog]")[^1]; // por cima do detalhe grande
        modal.ClassList.Should().Contain("modal--dialogo", "ação sem volta abre em modal de confirmação, nunca em pop-out");
        modal.TextContent.Should().Contain("Dar a glosa como perda?").And.Contain("Marta Coelho Dias, guia 144").And.Contain("12,08").And.Contain("O a receber não muda").And.Contain("Não tem volta.");

        NaFila(t, () => t.Find("[data-acao=confirmar-perda]").Click());
        Esperar(t, () => t.FindAll("#perda-motivo-erro").Count == 1);
        t.Find("#perda-motivo-erro").TextContent.Should().Be("Diga por que a glosa vai ser dada como perda.");
        Abas(t).Should().Equal(["Paraagir3", "Aguardandooconvênio1", "Respondidas2", "Todas7"], "recusa não grava nada");

        NaFila(t, () => t.Find("#perda-motivo").Input("Pedido médico não foi localizado"));
        NaFila(t, () => t.Find("[data-acao=confirmar-perda]").Click());
        Esperar(t, () => Abas(t).SequenceEqual(["Paraagir2", "Aguardandooconvênio1", "Respondidas2", "Todas7"]));
        t.FindAll(".sobreposto").Should().BeEmpty();
        Guias(t).Should().Equal("143", "148");
        t.FindAll("[data-detalhe]").Should().BeEmpty("a guia saiu da aba: o painel não fica preso a ela");
        Services.GetRequiredService<Notificacoes>().Itens[^1].Texto.Should().StartWith("Glosa dada como perda. Guia 144");

        var banco = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = banco.Guias.Single(g => g.Numero == 144);
        (guia.Situacao, guia.MotivoDaPerda, guia.PerdaAprovadaPorNome).Should().Be((SituacaoDaGuia.Perda, "Pedido médico não foi localizado", BancoDaPrevia.Usuaria));
        (await Services.GetRequiredService<IContagensDoMenu>().LerAsync())["glosas"].Should().Be(1, "o contador do menu: na vez da clínica com prazo vencendo ou vencido");

        // Cancelar fecha o modal sem gravar.
        Escolher(t, "143");
        NaFila(t, () => t.Find("[data-acao=perda]").Click());
        NaFila(t, () => t.FindAll(".sobreposto .flutua__pe button").First(b => b.TextContent.Trim() == "Cancelar").Click());
        t.FindAll(".modal--dialogo").Should().BeEmpty("cancelar fecha só a confirmação; o detalhe grande continua");
        banco.Guias.Single(g => g.Numero == 143).Situacao.Should().Be(SituacaoDaGuia.EmRecurso);
    }
}

public class GlosasSoLeituraTests : ContextoDasTelas
{
    [Fact]
    public void Quem_so_ve_o_faturamento_ve_o_recurso_sem_os_botoes_dos_passos_nem_a_perda()
    {
        Services.AddScoped<IUsuarioAtual, SoVeOFaturamento>();
        var t = RenderComponent<Glosas>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == 3);
        NaFila(t, () => t.Find("tr[data-guia-numero='143']").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-dados-da-glosa]").Count == 1);
        t.FindAll("[data-acao=perda]").Should().BeEmpty();
        t.FindAll("[data-detalhe-grande] .botao--principal").Should().BeEmpty("preparar e registrar o recurso pede Faturamento.Baixar");
        t.Find("[data-so-gestora]").TextContent.Should().Be("Dar uma glosa como perda pede a aprovação da gestora.");
        t.FindAll("[data-trilha-recurso] .etapa__selo").Select(s => s.TextContent).Should().NotContain("Precisa de você", "quem não pode agir não é chamado a agir");
    }
}

/// <summary>A entrada manual de glosa na frase de pagamento de Guias: valor menor pede o motivo e leva a guia para recurso.</summary>
public class GlosaNaTelaGuiasTests : ContextoDasTelas
{
    [Fact]
    public async Task Pagamento_menor_que_a_guia_pede_o_motivo_junto_do_campo_e_a_guia_vai_para_recurso()
    {
        var t = RenderComponent<Guias>();
        Esperar(t, () => t.FindAll("li[data-guia]").Count > 0);
        NaFila(t, () => t.Find("li[data-guia-numero='146'] .titulo__nome").Click());
        Esperar(t, () => t.FindAll("[data-frase-pagamento]").Count == 1);
        t.FindAll("[data-motivo-da-glosa]").Should().BeEmpty("com o valor inteiro não há glosa nem motivo a pedir");
        t.Find("[data-acao=confirmar-pagamento]").TextContent.Should().Be("Registrar pagamento");

        NaFila(t, () => t.Find("#pg-valor").Change("200,00"));
        t.Find("#pg-motivo").Should().NotBeNull();
        t.Find("[data-frase-pagamento]").ParentElement!.TextContent.Should().Contain($"Faltam {Formato.Dinheiro(17.40m)}: a guia vai para recurso.");
        t.Find("[data-acao=confirmar-pagamento]").TextContent.Should().Be("Registrar pagamento com glosa", "a tela diz o que o clique faz");

        NaFila(t, () => t.Find("[data-acao=confirmar-pagamento]").Click());
        Esperar(t, () => t.FindAll("#pg-motivo-erro").Count == 1);
        t.Find("#pg-motivo-erro").TextContent.Should().Be("Informe o motivo da glosa (está no demonstrativo da operadora).");
        t.FindAll("[data-detalhe] p.erro-msg[role=alert]").Should().BeEmpty("o erro do motivo fica junto do campo, uma vez só");
        var banco = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var guia = banco.Guias.Single(g => g.Numero == 146);
        guia.Situacao.Should().Be(SituacaoDaGuia.Baixada, "recusa não grava nada");

        NaFila(t, () => t.Find("#pg-motivo").Input("Sessão além da quantidade autorizada"));
        NaFila(t, () => t.Find("[data-acao=confirmar-pagamento]").Click());
        ResponderSim(t);
        Esperar(t, () => guia.Situacao == SituacaoDaGuia.EmRecurso && t.FindAll("[data-frase-pagamento]").Count == 0);
        Services.GetRequiredService<Notificacoes>().Itens[^1].Texto.Should().Be($"Glosa de {Formato.Dinheiro(17.40m)} registrada: a guia foi para recurso.");
        (guia.ValorPago, guia.ValorGlosado, guia.MotivoDaGlosa, guia.RetornoEm).Should().Be((200m, 17.40m, "Sessão além da quantidade autorizada", new DateOnly(2026, 11, 12)));
        banco.Historico[guia.Id][^1].Should().Match<CDML.Aplicacao.Financeiro.EventoDoHistorico>(e => e.Frase.Contains("glosada em") && e.Motivo == "Sessão além da quantidade autorizada");

        // A glosa lançada aparece em Glosas e recursos, com o prazo do convênio A (30 dias).
        var fila = await Services.GetRequiredService<IGlosasNaTela>().ListarAsync();
        fila.Itens.Single(l => l.Numero == 146).Should().Match<LinhaDeGlosa>(l => l.ValorGlosado == 17.40m && l.PrazoDoRecurso == new DateOnly(2026, 12, 12) && !l.PedeAcao);
    }
}
