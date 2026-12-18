using CDML.Aplicacao.Analise.Metas;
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
/// v120, o RDO filtrado por profissional, num PostgreSQL de verdade, calculado à mão (horário fictício de segunda a sexta, 08:00–10:00
/// de 30 min = 4 horários por dia; hoje = quinta, 12/11/2026):
/// <list type="bullet">
/// <item>Dra. Um: atendida e paga na segunda 09/11 (R$ 200) e hoje às 08:00 (R$ 200 − R$ 50 de desconto = R$ 150);</item>
/// <item>Dr. Dois: hoje às 09:00 atendido e pago (R$ 200);</item>
/// <item>Dr. Três: ninguém marcado;</item>
/// <item>sem atendimento: pacote vendido (R$ 900), conta a receber (R$ 120) e uma saída (R$ 30), hoje.</item>
/// </list>
/// Clínica hoje: 150 + 200 + 900 + 120 = 1370. Um 150 (350 no mês) + Dois 200 + fora do filtro 1020 = 1370 (1570 no mês).
/// Oferta: a clínica, 3 profissionais × 4 por dia útil; a Dra. Um, só 09/11 e 12/11 (8); o Dr. Dois, 4; o Dr. Três, nenhum.
/// </summary>
public class RdoPorProfissionalNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateOnly Segunda = new(2026, 11, 9);

    [FatoComBanco]
    public async Task Filtrado_o_dinheiro_e_so_o_do_profissional_e_com_o_que_nao_tem_atendimento_fecha_com_a_clinica()
    {
        var (a, um, dois, _) = await CenarioAsync();
        await using var _a = a;
        var central = a.Servico<ICentralDeRelatorios>();
        Task<RelatorioPronto> Rdo(Guid? prof) => central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje, prof));

        var clinica = await Rdo(null);
        var doUm = await Rdo(um);
        var doDois = await Rdo(dois);

        Numero(clinica, "Recebido").Should().Be(1370m);
        Numero(doUm, "Recebido").Should().Be(150m, "só o balcão ligado aos atendimentos da Dra. Um");
        Numero(doDois, "Recebido").Should().Be(200m);
        clinica.Tabelas.Should().NotContain(t => t.Titulo == "Fora do filtro (sem profissional)");

        foreach (var (item, dia) in new[] { ("Venda de pacote", 900m), ("Outras entradas (sem atendimento)", 120m), ("Saídas do balcão (saiu)", 30m) })
        {
            Linha(doUm, "Fora do filtro (sem profissional)", item).Skip(1).Should().Equal(dia, dia);
            Linha(doDois, "Fora do filtro (sem profissional)", item).Skip(1).Should().Equal(dia, dia);
        }

        // A soma fecha: no dia e no acumulado.
        foreach (var coluna in new[] { 1, 2 })
        {
            decimal Total(RelatorioPronto r) => (decimal)Tabela(r, "Recebimentos por forma").Total![coluna]!;
            decimal Fora(string item) => (decimal)Linha(doUm, "Fora do filtro (sem profissional)", item)[coluna]!;
            var fora = Fora("Venda de pacote") + Fora("Outras entradas (sem atendimento)");
            (Total(doUm) + Total(doDois) + fora).Should().Be(Total(clinica));
        }

        Linha(doUm, "Recebimentos por forma", "Dinheiro").Skip(1).Take(2).Should().Equal(0m, 200m);
        Linha(doUm, "Recebimentos por forma", "PIX").Skip(1).Take(2).Should().Equal(150m, 150m);
        Linha(doDois, "Recebimentos por forma", "PIX").Skip(1).Take(2).Should().Equal(0m, 0m);
        Valor(Linha(doUm, "Desconto e estorno", "Descontos (valor)")[1]).Should().Be(50m);
        Valor(Linha(doDois, "Desconto e estorno", "Descontos (valor)")[1]).Should().Be(0m, "o desconto é do atendimento da Dra. Um");
        Linha(doUm, "Recebimentos × antecipações", "Antecipado: pacotes vendidos")[1].Should().Be(0m);

        // Saídas não têm profissional: a lista filtrada fica vazia e diz por quê.
        var saidas = Tabela(doUm, "Saídas do balcão");
        saidas.Linhas.Should().BeEmpty();
        saidas.Vazio.Should().StartWith("Saída do balcão não tem profissional");
        Tabela(doUm, "Produção por profissional").Linhas.Should().ContainSingle();

        doUm.Avisos.Should().NotContain(x => x.Contains("clínica inteira", StringComparison.Ordinal)).And.Contain(x => x.StartsWith("Com filtro,", StringComparison.Ordinal));
        doUm.Ponte.Should().StartWith("Recebido R$ 150,00 = Faturado R$ 200,00");
    }

    [FatoComBanco]
    public async Task A_oferta_do_profissional_conta_so_os_dias_com_alguem_marcado()
    {
        var (a, um, dois, tres) = await CenarioAsync();
        await using var _a = a;
        var central = a.Servico<ICentralDeRelatorios>();
        async Task<(int Dia, int Acumulado)> Ofertados(Guid? prof)
        {
            var l = Linha(await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje, prof)), "Frequência e ocupação", "Horários ofertados");
            return ((int)Valor(l[1]), (int)Valor(l[2]));
        }

        (await Ofertados(null)).Should().Be((12, 96), "a clínica não mudou: 3 × 4 por dia; do dia 1º ao dia 12 são 8 dias úteis (sem o feriado de 02/11)");
        (await Ofertados(um)).Should().Be((4, 8), "09/11 e 12/11");
        (await Ofertados(dois)).Should().Be((4, 4));
        (await Ofertados(tres)).Should().Be((0, 0), "ninguém marcado: sem oferta, não vira ocupação zero");

        var vazio = await central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, Hoje, Hoje, tres));
        vazio.Numeros.Single(n => n.Rotulo == "Ocupação").Should().Match<NumeroDoRelatorio>(n => n.Valor == null && n.Apoio == "nenhum dia com marcação no período");
        Numero(vazio, "Recebido").Should().Be(0m);
    }

    [FatoComBanco]
    public async Task O_ritmo_do_profissional_segue_os_dias_da_clinica_e_nao_so_o_que_ja_esta_marcado()
    {
        var (a, um, _, _) = await CenarioAsync();
        await using var _a = a;

        // Faturado da Dra. Um até o dia 12: 2 × R$ 200. Novembro fictício tem 19 dias de atendimento; 8 já passaram: 400 × 19 ÷ 8 = 950.
        // Sem a proporção, a oferta do mês seria a mesma de hoje (nada marcado para a frente) e o ritmo diria R$ 400.
        (await a.Servico<IMetasDaClinica>().PainelAsync(um)).Ritmo.Should().Be("No ritmo atual, a receita fecha o mês em R$ 950,00.");
    }

    /// <summary>v122: a Gestão (Produção e agenda) compara com o RDO sobre este mesmo cenário.</summary>
    internal static async Task<(AmbienteComBanco A, Guid Um, Guid Dois, Guid Tres)> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta fictícia", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco fictício · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        async Task<Guid> Profissional(string nome, string registro) =>
            (await cadastros.CriarProfissionalAsync(new DadosDoProfissional(nome, "CRM", registro, "SP", "225125", "Clínica geral"))).Valor;
        var um = await Profissional("Dra. Fictícia Um", "654311");
        var dois = await Profissional("Dr. Fictício Dois", "654322");
        var tres = await Profissional("Dr. Fictício Três", "654333");
        a.Usuario.Entrar("Renata Gestora Fictícia", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.DarDesconto]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 200m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        await HorarioDaClinicaDeTeste.DefinirAsync(a, HorarioDaClinicaDeTeste.SegASex, 8, 10);

        var pacientes = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            pacientes.Add((await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente($"Paciente Fictícia do Filtro {i}", null, new DateOnly(1980 + i, 3, 14),
                RecepcaoNoBancoTests.Cpf($"51823760{i}"), SexoDoPaciente.Feminino, $"(11) 90000-02{i:D2}", null, null, null, false, false, false, null, null, null, null, null, null))).Valor);
        }

        async Task<Guid> Marcar(Guid paciente, Guid prof, DateOnly dia, int hora)
        {
            var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor!.AgendamentoId;
        }

        async Task AtenderEReceber(Guid ag, FormaNoBalcao forma, decimal desconto)
        {
            var atendimento = a.Servico<IServicoDoAtendimento>();
            (await atendimento.RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0200", null, null))).Sucesso.Should().BeTrue();
            (await atendimento.MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
            var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(ag, null, desconto, desconto > 0 ? "Desconto fictício" : null,
                [new ParteInformada(forma, 200m - desconto)], true, Guid.NewGuid()));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        a.Relogio.Hoje = new DateOnly(2026, 11, 6);
        var naSegunda = await Marcar(pacientes[0], um, Segunda, 8);
        var umHoje = await Marcar(pacientes[0], um, Hoje, 8);
        var doisHoje = await Marcar(pacientes[1], dois, Hoje, 9);
        a.Relogio.Hoje = Segunda;
        await AtenderEReceber(naSegunda, FormaNoBalcao.Dinheiro, 0m);
        a.Relogio.Hoje = Hoje;
        await AtenderEReceber(umHoje, FormaNoBalcao.Pix, 50m);
        await AtenderEReceber(doisHoje, FormaNoBalcao.CartaoDeDebito, 0m);

        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3", TipoDeAgendamento.Consulta, null, 3, 900m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(pacientes[2], catalogo, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)))).Sucesso.Should().BeTrue();
        var es = a.Servico<IServicoDasEntradasESaidas>();
        (await es.LancarSaidaAsync(new SaidaInformada(30m, FormaNoBalcao.Dinheiro, "Compra pequena fictícia", (await es.CategoriasDeSaidaAsync())[0].Id))).Sucesso.Should().BeTrue();
        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, pacientes[2], "Conta fictícia", null, await a.CategoriaAsync("1.01"),
            new DateOnly(2026, 10, 20), [new ParcelaInformada(120m, Hoje)]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, Hoje, 120m))).Sucesso.Should().BeTrue();
        return (a, um, dois, tres);
    }

    private static decimal Numero(RelatorioPronto r, string rotulo) => Convert.ToDecimal(r.Numeros.Single(n => n.Rotulo == rotulo).Valor, System.Globalization.CultureInfo.InvariantCulture);

    private static TabelaDoRelatorio Tabela(RelatorioPronto r, string titulo) => r.Tabelas.Single(t => t.Titulo == titulo);

    private static IReadOnlyList<object?> Linha(RelatorioPronto r, string titulo, string item) => Tabela(r, titulo).Linhas.Single(l => (string)l[0]! == item);

    private static decimal Valor(object? celula) => Convert.ToDecimal(celula is CelulaTipada c ? c.Valor : celula, System.Globalization.CultureInfo.InvariantCulture);
}
