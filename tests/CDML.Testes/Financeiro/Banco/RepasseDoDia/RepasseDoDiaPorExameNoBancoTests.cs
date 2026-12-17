using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// O repasse do dia com a regra por exame de um convênio sem guia, num PostgreSQL de verdade com dados fictícios: o que o dia
/// fecha não volta no mês, o atendido marcado depois entra no dia do atendimento, e o dia fechado antes da regra do convênio
/// (saiu pela do particular) só muda reabrindo. Hoje é quinta, 12/11/2026.
/// </summary>
public class RepasseDoDiaPorExameNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Desde = new(2026, 1, 1);

    [FatoComBanco]
    public async Task O_exame_fechado_no_dia_nao_volta_no_mes_e_o_marcado_depois_entra_no_dia_do_atendimento()
    {
        await using var c = await CenarioAsync();
        await c.IncluirRegraDoExameAsync();
        var feito = await c.ExamePagoAsync(13);
        await c.AtendidoAsync(feito);
        var marcadoDepois = await c.ExamePagoAsync(14);

        (await c.FecharDiaAsync()).Total.Should().Be(70m, "só o que está atendido, pela regra do exame no convênio");

        c.A.Relogio.Hoje = Hoje.AddDays(1);
        var correcao = await c.A.Servico<IServicoDoAtendimento>().CorrigirAsync(
            new CorrecaoDoGerente(TipoDeCorrecao.AtendidoForaDoSistema, marcadoDepois, "Exame feito, sem marcar na recepção"));
        correcao.Sucesso.Should().BeTrue(correcao.Mensagem);

        var doDia = (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!;
        doDia.AFechar.Should().ContainSingle(l => l.AgendamentoId == marcadoDepois && l.Valor == 70m, "a data do atendimento manda, não a da marcação");
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje.AddDays(1)))!.AFechar.Should().BeEmpty();
        (await c.FecharDiaAsync()).Total.Should().Be(70m, "o segundo fechamento leva só o que entrou depois");

        c.A.Relogio.Hoje = new DateOnly(2026, 12, 2);
        (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!.Producao.Should().BeEmpty("os dois já foram fechados por dia");
        var mes = await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, new DateOnly(2026, 12, 5)));
        mes.Sucesso.Should().BeFalse("não há o que pagar de novo");
        mes.Mensagem.Should().Contain("tudo já foi fechado por dia");
        (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 12))!.Producao.Should().BeEmpty();
        (await c.A.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse)).Should().Be(2);
    }

    [FatoComBanco]
    public async Task Dia_fechado_antes_da_regra_do_convenio_sai_pelo_particular_e_so_muda_reabrindo()
    {
        await using var c = await CenarioAsync();
        await c.AtendidoAsync(await c.ExamePagoAsync(13));

        var cedo = await c.FecharDiaAsync();
        cedo.Total.Should().Be(60m, "sem a regra do convênio, vale a do particular: 40% de 150");

        await c.IncluirRegraDoExameAsync();
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.AFechar.Should().BeEmpty("o fechado não se recalcula");

        var reaberto = await c.Repasses.EstornarFechamentoAsync(cedo.Id, "Fechado antes da regra do convênio");
        reaberto.Sucesso.Should().BeTrue(reaberto.Mensagem);
        (await c.FecharDiaAsync()).Total.Should().Be(70m);
    }

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var c = new Cenario(a)
        {
            Gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m),
        };
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Exame", TipoDeContraparte.Profissional);
        c.Medica = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Exame", "CRM", "654312", "SP", "225125", "Clínica geral", quemRecebe))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar,
            PermissoesDasEspecialidades.Configurar, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar,
            PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao,
            PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, PermissoesDaRecepcao.MarcarAtendidoForaDoSistema]);

        var categoria = await a.CategoriaAsync("1.01");
        c.Assistencia = (await a.Servico<IServicoDeConvenios>().CriarComCadastroAsync("Assistência Fictícia", null,
            new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false))).Valor;
        var tipo = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Ultrassom fictício", TipoDeAgendamento.Exame, 30, null, null, null));
        tipo.Sucesso.Should().BeTrue(tipo.Mensagem);
        c.Ultrassom = tipo.Valor;
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Ultrassom", 200m, Desde, TipoDeAtendimentoId: c.Ultrassom))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Exame, null, null, "Ultrassom (assistência)", 150m, Desde, null, c.Ultrassom, c.Assistencia))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, categoria)).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(c.Medica, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        c.Paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Exame", null, new DateOnly(1982, 4, 9),
            RecepcaoNoBancoTests.Cpf("518237466"), SexoDoPaciente.Feminino, "(11) 90000-0005", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var geral = await c.Repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.Medica, null, null, TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido, Desde, OrigemDaRegra.Particular));
        geral.Sucesso.Should().BeTrue(geral.Mensagem);
        return c;
    }

    private sealed class Cenario(AmbienteComBanco a) : IAsyncDisposable
    {
        public AmbienteComBanco A { get; } = a;
        public Guid Gaveta { get; init; }
        public Guid Medica { get; set; }
        public Guid Assistencia { get; set; }
        public Guid Ultrassom { get; set; }
        public Guid Paciente { get; set; }
        public IServicoDeRepasses Repasses => A.Servico<IServicoDeRepasses>();

        public async Task IncluirRegraDoExameAsync()
        {
            var r = await Repasses.IncluirRegraAsync(new NovaRegraDeRepasse(Medica, Assistencia, EscolhaDoProcedimento.DoTipo(Ultrassom), TipoDeRepasse.ValorFixo, 70m,
                BaseDoRepasse.Recebido, Desde, OrigemDaRegra.Todas));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        /// <summary>Marcado pela assistência, chegou e pagou no balcão; ainda não marcado como atendido.</summary>
        public async Task<Guid> ExamePagoAsync(int hora)
        {
            var m = await A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(Paciente, Medica, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Exame, Assistencia,
                TipoDeAtendimentoId: Ultrassom));
            m.Sucesso.Should().BeTrue(m.Mensagem);
            var id = m.Valor!.AgendamentoId;
            var chegada = await A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0005", null, null));
            chegada.Sucesso.Should().BeTrue(chegada.Mensagem);
            (await A.Servico<IServicoDoBalcao>().AbrirCaixaAsync(Gaveta, 100m)).Sucesso.Should().BeTrue();
            var r = await A.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 150m)], false, Guid.NewGuid()));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return id;
        }

        public async Task AtendidoAsync(Guid id)
        {
            var r = await A.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        public async Task<FechamentoDeRepasse> FecharDiaAsync()
        {
            var vencimento = Hoje < A.Relogio.Hoje ? A.Relogio.Hoje : Hoje;
            var r = await Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(Medica, Hoje, vencimento));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return await A.Banco().Set<FechamentoDeRepasse>().SingleAsync(f => f.Id == r.Valor);
        }

        public ValueTask DisposeAsync() => A.DisposeAsync();
    }
}
