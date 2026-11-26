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

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// O RDO e as definições decididas pelo Chefe (Shared/CDML/caixa-simples/CONTRATO.md, 26/11/2026), num PostgreSQL de verdade, com um
/// dia fictício calculado à mão (quinta, 12/11/2026; grade 08:00–10:00 de 30 min = 4 horários ofertados):
/// <list type="bullet">
/// <item>08:00 atendido, Consulta R$ 200, pago no PIX;</item>
/// <item>08:30 atendido, Consulta R$ 200, saiu sem pagar;</item>
/// <item>09:00 falta;</item>
/// <item>09:30 cancelado;</item>
/// <item>encaixe às 08:00, atendido, Consulta R$ 200, pago em dinheiro;</item>
/// <item>e o Retorno de ONTEM (R$ 90), atendido ontem e não pago (o balcão não recebe atendimento de dia que já passou).</item>
/// </list>
/// Agendados = marcados − cancelados = 4 (falta e encaixe contam); ocupados = agendados = 4; ocupação = 4 ÷ 4 = 100% (o encaixe não
/// soma na oferta); realizados = 3; % falta = 1 ÷ 4 = 25%; % cancelamento = 1 ÷ (4 + 1) = 20%. Recebido (pela data do recebimento) =
/// 200 + 200 = 400; faturado (realizados do dia) = 3 × 200 = 600; a receber = 200 (saiu sem pagar); ticket médio = 400 ÷ 3 (realizados com
/// faturado &gt; 0, inclui quem saiu sem pagar) = 133,33. A saída lançada (R$ 30) não entra no recebido. No mês entra o Retorno de ontem:
/// realizados 4, faturado 690, recebido 400, ticket 400 ÷ 4 = 100,00. Regras confirmadas pelo Financeiro (26/11).
/// </summary>
public class RdoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Ontem = Hoje.AddDays(-1);

    [FatoComBanco]
    public async Task O_rdo_do_dia_tem_os_numeros_das_definicoes_calculados_a_mao()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco fictício · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Fictícia do RDO", "CRM", "654377", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora Fictícia", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 200m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Retorno, null, null, "Retorno", 90m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(10, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();

        var pacientes = new List<Guid>();
        for (var i = 0; i < 6; i++)
        {
            pacientes.Add((await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente($"Paciente Fictícia do RDO {i}", null, new DateOnly(1980 + i, 3, 14),
                RecepcaoNoBancoTests.Cpf($"51823750{i}"), SexoDoPaciente.Feminino, $"(11) 90000-01{i:D2}", null, null, null, false, false, false, null, null, null, null, null, null))).Valor);
        }

        var agenda = a.Servico<IServicoDaAgenda>();
        var atendimento = a.Servico<IServicoDoAtendimento>();
        var balcao = a.Servico<IServicoDoBalcao>();
        async Task<Guid> MarcarAsync(Guid paciente, DateOnly dia, int h, int m, TipoDeAgendamento tipo = TipoDeAgendamento.Consulta, bool encaixe = false)
        {
            var r = await agenda.MarcarAsync(new DadosDoAgendamento(paciente, prof, dia, new TimeOnly(h, m), tipo, null, encaixe));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor!.AgendamentoId;
        }

        async Task AtenderAsync(Guid ag)
        {
            (await atendimento.RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0100", null, null))).Sucesso.Should().BeTrue();
            (await atendimento.MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        }

        PagamentoNoBalcao Pagamento(Guid ag, FormaNoBalcao forma, decimal valor) =>
            new(ag, null, 0m, null, [new ParteInformada(forma, valor)], PixConferido: true, Guid.NewGuid());

        // Ontem: o Retorno atendido e não pago.
        a.Relogio.Hoje = Ontem.AddDays(-1);
        var retornoDeOntem = await MarcarAsync(pacientes[5], Ontem, 8, 0, TipoDeAgendamento.Retorno);
        var p0800 = await MarcarAsync(pacientes[0], Hoje, 8, 0);
        var p0830 = await MarcarAsync(pacientes[1], Hoje, 8, 30);
        var p0900 = await MarcarAsync(pacientes[2], Hoje, 9, 0);
        var p0930 = await MarcarAsync(pacientes[3], Hoje, 9, 30);
        var encaixe = await MarcarAsync(pacientes[4], Hoje, 8, 0, encaixe: true);
        a.Relogio.Hoje = Ontem;
        await AtenderAsync(retornoDeOntem);

        // Hoje.
        a.Relogio.Hoje = Hoje;
        await AtenderAsync(p0800);
        (await balcao.ReceberAsync(Pagamento(p0800, FormaNoBalcao.Pix, 200m))).Sucesso.Should().BeTrue();
        await AtenderAsync(p0830);
        await AtenderAsync(encaixe);
        (await balcao.ReceberAsync(Pagamento(encaixe, FormaNoBalcao.Dinheiro, 200m))).Sucesso.Should().BeTrue();
        (await atendimento.RegistrarFaltaAsync(p0900)).Sucesso.Should().BeTrue();
        (await agenda.CancelarAsync(p0930, "Paciente fictícia desmarcou")).Sucesso.Should().BeTrue();
        var es = a.Servico<IServicoDasEntradasESaidas>();
        var categoria = (await es.CategoriasDeSaidaAsync())[0];
        (await es.LancarSaidaAsync(new SaidaInformada(30m, FormaNoBalcao.Dinheiro, "Compra pequena fictícia", categoria.Id))).Sucesso.Should().BeTrue();

        var rdo = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje));

        // Resumo (na ordem do contrato).
        rdo.Numeros.Select(n => n.Rotulo).Should().StartWith(["Atendimentos realizados", "Agendados", "Faltas", "Cancelamentos", "Encaixes"]);
        Numero(rdo, "Atendimentos realizados").Should().Be(3m);
        Numero(rdo, "Agendados").Should().Be(4m, "marcados − cancelados; a falta e o encaixe contam");
        Numero(rdo, "Faltas").Should().Be(1m);
        Numero(rdo, "Cancelamentos").Should().Be(1m);
        Numero(rdo, "Encaixes").Should().Be(1m);
        Porcento(Numero(rdo, "Ocupação")).Should().Be(100m, "4 ocupados ÷ 4 ofertados; o encaixe não soma na oferta");
        Numero(rdo, "Faturado").Should().Be(600m, "os 3 realizados de hoje a R$ 200");
        Numero(rdo, "Recebido").Should().Be(400m, "pela data do recebimento; a saída não entra");
        Numero(rdo, "A receber").Should().Be(200m, "o que saiu sem pagar");
        Numero(rdo, "Ticket médio").Should().Be(Math.Round(400m / 3m, 2), "recebido ÷ realizados com faturado > 0 (inclui quem saiu sem pagar)");

        // Ocupação por profissional: ofertados 4, ocupados 4, realizados 3, 100%, falta 25%, cancelamento 20%.
        var ocupacao = Tabela(rdo, "Ocupação por profissional");
        var linha = ocupacao.Linhas.Single(l => Equals(l[0], "Dra. Fictícia do RDO"));
        Valores(linha).Should().StartWith([4m, 4m, 3m]);
        Porcento(Coluna(ocupacao, linha, "Ocupação")).Should().Be(100m);
        (Coluna(ocupacao, linha, "Faltas"), Coluna(ocupacao, linha, "Cancelamentos")).Should().Be((1, 1));
        Porcento(Coluna(ocupacao, linha, "% falta")).Should().Be(25m, "faltas ÷ agendados = 1 ÷ 4");
        Porcento(Coluna(ocupacao, linha, "% cancelamento")).Should().Be(20m, "cancelados ÷ (agendados + cancelados) = 1 ÷ 5");

        // Faturado × recebido.
        var fxr = Tabela(rdo, "Faturado × recebido");
        Item(fxr, "Faturado no período").Should().Be(600m);
        Item(fxr, "A receber").Should().Be(200m);
        Item(fxr, "Recebido dos atendimentos do período").Should().Be(400m);

        // Recebimentos por forma e por quem lançou.
        var formas = Tabela(rdo, "Recebimentos por forma");
        formas.Total.Should().NotBeNull();
        formas.Total!.OfType<decimal>().Should().Contain(400m);
        Tabela(rdo, "Saídas e estornos").Linhas.Should().ContainSingle(l => l.OfType<decimal>().Contains(30m));

        // O dia não tem a linha por dia (só o mês).
        rdo.Tabelas.Should().NotContain(t => t.Titulo == "Por dia");
        rdo.Avisos.Should().Contain(x => x.Contains("recebido ÷ atendimentos realizados com valor", StringComparison.Ordinal));

        // O mês: o dia de hoje e o Retorno de ontem (atendido, não pago), com a linha "Por dia".
        var mes = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));
        Numero(mes, "Atendimentos realizados").Should().Be(4m, "os 3 de hoje e o Retorno de ontem");
        Numero(mes, "Recebido").Should().Be(400m);
        Numero(mes, "Faturado").Should().Be(690m, "600 de hoje + 90 de ontem");
        Numero(mes, "Ticket médio").Should().Be(100m, "400 ÷ 4 realizados com valor");
        var porDia = Tabela(mes, "Por dia");
        porDia.Linhas.Should().HaveCountGreaterThanOrEqualTo(2);
        porDia.Total!.OfType<decimal>().Should().Contain(400m).And.Contain(690m);
    }

    private static decimal? Numero(RelatorioPronto r, string rotulo) =>
        r.Numeros.Single(n => n.Rotulo == rotulo || n.Rotulo.StartsWith(rotulo + " (", StringComparison.Ordinal)).Valor switch
        {
            null => null,
            decimal d => d,
            int i => i,
            long l => l,
            double x => (decimal)x,
            var o => decimal.Parse(o.ToString()!, System.Globalization.CultureInfo.InvariantCulture),
        };

    /// <summary>A % pode vir como fração (1,00) ou como pontos (100): o teste compara em pontos.</summary>
    private static decimal? Porcento(object? v) => v switch
    {
        null => null,
        decimal d when d <= 1.5m => Math.Round(d * 100m, 2),
        decimal d => Math.Round(d, 2),
        double x when x <= 1.5 => Math.Round((decimal)x * 100m, 2),
        double x => Math.Round((decimal)x, 2),
        _ => null,
    };

    private static TabelaDoRelatorio Tabela(RelatorioPronto r, string titulo) => r.Tabelas.Single(t => t.Titulo == titulo);

    private static IEnumerable<decimal> Valores(IReadOnlyList<object?> linha) => linha.Skip(1).Select(v => v switch
    {
        int i => i,
        long l => l,
        decimal d => d,
        _ => -1m,
    });

    private static object? Coluna(TabelaDoRelatorio t, IReadOnlyList<object?> linha, string coluna)
    {
        var i = t.Colunas.Select((c, n) => (c, n)).Single(x => x.c.Rotulo == coluna).n;
        return linha[i];
    }

    private static decimal? Item(TabelaDoRelatorio t, string comeco) =>
        t.Linhas.Single(l => l[0] is string s && s.StartsWith(comeco, StringComparison.Ordinal))[1] as decimal?;
}
