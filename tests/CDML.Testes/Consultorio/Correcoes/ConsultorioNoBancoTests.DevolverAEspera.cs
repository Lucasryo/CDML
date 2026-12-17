using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v120 (dono, 15/12/2026) no banco de verdade: "Atender" clicado no paciente errado volta à espera. Só o profissional do
/// atendimento; o agendamento volta a "Chegou" com a chegada; a trilha diz quem e quando. O texto escrito não impede: fica como
/// rascunho e reaparece no próximo "Atender". Documento, receita, atestado ou outro lançamento recusam com a saída. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static readonly string[] QueDevolve = [.. DoProfissional, PermissoesDoConsultorio.DevolverAtendimentoAEspera];

    private static void DraQueDevolve(Cenario c) => c.A.Usuario.Entrar("Dra. Ana Exemplo", QueDevolve, c.Usuario);

    [FatoComBanco]
    public async Task V120_devolver_a_espera_volta_o_agendamento_a_chegou_com_a_chegada_e_grava_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        var banco = a.Banco();
        var chegada = (await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag)).ChegouEm;
        DraQueDevolve(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Leituras(a).AtendimentoAsync(id))!.PodeDevolverAEspera.Should().BeTrue();
        (await Leituras(a).FilaAsync()).Linhas.Single(l => l.AgendamentoId == ag).PodeDevolverAEspera.Should().BeTrue();

        var r = await Atos(a).DevolverAEsperaAsync(id);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        banco = a.Banco();
        var agendamento = await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);
        (agendamento.Situacao, agendamento.ChegouEm, agendamento.AtendimentoIniciadoEm).Should().Be((SituacaoDoAgendamento.Chegou, chegada, (DateTimeOffset?)null));
        var at = await banco.Set<AtendimentoClinico>().AsNoTracking().SingleAsync(x => x.Id == id);
        (at.Situacao, at.IniciadoEm).Should().Be((SituacaoDoAtendimentoClinico.Aguardando, (DateTimeOffset?)null));
        var trilha = await banco.Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "consultorio.devolvido-a-espera");
        (trilha.EntidadeId, trilha.UsuarioNome).Should().Be(((Guid?)id, "Dra. Ana Exemplo"));
        trilha.Resumo.Should().Contain("devolvido à espera às 10:00");

        var linha = (await Leituras(a).FilaAsync()).Linhas.Single(l => l.AgendamentoId == ag);
        (linha.Situacao, linha.PodeDevolverAEspera).Should().Be((SituacaoDoAtendimentoClinico.Aguardando, false));
        (await Atos(a).DevolverAEsperaAsync(id)).Sucesso.Should().BeFalse("já está na espera");
    }

    [FatoComBanco]
    public async Task V120_devolver_com_rascunho_mantem_o_texto_e_o_proximo_atender_o_mostra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        DraQueDevolve(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).SalvarEvolucaoAsync(id, Evolucao("Rascunho: paciente refere cefaleia."))).Sucesso.Should().BeTrue();

        var r = await Atos(a).DevolverAEsperaAsync(id);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var reaberto = await Atos(a).IniciarAsync(ag);
        reaberto.Valor.Should().Be(id, "o mesmo atendimento é retomado");
        var lido = await Leituras(a).AtendimentoAsync(id);
        (lido!.Evolucao, lido.Queixa).Should().Be(("Rascunho: paciente refere cefaleia.", "Dor de garganta"));
    }

    [FatoComBanco]
    public async Task V120_com_receita_ou_atestado_lancado_recusa_com_a_saida_e_nada_muda()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        DraQueDevolve(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).PrescreverAsync(id, ["Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias"], null)).Sucesso.Should().BeTrue();
        (await Atos(a).EmitirAtestadoAsync(id, new AtestadoInformado(1, null, false, null))).Sucesso.Should().BeTrue();

        (await Leituras(a).FilaAsync()).Linhas.Single(l => l.AgendamentoId == ag).PodeDevolverAEspera.Should().BeFalse("o atalho não aparece com algo lançado");
        var r = await Atos(a).DevolverAEsperaAsync(id);
        r.Sucesso.Should().BeFalse();
        r.Mensagem.Should().StartWith("Não dá para devolver à espera: o atendimento já tem").And.Contain("receita").And.Contain("atestado")
            .And.EndWith("Apague ou cancele o que foi lançado, ou finalize o atendimento.");

        var banco = a.Banco();
        (await banco.Set<AtendimentoClinico>().AsNoTracking().SingleAsync(x => x.Id == id)).Situacao.Should().Be(SituacaoDoAtendimentoClinico.EmAtendimento);
        (await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag)).Situacao.Should().Be(SituacaoDoAgendamento.EmAtendimento);
        (await banco.Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "consultorio.devolvido-a-espera")).Should().Be(0);
    }

    [FatoComBanco]
    public async Task V120_outro_profissional_ou_sem_a_permissao_nao_devolve()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        DraQueDevolve(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;

        c.A.Usuario.Entrar("Dr. Bruno Exemplo", QueDevolve, c.OutroUsuario);
        (await Atos(a).DevolverAEsperaAsync(id)).Sucesso.Should().BeFalse("só o profissional do atendimento devolve");
        Dra(c);
        (await Atos(a).DevolverAEsperaAsync(id)).Sucesso.Should().BeFalse("sem a permissão, não devolve");
        (await Leituras(a).AtendimentoAsync(id))!.PodeDevolverAEspera.Should().BeFalse();

        (await a.Banco().Set<AtendimentoClinico>().AsNoTracking().SingleAsync(x => x.Id == id)).Situacao.Should().Be(SituacaoDoAtendimentoClinico.EmAtendimento);
    }

    [FatoComBanco]
    public async Task V120_o_b22_diz_o_atalho_quando_o_outro_atendimento_nao_tem_nada_lancado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var primeiro = await ChegouAsync(c, 14);
        var segundo = await ChegouAsync(c, 15);
        DraQueDevolve(c);
        var aberto = (await Atos(a).IniciarAsync(primeiro)).Valor;

        var recusa = await Atos(a).IniciarAsync(segundo);
        (recusa.Sucesso, recusa.Campo, recusa.Mensagem).Should().Be((false, "atendimento",
            "Finalize o atendimento de Lívia Exemplo Prado antes. " + ServicoDoConsultorio.FraseDoAtalho("Lívia Exemplo Prado")));
        recusa.Mensagem.Should().Contain("Abriu por engano?");

        (await Atos(a).DevolverAEsperaAsync(aberto)).Sucesso.Should().BeTrue();
        (await Atos(a).IniciarAsync(segundo)).Sucesso.Should().BeTrue("devolvido o primeiro, o segundo abre");
    }

    [FatoComBanco]
    public async Task V120_documento_cancelado_na_central_nao_pendura_mais_o_atendimento()
    {
        // Qualidade (v120): a frase manda "apague ou cancele"; cancelar a receita na central tem de destravar.
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        DraQueDevolve(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).PrescreverAsync(id, ["Paracetamol 750 mg — 6/6 h se febre"], null)).Sucesso.Should().BeTrue();
        (await Atos(a).EmitirAtestadoAsync(id, new AtestadoInformado(1, null, false, null))).Sucesso.Should().BeTrue();
        var docs = await LeiturasDoClinico(a).DocumentosAsync(c.Paciente);

        (await Clinico(a).CancelarDocumentoAsync(docs.Single(d => d.Tipo == TipoNaCentral.Receita).Id, "Paciente errado")).Sucesso.Should().BeTrue();
        var r = await Atos(a).DevolverAEsperaAsync(id);
        r.Sucesso.Should().BeFalse();
        r.Mensagem.Should().Contain("já tem atestado.").And.NotContain("receita");

        (await Clinico(a).CancelarDocumentoAsync(docs.Single(d => d.Tipo == TipoNaCentral.Atestado).Id, "Paciente errado")).Sucesso.Should().BeTrue();
        (await Leituras(a).FilaAsync()).Linhas.Single(l => l.AgendamentoId == ag).PodeDevolverAEspera.Should().BeTrue();
        (r = await Atos(a).DevolverAEsperaAsync(id)).Sucesso.Should().BeTrue(r.Mensagem);
    }

    [FatoComBanco]
    public async Task V120_atender_quem_nao_tinha_chegado_e_devolver_volta_a_marcado_sem_a_chegada()
    {
        // Qualidade (v120): é o caso do paciente errado. A chegada que o Atender registrou sai; o paciente não fica "presente".
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 14);
        DraQueDevolve(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag)).ChegouEm.Should().NotBeNull("o Atender registra a chegada");

        var r = await Atos(a).DevolverAEsperaAsync(id);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var banco = a.Banco();
        var agendamento = await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);
        (agendamento.Situacao, agendamento.ChegouEm, agendamento.ChegadaPorNome, agendamento.AtendimentoIniciadoEm)
            .Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null, (string?)null, (DateTimeOffset?)null));
        (await banco.Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "consultorio.devolvido-a-espera")).Resumo
            .Should().Contain("a chegada registrada pelo Atender saiu");
        (await Leituras(a).FilaAsync()).Linhas.Should().NotContain(l => l.AgendamentoId == ag, "quem não chegou não está na fila");

        var reaberto = await Atos(a).IniciarAsync(ag);
        reaberto.Valor.Should().Be(id, "o próximo Atender retoma o mesmo atendimento");
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag)).Situacao.Should().Be(SituacaoDoAgendamento.EmAtendimento);
    }
}
