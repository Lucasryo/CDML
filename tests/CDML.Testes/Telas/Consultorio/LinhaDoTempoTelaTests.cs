using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Clinico;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// A linha do tempo única e o "O que mudou" na tela (dono, 22/11/2026), com dados fictícios: o fio filtra por tipo e abre cada item
/// no pop-out grande (a folha A4 do documento); quem não lê o prontuário vê só consultas e faltas, sem conteúdo clínico; dentro do
/// atendimento o item abre no lugar (um pop-out por vez); o cartão some sem novidade; a ficha troca "Evoluções" por "Linha do tempo".
/// </summary>
public class LinhaDoTempoTelaTests : ContextoDasTelas
{
    private static readonly DateTimeOffset Base = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Paciente = Guid.NewGuid();
    private static readonly Guid Anterior = Guid.NewGuid();

    private static HistoricoDoPaciente Historico(bool prontuario) => new(Paciente, "Paciente Exemplo", prontuario, null,
    [
        new(TipoNoHistorico.Falta, Guid.NewGuid(), null, Base.AddDays(-2), "Faltou: Consulta com Dra. Ana Exemplo", "10/11/2026 às 09:00", "Dra. Ana Exemplo"),
        new(TipoNoHistorico.Prescricao, Guid.NewGuid(), null, Base.AddDays(-5), "Prescrição (1 item)", "Amoxicilina 500 mg", "Dr. Bruno Exemplo"),
        new(TipoNoHistorico.Atendimento, Guid.NewGuid(), Anterior, Base.AddDays(-40), "Consulta com Dra. Ana Exemplo", null, "Dra. Ana Exemplo"),
    ]);

    [Fact]
    public void O_fio_filtra_por_tipo_e_o_documento_abre_no_pop_out_grande_com_a_folha_A4()
    {
        VerComoProfissional();
        var t = RenderComponent<LinhaDoTempoDoPaciente>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.Historico, Historico(true)).Add(x => x.Id, "t"));
        t.FindAll("[data-item-linha]").Should().HaveCount(3);
        t.Find("[data-contagem-linha]").TextContent.Should().Be("3 itens");
        t.FindAll("[data-linha-restrita]").Should().BeEmpty();

        EscolherNoChip(t, "t-tipo", "Faltas");
        Esperar(t, () => t.FindAll("[data-item-linha]").Count == 1);
        t.Find("[data-item-linha]").GetAttribute("data-item-linha").Should().Be("Falta");

        EscolherNoChip(t, "t-tipo", "Receitas");
        NaFila(t, () => t.Find("[data-item-linha] button").Click());
        Esperar(t, () => t.FindAll("[data-item-aberto] [data-detalhe-item]").Count == 1);
        t.Find("[data-detalhe-item]").TextContent.Should().Be("Amoxicilina 500 mg");
        t.Find("[data-acao=folha-a4]").GetAttribute("href").Should().Contain("consultorio/imprimir/documento/").And.Contain("doc=receita");
    }

    [Fact]
    public void Quem_nao_le_o_prontuario_ve_so_consulta_e_falta_sem_conteudo_clinico()
    {
        VerComoMaster();
        var adm = new HistoricoDoPaciente(Paciente, "Paciente Exemplo", false, null, Historico(true).Itens.Where(i => i.Tipo != TipoNoHistorico.Prescricao).ToList());
        var t = RenderComponent<LinhaDoTempoDoPaciente>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.Historico, adm).Add(x => x.Id, "t"));
        t.FindAll("[data-linha-restrita]").Should().ContainSingle();
        NaFila(t, () => t.FindAll("[data-item-linha] button")[^1].Click());
        Esperar(t, () => t.FindAll("[data-item-restrito]").Count == 1);
        t.FindAll("[data-acao=folha-a4]").Should().BeEmpty("sem prontuário, nada de folha clínica");
    }

    [Fact]
    public void Dentro_do_atendimento_o_item_abre_no_lugar_e_volta_para_a_linha()
    {
        VerComoProfissional();
        var t = RenderComponent<LinhaDoTempoDoPaciente>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.Historico, Historico(true)).Add(x => x.Id, "t")
            .Add(x => x.DetalheNoLugar, true));
        NaFila(t, () => t.FindAll("[data-item-linha] button")[1].Click());
        Esperar(t, () => t.FindAll("[data-acao=voltar-a-linha]").Count == 1);
        t.FindAll("[data-item-linha]").Should().BeEmpty("o item ocupa o lugar da lista: nada de pop-out sobre pop-out");
        t.FindAll(".sobreposto [data-item-aberto]").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-acao=voltar-a-linha]").Click());
        Esperar(t, () => t.FindAll("[data-item-linha]").Count == 3);
    }

    [Fact]
    public void A_evolucao_pode_abrir_pelo_caminho_das_evolucoes_anteriores_e_as_ferramentas_ficam_ao_lado_dos_filtros()
    {
        VerComoProfissional();
        Guid? aberta = null;
        var t = RenderComponent<LinhaDoTempoDoPaciente>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.Historico, Historico(true)).Add(x => x.Id, "t")
            .Add(x => x.OnAbrirEvolucao, (Guid id) => aberta = id)
            .Add(x => x.Ferramentas, (RenderFragment)(b => { b.OpenElement(0, "button"); b.AddAttribute(1, "data-ferramenta", "ver-e-comparar"); b.CloseElement(); })));
        t.FindAll("[data-filtros-linha] [data-ferramenta=ver-e-comparar]").Should().ContainSingle();
        NaFila(t, () => t.FindAll("[data-item-linha=Atendimento] button")[0].Click());
        aberta.Should().Be(Anterior, "a consulta abre no pop-out das evoluções anteriores, pelo AtendimentoId");
        t.FindAll(".sobreposto [data-item-aberto]").Should().BeEmpty();
    }

    [Fact]
    public void O_cartao_some_sem_novidade_e_mostra_o_que_mudou()
    {
        VerComoProfissional();
        var agora = Guid.NewGuid();
        var semNada = new HistoricoDoPaciente(Paciente, "Paciente Exemplo", true, null,
            [new(TipoNoHistorico.Atendimento, Guid.NewGuid(), Anterior, Base.AddDays(-40), "Consulta com Dra. Ana Exemplo", null, "Dra. Ana Exemplo")]);
        var t = RenderComponent<OQueMudouNoAtendimento>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.AtendimentoId, agora).Add(x => x.Historico, semNada));
        t.FindAll("[data-o-que-mudou]").Should().BeEmpty("nada novo: o cartão some");

        var verTudo = 0;
        var c = RenderComponent<OQueMudouNoAtendimento>(p => p.Add(x => x.PacienteId, Paciente).Add(x => x.AtendimentoId, agora).Add(x => x.Historico, Historico(true))
            .Add(x => x.OnVerTudo, () => verTudo++));
        Esperar(c, () => c.FindAll("[data-o-que-mudou]").Count == 1);
        c.Find("[data-desde]").TextContent.Should().Contain("com Dra. Ana Exemplo");
        c.Find("[data-mudou=documentos]").TextContent.Should().Contain("Prescrição (1 item)");
        c.Find("[data-mudou=remedios]").TextContent.Should().Contain("Amoxicilina 500 mg");
        c.Find("[data-mudou=faltas]").TextContent.Should().Contain("1").And.Contain("falta");
        NaFila(c, () => c.Find("[data-acao=ver-tudo]").Click());
        verTudo.Should().Be(1);
    }

    [Fact]
    public async Task A_ficha_troca_evolucoes_por_linha_do_tempo()
    {
        VerComoMaster();
        var crm = await Services.GetRequiredService<CDML.Web.Contratos.ICrmNaTela>().PainelAsync();
        var pid = crm.Contatos.First(c => c.PacienteId is not null).PacienteId!.Value;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pacientes/{pid}?aba=evolucoes");
        var f = RenderComponent<FichaCompleta>(x => x.Add(p => p.Id, pid));
        Esperar(f, () => f.FindAll("[data-linha-do-tempo]").Count == 1);
        f.FindAll("[role=tab]").Select(a => a.TextContent).Should().Contain(x => x.StartsWith("Linha do tempo", StringComparison.Ordinal))
            .And.NotContain(x => x.StartsWith("Evoluções", StringComparison.Ordinal), "um fio só, sem duplicar");
        // A junção com as evoluções (22/11/2026): as ferramentas delas ficam ao lado dos filtros da linha do tempo.
        f.FindAll("[data-linha-do-tempo] [data-acao=ver-evolucoes]").Should().ContainSingle();
        f.FindAll("[data-linha-do-tempo] [data-acao=imprimir-evolucoes-da-ficha]").Should().ContainSingle();
    }
}
