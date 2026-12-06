using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Analise;

/// <summary>
/// v115, o resumo do dia da gestão no banco de verdade (dia fictício: quinta, 12/11/2026; consulta da profissional a R$ 350). Cada número
/// é conferido com a tela que já o mostra: a receita prevista com o relatório Receita prevista, o recebido e o faturado com o Radar (o
/// RDO), o vencido e o a pagar com o painel do Início. O custo das faltas segue a regra escrita em RegrasDoResumo.CustoDaFalta.
/// </summary>
public class ResumoDaGestaoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static async Task<Guid> PacienteAsync(AmbienteComBanco a, string nome, string cpf) =>
        (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1985, 5, 20), RecepcaoNoBancoTests.Cpf(cpf), SexoDoPaciente.Feminino,
            "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid profissional, Guid paciente, DateOnly dia, int hora)
    {
        var antes = a.Relogio.Hoje;
        a.Relogio.Hoje = dia;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        a.Relogio.Hoje = antes;
        return marcado.Valor!.AgendamentoId;
    }

    /// <summary>Chega e é atendido no dia marcado (o relógio vai ao dia e volta).</summary>
    private static async Task AtenderAsync(AmbienteComBanco a, Guid agendamento, DateOnly dia)
    {
        var antes = a.Relogio.Hoje;
        a.Relogio.Hoje = dia;
        var atendimento = a.Servico<IServicoDoAtendimento>();
        var ag = await a.Banco().Set<Agendamento>().FindAsync(agendamento);
        if (ag!.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado)
        {
            (await atendimento.RegistrarChegadaAsync(agendamento, new ConferenciaDaChegada("(11) 90000-0001", null, null))).Sucesso.Should().BeTrue();
        }

        (await atendimento.MarcarAtendidoAsync(agendamento)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = antes;
    }

    /// <summary>A falta só se registra depois da hora marcada: o relógio vai ao dia seguinte e volta.</summary>
    private static async Task FaltarAsync(AmbienteComBanco a, Guid agendamento, DateOnly dia)
    {
        var antes = a.Relogio.Hoje;
        a.Relogio.Hoje = dia.AddDays(1);
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(agendamento)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = antes;
    }

    private static async Task ReceberAsync(AmbienteComBanco a, Guid agendamento) =>
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)))).Sucesso.Should().BeTrue();

    [FatoComBanco]
    public async Task O_resumo_do_dia_bate_com_o_relatorio_o_Radar_e_o_painel_e_o_custo_das_faltas_segue_a_regra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var terca = Hoje.AddDays(-2);
        var outubro = new DateOnly(2026, 10, 20);

        // Hoje: o paciente do cenário pagou e foi atendido; a Bia foi atendida sem pagar; o Caio pagou ao marcar e faltou (o dinheiro
        // ficou: não custou nada); o Davi faltou sem pagar (custou R$ 350); o Fábio ainda vem às 16h.
        await ReceberAsync(a, c.Agendamento);
        await AtenderAsync(a, c.Agendamento, Hoje);
        var bia = await MarcarAsync(a, c.Profissional, await PacienteAsync(a, "Bia Deve Exemplo", "111444777"), Hoje, 12);
        await AtenderAsync(a, bia, Hoje);
        var caio = await MarcarAsync(a, c.Profissional, await PacienteAsync(a, "Caio Faltou Exemplo", "222555888"), Hoje, 13);
        await ReceberAsync(a, caio);
        await FaltarAsync(a, caio, Hoje);
        var davi = await MarcarAsync(a, c.Profissional, await PacienteAsync(a, "Davi Faltou Sem Pagar", "333666999"), Hoje, 14);
        await FaltarAsync(a, davi, Hoje);
        await MarcarAsync(a, c.Profissional, await PacienteAsync(a, "Fábio Vem Depois", "444777111"), Hoje, 16);

        // Terça (o último dia com atendimento antes de hoje): o Gil foi atendido e o Hugo faltou. Em outubro, dentro dos 30 dias, o Ivo veio.
        var gil = await MarcarAsync(a, c.Profissional, await PacienteAsync(a, "Gil Terça Exemplo", "555888222"), terca, 11);
        await AtenderAsync(a, gil, terca);
        var hugo = await MarcarAsync(a, c.Profissional, await PacienteAsync(a, "Hugo Terça Faltou", "666999333"), terca, 12);
        await FaltarAsync(a, hugo, terca);
        var ivo = await MarcarAsync(a, c.Profissional, await PacienteAsync(a, "Ivo Outubro Exemplo", "777111444"), outubro, 11);
        await AtenderAsync(a, ivo, outubro);

        a.Usuario.EntrarComoGestor();
        var r = await a.Servico<IResumoDaGestao>().DeHojeAsync();

        r.Dia.Should().Be(Hoje);
        r.Consultas.Should().Be(new ConsultasDeHoje(Marcadas: 5, Confirmadas: 2, Chegaram: 2, Atendidas: 2, Faltas: 2));
        r.Ultimos30Dias.Should().Be(new Comparecimento(2, 1), "Gil e Ivo vieram, Hugo faltou; hoje ainda não entra");
        r.Ultimos30Dias.Percentual.Should().Be(66.7m);
        r.UltimoDia.Should().Be(new ComparecimentoDoDia(terca, new Comparecimento(1, 1)));
        r.FaltasDoMes.Should().Be(new CustoDasFaltas(Faltas: 3, Valor: 700m, SemPreco: 0, SemCusto: 1), "Davi e Hugo, R$ 350 cada; o Caio já tinha pago");

        // Uma fonte por número: a prevista é a do relatório, o recebido e o faturado são os do Radar (RDO), as contas são as do painel.
        var prevista = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.ReceitaPrevista, Hoje, Hoje));
        r.Receita.Prevista.Should().Be(Convert.ToDecimal(prevista.Numeros.Single(n => n.Rotulo == "Receita prevista").Valor, System.Globalization.CultureInfo.InvariantCulture)).And.Be(1050m);
        r.Receita.SemPreco.Should().Be(0);
        var radar = await a.Servico<IRadarDoDia>().DoDiaAsync(Hoje);
        r.Receita.Recebida.Should().Be(radar.DoDia.Recebido).And.Be(700m);
        var painel = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        r.Contas.Should().Be(new ContasDoDia(painel.AReceberHoje.Valor, painel.AReceberHoje.Quantidade, painel.AReceberVencido.Valor, painel.AReceberVencido.Quantidade,
            painel.AReceberVencido.MaisAntigo, painel.APagarHoje.Valor, painel.APagarHoje.Quantidade));
        r.Glosas.Should().Be(new GlosasComPrazo(0, 0m, 0, null));
        r.Repasses.Should().Match<RepassesAFechar>(x => x.Ano == 2026 && x.Mes == 10, "a competência que já pode ser fechada é a do mês que acabou");

        var p = r.Profissionais.Should().ContainSingle().Subject;
        (p.Id, p.Nome, p.MarcadasHoje, p.AtendidasHoje).Should().Be((c.Profissional, "Dra. Exemplo Balcão", 5, 2));
        p.Ultimos30Dias.Should().Be(new Comparecimento(2, 1));
        p.ReceitaDoMes.Should().Be(radar.DoMes.Faturado).And.Be(1050m, "atendidos no mês: o do cenário, a Bia e o Gil");
        p.FaltasDoMes.Should().Be(r.FaltasDoMes);

        // Pede atenção: o que o Radar de hoje e o da terça apontam, uma linha por regra, na ordem do Radar.
        r.Atencao.Select(x => (x.Chave, x.Quantidade, x.Apoio)).Should().Equal(
            ("radar-2-2026-11-12", 1, "Caio Faltou Exemplo · hoje"),
            ("radar-7-2026-11-12", 1, "Bia Deve Exemplo · hoje"),
            ("radar-7-2026-11-10", 1, "Gil Terça Exemplo · terça, 10/11"));
        r.Atencao[1].Endereco.Should().Be($"recepcao?dia=2026-11-12&ag={bia}");
        r.AtencaoDeFora.Should().Be(0);
        r.SemMovimento.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Clinica_sem_horario_nem_conta_mostra_o_resumo_vazio_sem_numero_inventado()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Usuario.EntrarComoGestor();
        var r = await a.Servico<IResumoDaGestao>().DeHojeAsync();
        r.SemMovimento.Should().BeTrue();
        r.Ultimos30Dias.Percentual.Should().BeNull();
        (r.UltimoDia, r.FaltasDoMes, r.Atencao.Count).Should().Be((null, CustoDasFaltas.Nenhum, 0));
    }

    [FatoComBanco]
    public async Task Quem_nao_ve_o_financeiro_nao_le_o_resumo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var ler = () => a.Servico<IResumoDaGestao>().DeHojeAsync();
        await ler.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
