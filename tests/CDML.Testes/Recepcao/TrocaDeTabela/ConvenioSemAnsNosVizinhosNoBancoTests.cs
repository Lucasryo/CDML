using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.TrocaDeTabela.TrocaSemAnsNaCorrecaoNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114, Bloco 2 (c a g): o convênio sem ANS (a assistência) vai pela tabela dele, com o ConvenioId nulo. Os vizinhos da agenda que
/// liam só o ConvenioId tratavam a assistência como particular. Sobre PostgreSQL de verdade e dados fictícios (marcado na quinta,
/// 12/11/2026, para a quarta, 18/11/2026). Prova negativa: com o ConvenioId sozinho de volta, cada fato daqui cai.
/// </summary>
public class ConvenioSemAnsNosVizinhosNoBancoTests
{
    /// <summary>c) O prazo de retorno cadastrado para a assistência vale para quem foi atendido por ela.</summary>
    [FatoComBanco]
    public async Task O_prazo_de_retorno_da_assistencia_vale_para_o_atendido_por_ela()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao, CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        var tipo = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta da assistência", TipoDeAgendamento.Consulta, 30, null, null, null));
        tipo.Sucesso.Should().BeTrue(tipo.Mensagem);
        var prazo = await a.Servico<IServicoDasPendencias>().DefinirPrazoDeRetornoAsync(new DadosDoPrazoDeRetorno(tipo.Valor, c.Assistencia, 20));
        prazo.Sucesso.Should().BeTrue(prazo.Mensagem);
        T.Recepcao(a);
        a.Relogio.Hoje = T.Marcacao;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, T.Dia, new TimeOnly(10, 0), TipoDeAgendamento.Consulta,
            c.Assistencia, TipoDeAtendimentoId: tipo.Valor));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var id = marcado.Valor!.AgendamentoId;
        (await T.LerAsync(a, id)).Should().Match<Agendamento>(x => x.ConvenioId == null && x.TabelaDoConvenioId == c.Assistencia, "a assistência vai pela tabela");
        a.Relogio.Hoje = T.Dia;
        var servico = a.Servico<IServicoDoAtendimento>();
        (await servico.RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0081", null, null))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao]);
        (await servico.IniciarAtendimentoAsync(id)).Sucesso.Should().BeTrue();

        var atendido = await servico.MarcarAtendidoAsync(id);

        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        var retorno = await a.Banco().Set<RetornoDevido>().AsNoTracking().SingleOrDefaultAsync(r => r.AgendamentoDeOrigemId == id);
        retorno.Should().NotBeNull("a assistência tem prazo de retorno cadastrado");
        retorno!.Prazo.Should().Be(T.Dia.AddDays(20));
    }

    /// <summary>f) O médico vê a assistência na fila (não "Particular" seco): a mesma etiqueta da recepção.</summary>
    [FatoComBanco]
    public async Task Na_fila_do_consultorio_a_assistencia_aparece_com_a_etiqueta_da_recepcao()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await T.ChegouAsync(c, c.Assistencia);
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao, CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender,
            CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.VerTodos]);

        var fila = await a.Servico<CDML.Aplicacao.Consultorio.IConsultasDoConsultorio>().FilaAsync();

        var linha = fila.Linhas.Single(l => l.AgendamentoId == id);
        (linha.Particular, linha.Convenio).Should().Be((true, "Particular · Assistência Fictícia Sul"), "paga no balcão, pela tabela da assistência");
    }

    /// <summary>g) O histórico importado de um convênio sem ANS entra pela tabela dele, como a marcação de hoje (antes, ia como convênio com guia).</summary>
    [Fact]
    public void O_historico_importado_do_convenio_sem_ANS_entra_pela_tabela()
    {
        var assistencia = Guid.NewGuid();
        var a = Agendamento.DoHistorico(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2025, 3, 10), new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, null, null,
            SituacaoDoAgendamento.Atendido, null, new CDML.Dominio.Financeiro.Autor(null, "Importação (fictícia)"), DateTimeOffset.UnixEpoch, null, assistencia);

        (a.ConvenioId, a.TabelaDoConvenioId, a.Situacao).Should().Be(((Guid?)null, (Guid?)assistencia, SituacaoDoAgendamento.Atendido));
    }

    /// <summary>e) O filtro da agenda pela assistência acha quem vai por ela (antes, a assistência caía em "Particular").</summary>
    [Fact]
    public void O_filtro_da_agenda_pela_assistencia_acha_quem_vai_por_ela()
    {
        var assistencia = Guid.NewGuid();
        var horario = new AgendamentoNaTela(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictícia", null, Guid.NewGuid(), "Dra. Exemplo", T.Dia, new TimeOnly(9, 0),
            new TimeOnly(9, 30), TipoDeAgendamento.Consulta, null, "Particular · Assistência Fictícia Sul", false, SituacaoDoAgendamento.Agendado, null, null, null, null,
            GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0) { TabelaDoConvenioId = assistencia };

        new FiltroDaAgenda { Convenio = new CDML.Aplicacao.Filtros.EscolhaDeConvenio([assistencia], false) }.AceitaHorario(horario).Should().BeTrue();
        new FiltroDaAgenda { Convenio = new CDML.Aplicacao.Filtros.EscolhaDeConvenio([], true) }.AceitaHorario(horario).Should().BeFalse("vai pela assistência");
    }
}
