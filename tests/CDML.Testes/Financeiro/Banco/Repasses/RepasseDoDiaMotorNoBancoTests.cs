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
/// Prova rápida do motor do repasse do dia (item 18 de financeiro-repasses.md) num PostgreSQL de verdade, dados fictícios. A bateria
/// completa está em RepasseDoDiaNoBancoTests. Hoje é quinta, 12/11/2026; regra: 40% do particular. Fecha o dia, recebe depois, fecha
/// de novo só o que faltou, e o mês leva só o que nenhum dia levou.
/// </summary>
public class RepasseDoDiaMotorNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static async Task<Guid> MarcarEAtenderAsync(AmbienteComBanco a, Guid prof, Guid paciente, int hora)
    {
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        a.Relogio.Hoje = Hoje;
        var id = r.Valor!.AgendamentoId;
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0004", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id)).Sucesso.Should().BeTrue();
        return id;
    }

    private static async Task ReceberAsync(AmbienteComBanco a, Guid agendamento)
    {
        var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(agendamento, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 350m)], false, Guid.NewGuid()));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    [FatoComBanco]
    public async Task Fecha_o_dia_de_hoje_fecha_de_novo_so_o_que_entrou_depois_e_o_mes_nao_repete()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo do Dia", TipoDeContraparte.Profissional);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo do Dia", "CRM", "654399", "SP", "225125", "Clínica geral", quemRecebe))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo do Dia", null, new DateOnly(1982, 4, 9),
            RecepcaoNoBancoTests.Cpf("518237471"), SexoDoPaciente.Masculino, "(11) 90000-0004", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        (await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(prof, null, null, TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();

        var repasses = a.Servico<IServicoDeRepasses>();
        var primeiro = await MarcarEAtenderAsync(a, prof, paciente, 9);
        var segundo = await MarcarEAtenderAsync(a, prof, paciente, 10);
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        await ReceberAsync(a, primeiro);

        // Hoje: um atendimento pago (40% de R$ 350,00) e um à espera do pagamento.
        var resumo = await repasses.ResumirDiaAsync(Hoje);
        resumo.Impedimento.Should().BeNull("o dia de hoje já pode fechar");
        resumo.Profissionais.Should().ContainSingle(p => p.ProfissionalId == prof).Which.AFechar.Should().Be(140m);
        var previa = (await repasses.CalcularPreviaDoDiaAsync(prof, Hoje))!;
        previa.Total.Should().Be(140m);
        previa.DeFora.Should().ContainSingle(f => f.MotivoDoParticular == MotivoDoParticularDeFora.AguardandoPagamento);
        (await repasses.ResumirDiaAsync(Hoje.AddDays(1))).Impedimento.Should().NotBeNull("amanhã ainda não chegou");

        var dia1 = await repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(prof, Hoje, Hoje));
        dia1.Sucesso.Should().BeTrue(dia1.Mensagem);
        var repetido = await repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(prof, Hoje, Hoje));
        repetido.Sucesso.Should().BeFalse("nada novo entrou");
        repetido.Mensagem.Should().Contain("tudo já foi fechado");

        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        var conta = (await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == CDML.Aplicacao.Financeiro.Servicos.ServicoDeRepasses.ChaveDoTituloDoDia(prof, Hoje, dia1.Valor))))!;
        conta.ValorTotal.Should().Be(140m);
        conta.Descricao.Should().Contain("12/11/2026");

        // Pago depois de fechar: aparece "a fechar" e entra num fechamento novo, só com o que faltou (também pelo lote).
        await ReceberAsync(a, segundo);
        (await repasses.CalcularPreviaDoDiaAsync(prof, Hoje))!.Total.Should().Be(140m);
        var lote = await repasses.PreverLoteDoDiaAsync(Hoje);
        lote.Dia.Should().Be(Hoje);
        lote.Impedimento.Should().BeNull();
        lote.Prontos.Should().ContainSingle(p => p.ProfissionalId == prof).Which.Valor.Should().Be(140m);
        var chave = Guid.NewGuid();
        var pedidoDoLote = new PedidoDeFechamentoDoDiaEmLote(Hoje, Hoje, [prof], chave, new Dictionary<Guid, decimal> { [prof] = 140m });
        var feito = await repasses.FecharDiaEmLoteAsync(pedidoDoLote);
        feito.Sucesso.Should().BeTrue(feito.Mensagem);
        feito.Valor!.Itens.Should().ContainSingle().Which.Desfecho.Should().Be(DesfechoNoLote.Fechado, feito.Valor.Itens[0].Frase);
        var deNovo = await repasses.FecharDiaEmLoteAsync(pedidoDoLote);
        deNovo.Valor!.Itens.Single().FechamentoId.Should().Be(feito.Valor.Itens[0].FechamentoId, "o mesmo pedido não fecha duas vezes");

        var doDia = (await repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == prof);
        (doDia.AFechar, doDia.Fechado, doDia.Fechamentos, doDia.Situacao).Should().Be((0m, 280m, 2, SituacaoDoRepasse.Fechado));

        // O mês: tudo já foi fechado por dia; fechar o mês não gera conta nova.
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var mes = (await repasses.CalcularPreviaAsync(prof, 2026, 11))!;
        (mes.Situacao, mes.Total, mes.TotalFechadoNoDia, mes.FechadosNoDia.Count).Should().Be((SituacaoDoRepasse.FechadoNoDia, 0m, 280m, 2));
        var resumoDoMes = await repasses.ResumirAsync(2026, 11);
        resumoDoMes.FechadoPorDia.Should().Be(280m);
        resumoDoMes.Profissionais.Single(p => p.ProfissionalId == prof).Situacao.Should().Be(SituacaoDoRepasse.FechadoNoDia);
        var semConta = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, new DateOnly(2026, 12, 5)));
        semConta.Sucesso.Should().BeFalse();
        semConta.Mensagem.Should().Contain("fechado por dia");

        // Com um ajuste, o mês fecha só o ajuste; o estorno do dia vale e libera o que ele levou.
        (await repasses.IncluirAjusteAsync(new NovoAjusteDeRepasse(prof, 2026, 11, 10m, "Plantão combinado"))).Sucesso.Should().BeTrue();
        var doMes = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, new DateOnly(2026, 12, 5)));
        doMes.Sucesso.Should().BeTrue(doMes.Mensagem);
        (await repasses.CalcularPreviaAsync(prof, 2026, 11))!.Total.Should().Be(10m);
        var estorno = await repasses.EstornarFechamentoAsync(dia1.Valor, "Conferência do dia");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        (await repasses.CalcularPreviaDoDiaAsync(prof, Hoje))!.Estornados.Should().ContainSingle(e => e.FechamentoId == dia1.Valor);
    }
}
