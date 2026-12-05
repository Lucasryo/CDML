using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.AcrescentarProcedimentoNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114, Bloco 2b: o procedimento marcado pelo médico segue a tabela do atendimento. No cenário da cliente (convênio principal sem
/// ANS: particular pela tabela do convênio), o médico via e marcava os preços da tabela do particular; o balcão já usava a do
/// convênio. Agora os dois leem a mesma. PostgreSQL de verdade, dados fictícios.
/// </summary>
public class ProcedimentoDoMedicoSemAnsNoBancoTests
{
    /// <summary>O cenário do acréscimo (particular: consulta 300, curativo 60, infiltração 120) mais um cartão sem ANS: consulta 173, curativo 40.</summary>
    private static async Task<(T.Cenario C, Guid Cartao)> CenarioAsync()
    {
        var c = await T.CenarioAsync();
        var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar]);
        var cartao = await a.Servico<IServicoDeConvenios>().CriarComCadastroAsync("Cartão Fictício Mais", null,
            new DadosDoConvenioDeFaturamento(Guid.Empty, "", c.ReceitaDoParticular, EhOperadoraAns: false));
        cartao.Sucesso.Should().BeTrue(cartao.Mensagem);
        var de = new DateOnly(2026, 1, 1);
        foreach (var (codigo, nome, valor) in new[] { ((string?)null, "Consulta (cartão)", 173m), (T.Curativo, "Curativo simples (cartão)", 40m) })
        {
            (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, codigo, null, nome, valor, de, null, null, cartao.Valor)))
                .Sucesso.Should().BeTrue();
        }

        return (c, cartao.Valor);
    }

    /// <summary>Marca hoje pela forma dada, registra a chegada e o médico inicia o atendimento.</summary>
    private static async Task<(Guid Agendamento, Guid Atendimento, ServicoDoAtendimentoV8 V8)> EmAtendimentoAsync(T.Cenario c, int hora, Guid? convenio)
    {
        var a = c.A;
        T.Recepcao(a);
        var m = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, T.Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio));
        m.Sucesso.Should().BeTrue(m.Mensagem);
        var ag = m.Valor!.AgendamentoId;
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0109", null, null))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Dra. Exemplo Fisio", T.DoProfissional, c.Medico);
        var at = await a.Servico<IServicoDoConsultorio>().IniciarAsync(ag);
        at.Sucesso.Should().BeTrue(at.Mensagem);
        return (ag, at.Valor, new ServicoDoAtendimentoV8(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio));
    }

    [FatoComBanco]
    public async Task No_convenio_sem_ANS_o_medico_ve_e_marca_o_procedimento_pela_tabela_do_convenio()
    {
        var (c, cartao) = await CenarioAsync();
        await using var a = c.A;
        var (_, at, v8) = await EmAtendimentoAsync(c, 13, cartao);

        var opcoes = await v8.ProcedimentosDaTabelaAsync(at);
        opcoes.Select(o => (o.Codigo, o.Valor)).Should().BeEquivalentTo([(T.Curativo, 40m)], "a lista é a da tabela do convênio sem ANS, como no balcão; o preço do particular (60) não serve");

        var doParticular = (await v8.ProcedimentosDaTabelaAsync()).Single(o => o.Codigo == T.Curativo).PrecoId;
        var recusa = await v8.MarcarProcedimentoAsync(at, doParticular, 1);
        (recusa.Sucesso, recusa.Campo).Should().Be((false, "procedimento"), "o preço de outra tabela não entra neste atendimento");

        (await v8.MarcarProcedimentoAsync(at, opcoes.Single().PrecoId, 2)).Sucesso.Should().BeTrue();
        var conta = (await v8.ContaAsync(at))!;
        (conta.Consulta, conta.Procedimentos.Single().Valor, conta.Total).Should().Be((173m, 80m, 253m));
    }

    [FatoComBanco]
    public async Task No_particular_o_medico_continua_com_a_tabela_do_particular_e_recusa_o_preco_do_convenio()
    {
        var (c, cartao) = await CenarioAsync();
        await using var a = c.A;
        var (_, at, v8) = await EmAtendimentoAsync(c, 14, null);

        var opcoes = await v8.ProcedimentosDaTabelaAsync(at);
        opcoes.Select(o => o.Valor).Should().BeEquivalentTo([60m, 120m]);
        var doCartao = await a.Banco().Set<PrecoDoParticular>().Where(p => p.ConvenioId == cartao && p.CodigoDoProcedimento == T.Curativo).Select(p => p.Id).SingleAsync();
        (await v8.MarcarProcedimentoAsync(at, doCartao, 1)).Sucesso.Should().BeFalse("o preço do convênio nunca serve ao particular");
        (await v8.MarcarProcedimentoAsync(at, opcoes.Single(o => o.Codigo == T.Curativo).PrecoId, 1)).Sucesso.Should().BeTrue();
        (await v8.ContaAsync(at))!.Total.Should().Be(360m);
    }
}
