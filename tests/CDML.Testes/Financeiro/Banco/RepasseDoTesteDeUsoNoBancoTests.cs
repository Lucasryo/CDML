using CDML.Aplicacao.Analise.Relatorios;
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

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Teste de uso do Master (01/12/2026), num PostgreSQL de verdade com dados fictícios. Hoje é quinta, 12/11/2026.
/// B63: a consulta paga avulsa de paciente com pacote ativo entrava 2 vezes no repasse (o particular e uma sessão baixada do pacote).
/// Repasses › "sem regra": o mês traz o particular pago e ainda não repassado de antes; a regra vale pela data do atendimento.
/// </summary>
public class RepasseDoTesteDeUsoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private sealed record Cenario(AmbienteComBanco A, Guid Prof, Guid Paciente, Guid Banco);

    private static async Task<Cenario> MontarAsync(DateOnly regraDesde)
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Repasse", TipoDeContraparte.Profissional);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Repasse", "CRM", "654323", "SP", "225125", "Clínica geral", quemRecebe))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 120m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Avulsa", null, new DateOnly(1982, 4, 9),
            RecepcaoNoBancoTests.Cpf("518237464"), SexoDoPaciente.Feminino, "(11) 90000-0004", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(prof, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Recebido,
            regraDesde, OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();
        return new Cenario(a, prof, paciente, banco);
    }

    private static async Task<Guid> MarcarEReceberAsync(AmbienteComBanco a, Guid prof, Guid paciente, DateOnly dia, int hora)
    {
        a.Relogio.Hoje = dia;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var id = marcado.Valor!.AgendamentoId;
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Pix, 120m)], true, Guid.NewGuid())))
            .Sucesso.Should().BeTrue();
        return id;
    }

    private static async Task AtenderAsync(AmbienteComBanco a, Guid agendamento)
    {
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(agendamento, new ConferenciaDaChegada("(11) 90000-0004", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(agendamento)).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Consulta_paga_avulsa_de_paciente_com_pacote_entra_uma_vez_no_repasse_e_nao_baixa_sessao()
    {
        var (a, prof, paciente, _) = await MontarAsync(new DateOnly(2026, 1, 1));
        await using var _a = a;

        // A consulta de hoje, paga por PIX no balcão; depois a paciente compra o pacote (pago em dinheiro); depois é atendida.
        var avulsa = await MarcarEReceberAsync(a, prof, paciente, Hoje, 10);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Pacote fictício de 5 retornos", TipoDeAgendamento.Consulta, null, 5, 480m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)))).Sucesso.Should().BeTrue();
        await AtenderAsync(a, avulsa);

        (await a.Banco().Set<ConsumoDePacote>().CountAsync(c => c.AgendamentoId == avulsa && c.DevolvidoEm == null))
            .Should().Be(0, "a consulta já paga avulsa não gasta sessão do pacote");
        var previa = (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(prof, 2026, 11))!;
        previa.Producao.Where(l => l.AgendamentoId == avulsa).Select(l => (l.Origem, l.ValorBase, l.Valor)).Should()
            .Equal([(OrigemDaProducao.Particular, 120m, 60m)], "uma vez só no repasse: o particular pago, sem a sessão do pacote");
    }

    [FatoComBanco]
    public async Task Sem_regra_diz_que_e_na_data_do_atendimento_e_o_periodo_dos_atendimentos()
    {
        // A regra começa em 10/11; dois atendimentos de antes (03/11 e 05/11), pagos e não repassados; um de depois (11/11).
        var (a, prof, paciente, _) = await MontarAsync(new DateOnly(2026, 11, 10));
        await using var _a = a;
        foreach (var (dia, hora) in new[] { (new DateOnly(2026, 11, 3), 11), (new DateOnly(2026, 11, 5), 11), (new DateOnly(2026, 11, 11), 11) })
        {
            await AtenderAsync(a, await MarcarEReceberAsync(a, prof, paciente, dia, hora));
        }

        a.Relogio.Hoje = Hoje;
        var previa = (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(prof, 2026, 11))!;
        previa.Producao.Where(l => l.Origem == OrigemDaProducao.Particular).Should().ContainSingle("só o de 11/11 tem regra na data");
        var semRegra = previa.ParticularDeFora.Should().ContainSingle(f => f.MotivoDoParticular == MotivoDoParticularDeFora.SemRegra).Subject;
        semRegra.Guias.Should().Be(2, "dois atendimentos sem regra na data");
        // v123 (R3-15): o pop-out diz o mesmo motivo da linha (de antes da regra), com o período e a saída.
        semRegra.Frase.Should().Contain(", de 03/11 a 05/11/2026) de antes de 10/11/2026, quando a regra começa").And.Contain("a regra precisa valer desde 03/11/2026");
    }

    /// <summary>
    /// F1 (teste de uso do Master, 01/12/2026): o RDO dizia "Faturado R$ 216", o repasse "R$ 336 produzidos" e o ticket "R$ 120 = faturado
    /// ÷ 1". Um dia montado: a consulta paga avulsa (de quem depois comprou pacote), outra consulta paga e uma sessão do pacote, as três
    /// atendidas. Faturado do RDO = produção do repasse; o ticket diz o numerador de verdade (a sessão de pacote fica fora).
    /// </summary>
    [FatoComBanco]
    public async Task Rdo_repasse_e_ticket_medio_batem_no_mesmo_dia()
    {
        var (a, prof, paciente, _) = await MontarAsync(new DateOnly(2026, 1, 1));
        await using var _a = a;
        var avulsa = await MarcarEReceberAsync(a, prof, paciente, Hoje, 10);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Pacote fictício de 5 retornos", TipoDeAgendamento.Consulta, null, 5, 480m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)))).Sucesso.Should().BeTrue();
        var sessao = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(11, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        var outra = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Outra", null, new DateOnly(1979, 2, 3),
            RecepcaoNoBancoTests.Cpf("518237465"), SexoDoPaciente.Masculino, "(11) 90000-0005", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var paga = await MarcarEReceberAsync(a, prof, outra, Hoje, 12);
        foreach (var id in new[] { avulsa, sessao, paga }) await AtenderAsync(a, id);

        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));
        decimal Numero(string rotulo) => Convert.ToDecimal(rdo.Numeros.Single(n => n.Rotulo == rotulo).Valor, System.Globalization.CultureInfo.InvariantCulture);
        var previa = (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(prof, 2026, 11))!;

        Numero("Atendimentos realizados").Should().Be(3);
        previa.Producao.Select(l => l.AgendamentoId).Distinct().Should().HaveCount(3, "os mesmos 3 atendimentos, cada um uma vez");
        Numero("Faturado").Should().Be(336m, "120 + 120 das consultas pagas + 96 da sessão (480 ÷ 5)");
        previa.Producao.Sum(l => l.ValorBase).Should().Be(Numero("Faturado"), "o produzido do repasse é o faturado do RDO");
        Numero("Ticket médio").Should().Be(120m, "240 das 2 consultas ÷ 2: a sessão de pacote fica fora do ticket");
        rdo.Numeros.Single(n => n.Rotulo == "Ticket médio").Apoio.Should().Be("R$ 240,00 ÷ 2 atendimentos com valor (sessão de pacote e atendimento sem valor ficam fora)");
    }
}
