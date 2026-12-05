using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.ConvenioSemAnsNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114, bloco 2 (a): a chegada SEM horário (profissional que atende por ordem de chegada) de quem vai pelo convênio sem ANS. Como no
/// Agendar e na chegada com horário, é particular pela tabela do convênio: sem guia, e o balcão cobra o preço dessa tabela. Antes, o
/// convênio sem ANS era gravado como convênio com guia. Sobre um PostgreSQL de verdade e dados fictícios: particular a R$ 280,
/// cartão sem ANS a R$ 173.
/// </summary>
public class ChegadaSemHorarioSemAnsNoBancoTests
{
    [FatoComBanco]
    public async Task Sem_horario_pelo_convenio_sem_ANS_fica_particular_pela_tabela_dele_sem_guia()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var fila = a.Servico<IServicoDaFila>();
        (await fila.DefinirAtendimentoAsync(c.Profissional, true, null)).Sucesso.Should().BeTrue();

        var chegou = await fila.ChegadaSemHorarioAsync(new DadosDaChegadaSemHorario(c.Paciente, c.Profissional, TipoDeAgendamento.Consulta, c.Cartao));

        chegou.Sucesso.Should().BeTrue(chegou.Mensagem);
        var lido = await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == chegou.Valor);
        (lido.ConvenioId, lido.TabelaDoConvenioId, lido.SemHorario, lido.Situacao).Should()
            .Be(((Guid?)null, (Guid?)c.Cartao, true, SituacaoDoAgendamento.Chegou), "sem ANS: particular pela tabela do cartão");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(chegou.Valor))!.ValorSugerido.Should().Be(173m, "o balcão cobra o preço da tabela do cartão");
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(chegou.Valor)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == chegou.Valor)).Guia.Should().Be(GuiaDoAtendimento.NaoSeAplica, "sem ANS não gera guia");
    }

    [FatoComBanco]
    public async Task Sem_horario_pela_operadora_ANS_continua_convenio_com_guia()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var fila = a.Servico<IServicoDaFila>();
        (await fila.DefinirAtendimentoAsync(c.Profissional, true, null)).Sucesso.Should().BeTrue();

        var chegou = await fila.ChegadaSemHorarioAsync(new DadosDaChegadaSemHorario(c.Paciente, c.Profissional, TipoDeAgendamento.Consulta, c.Operadora));

        chegou.Sucesso.Should().BeTrue(chegou.Mensagem);
        var lido = await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == chegou.Valor);
        (lido.ConvenioId, lido.TabelaDoConvenioId).Should().Be(((Guid?)c.Operadora, (Guid?)null));
    }
}
