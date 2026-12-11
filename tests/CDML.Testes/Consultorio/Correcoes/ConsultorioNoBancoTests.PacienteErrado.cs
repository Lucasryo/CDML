using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v118 (A7, docs/decisoes/registro-no-paciente-errado.md) no banco de verdade: o registro finalizado escrito no paciente errado.
/// Quem atendeu marca com motivo; o conteúdo fica lacrado, sai do prontuário (atendimento, histórico e evoluções anteriores) e vai,
/// se escolhido, para o atendimento do paciente certo no mesmo dia: na evolução, se aberto; como adendo, se finalizado. A trilha leva
/// o motivo, nunca o texto clínico. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private const string TextoErrado = "Paciente refere tosse seca há 5 dias. Ausculta limpa. Orientado.";

    /// <summary>Um segundo paciente (o "certo"), com chegada às <paramref name="hora"/> com a Dra. Ana.</summary>
    private static async Task<(Guid Paciente, Guid Agendamento)> OutroPacienteChegouAsync(Cenario c, int hora)
    {
        Recepcao(c);
        var p = await c.A.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Otávio Exemplo Brandão", null, new DateOnly(1985, 3, 14), null,
            SexoDoPaciente.Masculino, "(11) 90000-0071", null, null, null, false, false, false, null, null, null, null, null, null));
        p.Sucesso.Should().BeTrue(p.Mensagem);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(p.Valor, c.Profissional, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0071", null, null))).Sucesso.Should().BeTrue();
        return (p.Valor, marcado.Valor.AgendamentoId);
    }

    [FatoComBanco]
    public async Task A7_o_registro_no_paciente_errado_sai_do_prontuario_fica_lacrado_e_vai_para_a_evolucao_aberta_do_certo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var errado = await AtendidoAsync(c, 11, TextoErrado);
        (await Atos(a).AdicionarAdendoAsync(errado, "Em tempo: solicitado raio X de tórax.")).Sucesso.Should().BeTrue();
        var (certo, agCerto) = await OutroPacienteChegouAsync(c, 14);
        Dra(c);
        var aberto = (await Atos(a).IniciarAsync(agCerto)).Valor;

        var destinos = await Atos(a).DestinosDaCopiaAsync(errado);
        destinos.Sucesso.Should().BeTrue(destinos.Mensagem);
        destinos.Valor!.Should().ContainSingle().Which.Should().Be(new DestinoDaCopia(aberto, "Otávio Exemplo Brandão", new TimeOnly(14, 0), true));

        var r = await Atos(a).MarcarNoPacienteErradoAsync(errado, "Abri a ficha do paciente anterior.", aberto);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var banco = a.Banco();
        var at = await banco.Set<AtendimentoClinico>().SingleAsync(x => x.Id == errado);
        (at.NoPacienteErrado, at.Evolucao, at.Queixa, at.Cid, at.PacienteErradoPorNome, at.MotivoDoPacienteErrado)
            .Should().Be((true, null, null, null, "Dra. Ana Exemplo", "Abri a ficha do paciente anterior."));
        (await banco.Set<AdendoDaEvolucao>().CountAsync(x => x.AtendimentoId == errado)).Should().Be(0, "o adendo também saiu do prontuário");
        var lacre = await banco.Set<RegistroRetiradoDoProntuario>().SingleAsync();
        (lacre.AtendimentoId, lacre.PacienteId, lacre.CopiadoParaAtendimentoId).Should().Be((errado, c.Paciente, aberto));
        lacre.Conteudo.Should().Contain(TextoErrado).And.Contain("solicitado raio X").And.Contain("Dor de garganta").And.Contain("J02.9", "nada se apaga: o lacre guarda tudo");

        var doCerto = await banco.Set<AtendimentoClinico>().SingleAsync(x => x.Id == aberto);
        doCerto.PacienteId.Should().Be(certo);
        doCerto.Evolucao.Should().StartWith("Copiado do registro lançado por engano").And.Contain(TextoErrado).And.Contain("solicitado raio X");

        // As leituras escondem o texto e mostram a marca.
        var lido = await Leituras(a).AtendimentoAsync(errado);
        lido!.PacienteErrado.Should().NotBeNull();
        (lido.Evolucao, lido.Adendos.Count, lido.PodeMarcarPacienteErrado).Should().Be((null, 0, false));
        (await Evolucoes(a).DoPacienteAsync(c.Paciente)).Valor!.Itens.Should().NotContain(e => e.AtendimentoId == errado);

        // A trilha leva o motivo, nunca o texto clínico.
        var trilha = await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao.StartsWith("consultorio.") && (x.EntidadeId == errado || x.EntidadeId == aberto))
            .Select(x => new { x.Acao, x.Resumo }).ToListAsync();
        trilha.Should().Contain(x => x.Acao == "consultorio.paciente-errado" && x.Resumo.Contains("Abri a ficha do paciente anterior."));
        trilha.Should().Contain(x => x.Acao == "consultorio.copia-do-paciente-errado");
        trilha.Should().NotContain(x => x.Resumo.Contains("tosse") || x.Resumo.Contains("raio X"));

        (await Atos(a).MarcarNoPacienteErradoAsync(errado, "De novo.", null)).Sucesso.Should().BeFalse("marcar duas vezes não existe");
    }

    [FatoComBanco]
    public async Task A7_para_o_atendimento_ja_finalizado_do_certo_a_copia_vai_como_adendo_e_sem_copia_nada_vai()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var errado = await AtendidoAsync(c, 11, TextoErrado);
        var (_, agCerto) = await OutroPacienteChegouAsync(c, 14);
        Dra(c);
        var certo = (await Atos(a).IniciarAsync(agCerto)).Valor;
        (await Atos(a).FinalizarAsync(certo, Evolucao("Consulta de rotina."))).Sucesso.Should().BeTrue();

        (await Atos(a).DestinosDaCopiaAsync(errado)).Valor!.Should().ContainSingle().Which.Aberto.Should().BeFalse();
        (await Atos(a).MarcarNoPacienteErradoAsync(errado, "Paciente trocado na fila.", certo)).Sucesso.Should().BeTrue();

        var banco = a.Banco();
        (await banco.Set<AtendimentoClinico>().SingleAsync(x => x.Id == certo)).Evolucao.Should().Be("Consulta de rotina.", "o finalizado não muda: recebe adendo");
        (await banco.Set<AdendoDaEvolucao>().Where(x => x.AtendimentoId == certo).Select(x => x.Texto).SingleAsync()).Should().Contain(TextoErrado);

        // Outro registro errado, sem cópia: só o lacre.
        var outro = await AtendidoAsync(c, 15, "Outro texto no paciente errado.");
        (await Atos(a).MarcarNoPacienteErradoAsync(outro, "Sem paciente certo hoje.", null)).Sucesso.Should().BeTrue();
        (await banco.Set<RegistroRetiradoDoProntuario>().SingleAsync(x => x.AtendimentoId == outro)).CopiadoParaAtendimentoId.Should().BeNull();
        (await banco.Set<AdendoDaEvolucao>().CountAsync(x => x.AtendimentoId == certo)).Should().Be(1, "sem cópia, nada vai ao certo");
    }

    [FatoComBanco]
    public async Task A7_recusa_sem_motivo_de_outro_profissional_aberto_e_destino_fora_da_lista()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var errado = await AtendidoAsync(c, 11, TextoErrado);
        var agAberto = await ChegouAsync(c, 15);
        Dra(c);
        var aberto = (await Atos(a).IniciarAsync(agAberto)).Valor;

        (await Atos(a).MarcarNoPacienteErradoAsync(errado, "  ", null)).Campo.Should().Be("motivo");
        (await Atos(a).MarcarNoPacienteErradoAsync(aberto, "Engano.", null)).Sucesso.Should().BeFalse("só o atendimento finalizado se marca; o aberto se corrige escrevendo");
        (await Atos(a).DestinosDaCopiaAsync(errado)).Valor!.Should().BeEmpty("o atendimento de hoje é do mesmo paciente: não é destino");
        (await Atos(a).MarcarNoPacienteErradoAsync(errado, "Engano.", aberto)).Campo.Should().Be("destino", "o mesmo paciente não recebe a cópia");
        (await Atos(a).MarcarNoPacienteErradoAsync(errado, "Engano.", Guid.NewGuid())).Campo.Should().Be("destino");

        OutroDr(c);
        (await Atos(a).MarcarNoPacienteErradoAsync(errado, "Engano.", null)).Sucesso.Should().BeFalse("só quem atendeu marca");

        var banco = a.Banco();
        (await banco.Set<AtendimentoClinico>().SingleAsync(x => x.Id == errado)).Evolucao.Should().Be(TextoErrado, "nada foi gravado nas recusas");
        (await banco.Set<RegistroRetiradoDoProntuario>().CountAsync()).Should().Be(0);
    }
}
