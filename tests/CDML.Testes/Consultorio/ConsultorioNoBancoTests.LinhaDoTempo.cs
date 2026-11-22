using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// A linha do tempo única no PostgreSQL (dono, 22/11/2026): o histórico do consultório (uma fonte só) traz a falta, a avaliação do
/// mapa do corpo e o atendimento finalizado marcado; quem não lê o prontuário vê a consulta e a falta, nunca o mapa; e a leitura
/// entra em "Quem leu o prontuário".
/// </summary>
public partial class ConsultorioNoBancoTests
{
    [FatoComBanco]
    public async Task O_historico_traz_falta_e_mapa_do_corpo_e_respeita_o_prontuario()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("pulmoes", "Sibilos difusos.", LadoDoCorpo.Ambos, EstadoDaRegiao.Alterado, "Broncodilatador."))).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(id, Evolucao())).Sucesso.Should().BeTrue();

        Recepcao(c);
        var falta = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        a.Relogio.Hoje = Hoje.AddDays(2);
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();

        Dra(c);
        var leiturasAntes = await a.Banco().Set<LeituraDoProntuario>().CountAsync();
        var h = (await Leituras(a).HistoricoAsync(c.Paciente))!;
        h.Itens.Single(i => i.Tipo == TipoNoHistorico.Atendimento).EmAberto.Should().BeFalse("finalizado: é com ele que o O que mudou compara");
        h.Itens.Single(i => i.Tipo == TipoNoHistorico.AvaliacaoNoMapa).Should().Match<ItemDoHistorico>(i =>
            i.Titulo == "Mapa do corpo: Pulmões" && i.Detalhe == "Sibilos difusos." && i.AtendimentoId == id);
        h.Itens.Single(i => i.Tipo == TipoNoHistorico.Falta).Titulo.Should().StartWith("Faltou: Consulta com");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync()).Should().Be(leiturasAntes + 1, "a leitura do histórico entra em Quem leu o prontuário");

        Recepcao(c);
        var adm = (await Leituras(a).HistoricoAsync(c.Paciente))!;
        adm.Itens.Select(i => i.Tipo).Should().BeEquivalentTo([TipoNoHistorico.Atendimento, TipoNoHistorico.Falta], "a falta é administrativa; o mapa é do prontuário");
        adm.Itens.Should().OnlyContain(i => i.Tipo == TipoNoHistorico.Falta || i.Detalhe == null);
    }
}
