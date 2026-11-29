using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Faturamento;

/// <summary>
/// v95 "Juntar convênios" (dono, 29/11/2026: dois cadastros do mesmo convênio). O caso da clínica, com dados fictícios: o que FICA é
/// operadora ANS e tem os agendamentos; o que SAI não é operadora e tem os preços. Tudo passa ao que fica, numa vez só, com trilha;
/// nada se perde (as contagens batem antes e depois); o que sai é encerrado com o nome "(juntado em …)". PostgreSQL de verdade.
/// </summary>
public class JuntarConveniosNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 19);

    private static readonly string[] Gestora =
    [
        .. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar, PermissoesDoFaturamento.Ver,
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Fica, Guid Sai, Guid Agendamento);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Renata Gestora", Gestora);
        var categoria = await a.CategoriaAsync("1.01");
        var convenios = a.Servico<IServicoDeConvenios>();
        var fica = await convenios.CriarComCadastroAsync("Assistência Fictícia Alfa", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "654391", categoria));
        fica.Sucesso.Should().BeTrue(fica.Mensagem);
        var sai = await convenios.CriarComCadastroAsync("ALFA FICTÍCIA", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false));
        sai.Sucesso.Should().BeTrue(sai.Mensagem);

        var de = Hoje.AddDays(-30);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        foreach (var p in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (Alfa)", 160m, de, null, null, fica.Valor),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (ALFA)", 173m, de, null, null, sai.Valor),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Exame (ALFA)", 90m, de, null, null, sai.Valor),
                 })
        {
            (await tabela.IncluirPrecoAsync(p)).Sucesso.Should().BeTrue();
        }

        (await convenios.IncluirPrecoAsync(new NovoPreco(sai.Valor, "40301630", "Hemograma fictício", 21m, de))).Sucesso.Should().BeTrue();

        // Um agendamento pela tabela do que sai (sem ANS: particular com a tabela dele).
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Junção", "CRM", "654403", "SP", "225125"))).Valor;
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Junção", null, new DateOnly(1981, 2, 3),
            RecepcaoNoBancoTests.Cpf("518237473"), SexoDoPaciente.Feminino, "(11) 90000-0013", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje.AddDays(6), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, sai.Valor));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        return new Cenario(a, fica.Valor, sai.Valor, marcado.Valor!.AgendamentoId);
    }

    private static async Task<(int Particular, int Convenio, int Agendamentos)> ContagensAsync(AmbienteComBanco a, params Guid[] ids) =>
        (await a.Banco().Set<PrecoDoParticular>().CountAsync(p => p.ConvenioId != null && ids.Contains(p.ConvenioId.Value)),
         await a.Banco().Set<PrecoDeProcedimento>().CountAsync(p => ids.Contains(p.ConvenioId)),
         await a.Banco().Set<Agendamento>().CountAsync(x => (x.ConvenioId != null && ids.Contains(x.ConvenioId.Value)) || (x.TabelaDoConvenioId != null && ids.Contains(x.TabelaDoConvenioId.Value))));

    [FatoComBanco]
    public async Task Juntar_passa_tudo_ao_que_fica_numa_vez_so_e_nada_se_perde()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDeConvenios>();
        var antes = await ContagensAsync(a, c.Fica, c.Sai);

        var previa = await servico.PreverJuncaoAsync(c.Sai, c.Fica);
        (previa.Sai, previa.SaiEhOperadoraAns, previa.Fica, previa.FicaEhOperadoraAns).Should().Be(("ALFA FICTÍCIA", false, "Assistência Fictícia Alfa", true));
        (previa.Precos, previa.PrecosParaOHistorico, previa.Agendamentos, previa.PodeJuntar).Should().Be((3, 1, 1, true));

        // Prova negativa: um convênio não se junta com ele mesmo, e nada muda.
        var consigo = await servico.JuntarAsync(c.Sai, c.Sai, false);
        (consigo.Sucesso, consigo.Campo).Should().Be((false, "fica"));
        (await ContagensAsync(a, c.Sai)).Should().Be((2, 1, 1));

        // A clínica junta e o que fica passa a não ser operadora ANS (a sugestão é a do que sai).
        var r = await servico.JuntarAsync(c.Sai, c.Fica, ficaEhOperadoraAns: false);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        (await ContagensAsync(a, c.Fica, c.Sai)).Should().Be(antes, "nada se perde: as mesmas linhas, agora no que fica");
        (await ContagensAsync(a, c.Sai)).Should().Be((0, 0, 0), "nada ficou no que saiu");
        var agendamento = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == c.Agendamento);
        agendamento.TabelaDoConvenioId.Should().Be(c.Fica);

        // O preço da mesma chave: fica o do que fica (160); o do que saiu (173) vai ao histórico. O exame, que só o que saiu tinha, passa a valer.
        var precos = await a.Banco().Set<PrecoDoParticular>().Where(p => p.ConvenioId == c.Fica).ToListAsync();
        precos.Single(p => p.Valor == 173m).VigenteAte.Should().Be(Hoje.AddDays(-1));
        TabelaDoParticular.PrecoPara(precos, TipoDeAgendamento.Consulta, null, Guid.NewGuid(), Hoje, null, null, c.Fica)!.Valor.Should().Be(160m);
        TabelaDoParticular.PrecoPara(precos, TipoDeAgendamento.Exame, null, Guid.NewGuid(), Hoje, null, null, c.Fica)!.Valor.Should().Be(90m);
        (await a.Banco().Set<PrecoDeProcedimento>().SingleAsync(p => p.CodigoTuss == "40301630")).ConvenioId.Should().Be(c.Fica);

        var queFica = await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync(x => x.Id == c.Fica);
        (queFica.EhOperadoraAns, queFica.RegistroAns, queFica.Situacao).Should().Be((false, "", SituacaoDoConvenio.Ativo));
        var queSai = await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync(x => x.Id == c.Sai);
        (queSai.Situacao, queSai.EncerradoEm).Should().Be((SituacaoDoConvenio.Encerrado, (DateOnly?)Hoje));
        (await a.Banco().Set<Contraparte>().SingleAsync(x => x.Id == queSai.ContraparteId)).Nome.Should().Be("ALFA FICTÍCIA (juntado em Assistência Fictícia Alfa)");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "convenio.juntado" && x.EntidadeId == c.Fica)).Should().Be(1);

        // De novo: o que saiu já está encerrado; a junção é recusada e nada muda.
        var deNovo = await servico.JuntarAsync(c.Sai, c.Fica, false);
        deNovo.Sucesso.Should().BeFalse();
        (await ContagensAsync(a, c.Fica, c.Sai)).Should().Be(antes);
    }

    [FatoComBanco]
    public async Task Com_o_que_fica_encerrado_a_juncao_e_recusada_e_nada_muda()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDeConvenios>();
        // O que fica encerrado também impede: escolha um convênio ativo para ficar.
        (await servico.EncerrarAsync(c.Fica, Hoje)).Sucesso.Should().BeTrue();
        var previa = await servico.PreverJuncaoAsync(c.Sai, c.Fica);
        previa.PodeJuntar.Should().BeFalse();
        previa.Impedimentos.Should().ContainSingle().Which.Should().Contain("encerrado");

        var antes = await ContagensAsync(a, c.Sai);
        var r = await servico.JuntarAsync(c.Sai, c.Fica, true);
        (r.Sucesso, r.Campo).Should().Be((false, "fica"));
        (await ContagensAsync(a, c.Sai)).Should().Be(antes, "tudo ou nada: nada saiu do convênio");
        (await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync(x => x.Id == c.Sai)).Situacao.Should().Be(SituacaoDoConvenio.Ativo);
    }
}
