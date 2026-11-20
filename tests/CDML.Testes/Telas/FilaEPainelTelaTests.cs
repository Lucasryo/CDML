using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A fila do dia, a chamada, o painel da TV, as salas e a ficha completa sobre a prévia (o motor de verdade sobre dados
/// fictícios; hoje é quinta, 12/11/2026, 10h). A regra é do motor (FilaEFichaNoBancoTests, RegrasDaFilaTests); aqui, o que a
/// tela promete: o painel nunca mostra nome completo nem profissional, a fila mostra a vez e a prioridade, nenhum valor.
/// </summary>
public class FilaEPainelTelaTests : ContextoDasTelas
{
    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto)
        where T : IComponent
    {
        var t = RenderComponent<T>();
        Esperar(t, () => pronto(t));
        return t;
    }

    [Fact]
    public void O_painel_da_tv_mostra_so_o_primeiro_nome_com_a_inicial_e_a_sala_a_ultima_em_destaque()
    {
        var t = Abrir<PainelDeChamadaTv>(x => x.FindAll("[data-ultima]").Count == 1);
        t.Find("[data-nome]").TextContent.Should().Be("Nair A.", "a última chamada (Nair Fontes Abreu, há 2 min) vai em destaque");
        t.Find("[data-sala]").TextContent.Should().Contain("Sala de exames");
        t.FindAll("[data-anterior]").Should().HaveCountGreaterThan(2);
        t.Markup.Should().NotContain("Nair Fontes Abreu", "LGPD: nunca o nome completo")
            .And.NotContain("Dr. Caio").And.NotContain("Dra. Lívia").And.NotContain("Ultrassonografia", "nem profissional nem especialidade")
            .And.NotContain("R$");
        t.Find("[data-som-desligado]").TextContent.Should().Contain("Ligar som do painel", "o som só liga depois de um toque (os navegadores bloqueiam som automático)");
        t.FindAll("[data-acao=ligar-som]").Should().ContainSingle("o botão grande aparece enquanto o som não está ligado");
        t.FindAll("nav, .trilho").Should().BeEmpty("tela cheia, sem menu");
    }

    [Fact]
    public void A_fila_mostra_o_agora_a_vez_de_cada_um_a_prioridade_e_o_chamar_como_acao_principal()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("[data-agora-bloco]").Should().BeEmpty("o agora fica em pop-outs dos números: a fila não desce (layout fixo)");
        foreach (var (gatilho, bloco) in new[] { ("[data-indicador-abre=proximos]", "proximos"), ("[data-indicador-abre=esperando]", "esperando"), ("[data-acao=pede-acao]", "avisos") })
        {
            NaFila(t, () => t.Find(gatilho).Click());
            Esperar(t, () => t.FindAll("[data-agora-bloco]").Count == 1);
            t.Find("[data-agora-bloco]").GetAttribute("data-agora-bloco").Should().Be(bloco, "um pop-out por vez");
        }
        NaFila(t, () => t.Find("[data-indicador-abre=esperando]").Click());
        Esperar(t, () => t.FindAll("[data-agora-bloco=esperando]").Count == 1);
        t.Find("[data-agora-bloco=esperando]").TextContent.Should().Contain("Rui Valadares Neto", "quem chegou às 9h31 espera há mais tempo");
        NaFila(t, () => t.FindAll("[data-agora-bloco=esperando] [data-agora-item]").First(i => i.TextContent.Contains("Rui Valadares Neto", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-agora-bloco]").Count == 0 && t.FindAll("[data-detalhe-grande] [data-acao=chamar]").Count == 1);
        t.Find("[data-detalhe-grande]").TextContent.Should().Contain("Rui Valadares Neto", "o clique no pop-out abre o paciente na fila e fecha o pop-out");

        NaFila(t, () => t.FindAll(".segmentado--abas [role=tab]").First(a => a.TextContent.StartsWith("Na clínica", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-vez]").Count > 0);
        var linhas = t.FindAll("tr[data-linha]");
        var bento = linhas.First(l => l.TextContent.Contains("Bento Arruda Lins", StringComparison.Ordinal));
        bento.QuerySelector("[data-vez]")!.TextContent.Should().Be("1º", "80+ e já na vez: primeiro da fila da Dra. Lívia");
        bento.QuerySelector("[data-selo-prioridade]")!.TextContent.Should().Contain("80+");
        linhas.First(l => l.TextContent.Contains("Cecília Duarte Moura", StringComparison.Ordinal)).TextContent.Should().Contain("Gestante");
        linhas.Should().Contain(l => l.TextContent.Contains("sem horário", StringComparison.Ordinal), "o atendimento por ordem de chegada aparece na fila");

        NaFila(t, () => bento.Click());
        Esperar(t, () => t.FindAll("[data-acao=chamar]").Count == 1);
        t.Find("[data-acao=chamar]").ClassList.Should().Contain("botao--principal", "quem chegou e não foi chamado: chamar é o passo principal");
        t.Find("#ch-sala").TextContent.Should().Contain("Consultório 1", "a sala padrão da Dra. Lívia já vem escolhida");
        NaFila(t, () => t.Find("[data-acao=chamar]").Click());
        var notificacoes = Services.GetRequiredService<Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.StartsWith("Bento L. chamado(a) para Consultório 1", StringComparison.Ordinal)));
        t.FindAll("tr[data-linha]").Where(l => !l.TextContent.Contains("Particular", StringComparison.Ordinal))
            .All(l => !l.TextContent.Contains("R$", StringComparison.Ordinal)).Should().BeTrue("convênio nunca mostra valor (dono, 20/11: só o particular mostra o a receber)");
    }

    [Fact]
    public void Chegou_sem_horario_oferece_o_pre_cadastro_rapido_e_so_os_profissionais_por_ordem_de_chegada()
    {
        var t = Abrir<RecepcaoDoDia>(x => x.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=sem-horario]").Click());
        Esperar(t, () => t.FindAll("#sh-profissional").Count == 1);
        // Telas grandes: o formulário abre no pop-out grande de ação, com miniatura, não no painel lateral estreito.
        t.Find("[data-flutuante=sem-horario]").ClassList.Should().Contain("modal--acao").And.Contain("modal--detalhe");
        t.FindAll("[data-flutuante=sem-horario] .flutua__miniatura").Should().ContainSingle();
        t.Find("#sh-profissional").TextContent.Should().Contain("Dr. Caio Bittencourt", "o único que atende por ordem de chegada já vem escolhido");
        NaFila(t, () => t.Find("#sh-profissional").Click());
        t.FindAll("[data-escolha-popout=sh-profissional] [data-opcao]").Select(o => o.QuerySelector(".campo-escolha__rotulo")!.TextContent).Should().Equal(["Dr. Caio Bittencourt"], "só quem atende por ordem de chegada");
        NaFila(t, () => t.Find("[data-escolha-popout=sh-profissional] [data-opcao]").Click());
        NaFila(t, () => t.Find("[data-acao=pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("#pc-nome").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-pre-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-erro-campo]").Count > 0);
        t.Markup.Should().Contain("Informe o nome completo", "erro junto do campo, em português de clínica");
    }

    [Fact]
    public void Salas_e_painel_mostra_a_sala_padrao_de_cada_profissional_e_quem_atende_por_ordem_de_chegada()
    {
        var t = Abrir<SalasEPainel>(x => x.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Salas ativas", "Com sala padrão", "Por ordem de chegada", "Alerta de espera");
        t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Dr. Caio Bittencourt", StringComparison.Ordinal)).TextContent
            .Should().Contain("Por ordem de chegada").And.Contain("Sala de exames");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle();
    }

    [Fact]
    public void A_ficha_traz_historico_faltas_contatos_declaracoes_e_a_autorizacao_so_com_senha_ou_sem()
    {
        var t = Abrir<Pacientes>(x => x.FindAll("tr[data-linha]").Count > 0);
        // A prévia tem duas Helenas iguais na lista (nome e nascimento): a do histórico e o pré-cadastro duplicado, que espera a
        // mescla. As duas nascem no mesmo instante e a lista paginada desempata pelo Id, então a ordem entre elas muda a cada
        // execução. A recepção acha a certa como no balcão: pela carteirinha, que só a do histórico tem.
        NaFila(t, () => t.Find("#pa-busca").Input("AUR-0042-7781"));
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == 1);
        NaFila(t, () => t.Find("tr[data-linha]").Click());
        Esperar(t, () => t.FindAll("[data-contatos] [data-contato]").Count > 0);
        t.Find("[data-faltas]").TextContent.Should().Be("1 falta");
        t.FindAll("[data-declaracao]").Should().ContainSingle();
        t.FindAll("[data-guia-da-ficha]").Select(g => g.TextContent).Should().Contain(g => g.Contains("Com senha", StringComparison.Ordinal))
            .And.Contain(g => g.Contains("Sem senha", StringComparison.Ordinal));
        t.Markup.Should().NotContain("R$");
    }

    [Fact]
    public void A_mescla_toma_o_lugar_do_detalhe_do_paciente_e_o_detalhe_volta_ao_fechar()
    {
        var t = Abrir<Pacientes>(x => x.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.Find("#pa-busca").Input("AUR-0042-7781"));
        Esperar(t, () => t.FindAll("tr[data-linha]").Count == 1);
        NaFila(t, () => t.Find("tr[data-linha]").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=mesclar]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe-grande] [data-acao=mesclar]").Click());
        // Um pop-out grande por vez: a mescla não abre por cima do detalhe.
        Esperar(t, () => t.FindAll("[data-flutuante=mescla] .flutua__cab").Count == 1);
        t.FindAll("[data-detalhe-grande] [data-detalhe]").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-flutuante=mescla] .flutua__fechar button").Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-acao=mesclar]").Count == 1);
    }
}
