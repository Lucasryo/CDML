using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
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

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// O cenário do repasse do dia (docs/decisoes/financeiro-repasses.md, item 18) num PostgreSQL de verdade, dados fictícios. Hoje é
/// quinta, 12/11/2026. A consulta particular custa R$ 350,00. A Dra. Exemplo Dia tem 40% do particular (R$ 140,00 por consulta); o
/// Dr. Exemplo Sem Regra não tem regra. Os dois já estão ligados a um cadastro para pagamento (menos quando o teste pede sem).
/// </summary>
internal sealed class CenarioDoRepasseDoDia : IAsyncDisposable
{
    public static readonly DateOnly Hoje = new(2026, 11, 12);
    public static readonly ProfissionalDaGuia MedicaNaGuia = new("Dra. Exemplo Dia", "CRM", "720001", "SP", "225125");
    private int _cpf;

    private CenarioDoRepasseDoDia(AmbienteComBanco a) => A = a;

    public AmbienteComBanco A { get; }

    public Guid Gaveta { get; private set; }

    public Guid ContaDoBanco { get; private set; }

    public Guid Medica { get; private set; }

    public Guid SemRegra { get; private set; }

    public Guid QuemRecebe { get; private set; }

    public Guid Paciente { get; private set; }

    public Guid Regra { get; private set; }

    public IServicoDeRepasses Repasses => A.Servico<IServicoDeRepasses>();

    public static async Task<CenarioDoRepasseDoDia> CriarAsync(bool semCadastroDePagamento = false)
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        var c = new CenarioDoRepasseDoDia(a);
        await a.PlanoInicialAsync();
        c.Gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        c.ContaDoBanco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        Guid? daMedica = semCadastroDePagamento ? null : c.QuemRecebe = await a.ContraparteAsync(MedicaNaGuia.Nome, TipoDeContraparte.Profissional);
        Guid? quemRecebeOOutro = semCadastroDePagamento ? null : await a.ContraparteAsync("Dr. Exemplo Sem Regra", TipoDeContraparte.Profissional);
        c.Medica = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional(MedicaNaGuia.Nome, MedicaNaGuia.Conselho,
            MedicaNaGuia.NumeroNoConselho, MedicaNaGuia.UfDoConselho, MedicaNaGuia.Cbo, "Clínica geral", daMedica))).Valor;
        c.SemRegra = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dr. Exemplo Sem Regra", "CRM", "720002", "SP", "225125",
            "Clínica geral", quemRecebeOOutro))).Valor;
        a.Usuario.Entrar("Renata Gestora", PermissoesDoGestor);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1))))
            .Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(c.ContaDoBanco, c.ContaDoBanco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        foreach (var prof in new[] { c.Medica, c.SemRegra })
        {
            (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        }

        c.Paciente = await c.PacienteAsync("Paciente Exemplo Dia");
        var regra = await c.Repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.Medica, null, null, TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);
        c.Regra = regra.Valor;
        return c;
    }

    /// <summary>A gestora: o financeiro e a recepção (marcar, atender e receber no balcão).</summary>
    public static IReadOnlyList<string> PermissoesDoGestor { get; } =
    [
        .. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    public void VoltarAGestora() => A.Usuario.Entrar("Renata Gestora", PermissoesDoGestor, A.Usuario.Id);

    public async Task<Guid> PacienteAsync(string nome)
    {
        var cpf = RecepcaoNoBancoTests.Cpf((518237470 + _cpf++).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var r = await A.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1985, 6, 20), cpf, SexoDoPaciente.Feminino,
            "(11) 90000-0007", null, null, null, false, false, false, null, null, null, null, null, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    /// <summary>
    /// Marca na véspera (ninguém marca no passado) e atende no dia. O relógio fica no dia. Com <paramref name="pagoAoMarcar"/>, o
    /// paciente paga na véspera, ao marcar (o balcão não recebe atendimento de dia que já passou: o único "pago num dia e atendido
    /// em outro" do balcão é este).
    /// </summary>
    public async Task<Guid> AtendidoAsync(DateOnly dia, int hora, Guid? profissional = null, bool pagoAoMarcar = false)
    {
        A.Relogio.Hoje = dia.AddDays(-1);
        var marcado = await A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(Paciente, profissional ?? Medica, dia, new TimeOnly(hora, 0),
            TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var agendamento = marcado.Valor!.AgendamentoId;
        if (pagoAoMarcar)
        {
            await PagoAsync(agendamento);
        }

        A.Relogio.Hoje = dia;
        (await A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(agendamento, new ConferenciaDaChegada("(11) 90000-0007", null, null))).Sucesso.Should().BeTrue();
        (await A.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(agendamento)).Sucesso.Should().BeTrue();
        return agendamento;
    }

    /// <summary>Recebe a consulta no balcão no dia do relógio (R$ 350,00 em dinheiro) e devolve o recebimento.</summary>
    public async Task<Guid> PagoAsync(Guid agendamento)
    {
        (await A.Servico<IServicoDoBalcao>().AbrirCaixaAsync(Gaveta, 100m)).Sucesso.Should().BeTrue();
        var r = await A.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(agendamento, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 350m)], false, Guid.NewGuid()));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.RecebimentoId;
    }

    /// <summary>Atendido e pago no mesmo dia: R$ 140,00 de repasse para a médica. O relógio fica no dia.</summary>
    public async Task<(Guid Agendamento, Guid Recebimento)> AtendidoEPagoAsync(DateOnly dia, int hora, Guid? profissional = null)
    {
        var agendamento = await AtendidoAsync(dia, hora, profissional);
        return (agendamento, await PagoAsync(agendamento));
    }

    /// <summary>Pacote de 3 consultas por R$ 300,00 pago à vista no dia do relógio, e uma sessão usada no atendimento (R$ 100,00 a sessão).</summary>
    public async Task SessaoDePacoteAsync(Guid agendamentoAtendido)
    {
        var pacotes = A.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 300m, 90))).Valor;
        var pacote = (await pacotes.VenderAsync(new VendaDePacote(Paciente, catalogo))).Valor;
        var lido = (await pacotes.DoPacienteAsync(Paciente)).Single(p => p.Id == pacote);
        var dados = A.Servico<IDadosDoFinanceiro>();
        var parcela = (await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.Id == lido.TituloId)))!.Parcelas[0].Id;
        (await A.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, ContaDoBanco, A.Relogio.Hoje, 300m))).Sucesso.Should().BeTrue();
        (await A.Servico<IConsumoDePacote>().ConsumirPorAtendimentoAsync(agendamentoAtendido)).Valor!.Usadas.Should().Be(1);
    }

    /// <summary>Uma guia de consulta (R$ 150,00) da médica, atendida e baixada no dia do relógio, com a regra de 60% do faturado no convênio.</summary>
    public async Task<Guid> GuiaDoConvenioAsync()
    {
        var convenio = await A.Servico<IServicoDeConvenios>().CriarAsync(
            new DadosDoConvenioDeFaturamento(await A.ContraparteAsync("Convênio Dia Fictício", TipoDeContraparte.Convenio), "123456", await A.CategoriaAsync("1.03")));
        convenio.Sucesso.Should().BeTrue(convenio.Mensagem);
        (await A.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio.Valor, "10101012", "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await Repasses.IncluirRegraAsync(new NovaRegraDeRepasse(Medica, null, null, TipoDeRepasse.Percentual, 60m, BaseDoRepasse.Faturado, new DateOnly(2026, 1, 1),
            OrigemDaRegra.Convenio))).Sucesso.Should().BeTrue();
        var guia = await A.Servico<IServicoDeGuias>().CriarAsync(new DadosDaGuia(TipoDeGuia.Consulta, convenio.Valor, Paciente, "Paciente Exemplo Dia", "0001234500",
            new DateOnly(2027, 6, 30), A.Relogio.Hoje, MedicaNaGuia, null, null, [("10101012", null, 1)], null, TipoDeConsulta.Primeira));
        guia.Sucesso.Should().BeTrue(guia.Mensagem);
        (await A.Servico<IServicoDeGuias>().MarcarProntaAsync(guia.Valor)).Sucesso.Should().BeTrue();
        (await A.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(A.Relogio.Hoje, [new BaixaDeGuia(guia.Valor, "D-1")]))).Sucesso.Should().BeTrue();
        return guia.Valor;
    }

    /// <summary>Fecha o dia da médica, com vencimento no próprio dia (ou hoje, se o dia já passou), e confere que deu certo.</summary>
    public async Task<FechamentoDeRepasse> FecharDiaAsync(DateOnly dia, Guid? profissional = null)
    {
        var vencimento = dia < A.Relogio.Hoje ? A.Relogio.Hoje : dia;
        var r = await Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(profissional ?? Medica, dia, vencimento));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return await A.Banco().Set<FechamentoDeRepasse>().SingleAsync(f => f.Id == r.Valor);
    }

    public Task<int> ContasDeRepasseAsync() => A.Banco().Set<Titulo>().CountAsync(t => t.Origem == OrigemDoTitulo.Repasse);

    public static string ChaveDoDia(Guid profissional, DateOnly dia, Guid fechamento) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"repasse:{profissional:N}:{dia:yyyy-MM-dd}:{fechamento:N}");

    public ValueTask DisposeAsync() => A.DisposeAsync();
}
