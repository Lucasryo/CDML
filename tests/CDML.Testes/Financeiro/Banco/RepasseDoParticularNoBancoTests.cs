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
/// O repasse do particular (clínica popular: a maior parte do mês é particular) num PostgreSQL de verdade, dados fictícios.
/// Hoje é quinta, 12/11/2026. Regra: 40% do que entrou no particular. Um atendimento pago no balcão (R$ 350,00), uma sessão de
/// pacote pago (R$ 300,00 por 3 sessões), um atendido que ainda não pagou e um ajuste de + R$ 10,00.
/// </summary>
public class RepasseDoParticularNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid prof, Guid paciente, int hora)
    {
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static async Task AtenderAsync(AmbienteComBanco a, Guid agendamento)
    {
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(agendamento, new ConferenciaDaChegada("(11) 90000-0003", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(agendamento)).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Previa_e_fechamento_do_particular_com_balcao_sessao_de_pacote_ajuste_e_o_que_ficou_de_fora()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Particular", TipoDeContraparte.Profissional);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Particular", "CRM", "654322", "SP", "225125", "Clínica geral", quemRecebe))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Repasse", null, new DateOnly(1982, 4, 9),
            RecepcaoNoBancoTests.Cpf("518237463"), SexoDoPaciente.Masculino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        var regra = await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(prof, null, null, TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);

        a.Relogio.Hoje = Hoje.AddDays(-1);
        var pago = await MarcarAsync(a, prof, paciente, 9);
        var sessao = await MarcarAsync(a, prof, paciente, 10);
        var semPagar = await MarcarAsync(a, prof, paciente, 11);
        a.Relogio.Hoje = Hoje;
        await AtenderAsync(a, pago);
        await AtenderAsync(a, sessao);
        await AtenderAsync(a, semPagar);

        // Balcão: R$ 350,00 do atendimento.
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        var recebido = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(pago, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 350m)], false, Guid.NewGuid()));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);

        // Pacote de 3 sessões por R$ 300,00, pago à vista; uma sessão usada no atendimento.
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 300m, 90))).Valor;
        var pacote = (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo))).Valor;
        var lido = (await pacotes.DoPacienteAsync(paciente)).Single(p => p.Id == pacote);
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        var parcela = (await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.Id == lido.TituloId)))!.Parcelas[0].Id;
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, Hoje, 300m))).Sucesso.Should().BeTrue();
        (await a.Servico<IConsumoDePacote>().ConsumirPorAtendimentoAsync(sessao)).Valor!.Usadas.Should().Be(1);

        var ajuste = await a.Servico<IServicoDeRepasses>().IncluirAjusteAsync(new NovoAjusteDeRepasse(prof, 2026, 11, 10m, "Plantão de sábado combinado"));
        ajuste.Sucesso.Should().BeTrue(ajuste.Mensagem);

        var previa = (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(prof, 2026, 11))!;
        previa.Producao.Select(l => (l.Origem, l.ValorBase, l.Valor)).Should().BeEquivalentTo(new[]
        {
            (OrigemDaProducao.Particular, 350m, 140m),
            (OrigemDaProducao.SessaoDePacote, 100m, 40m),
            (OrigemDaProducao.Ajuste, 10m, 10m),
        }, o => o.WithoutStrictOrdering());
        previa.TotalDoParticular.Should().Be(180m);
        previa.Total.Should().Be(190m);
        previa.ParticularDeFora.Should().ContainSingle(f => f.MotivoDoParticular == MotivoDoParticularDeFora.AguardandoPagamento);

        // Fechar grava as linhas do particular e a conta a pagar; o mesmo atendimento não entra em outro fechamento.
        (await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, new DateOnly(2026, 12, 5)))).Sucesso.Should().BeFalse("o mês ainda não terminou");
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var fechado = await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, new DateOnly(2026, 12, 5)));
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        var depois = (await a.Servico<IServicoDeRepasses>().CalcularPreviaAsync(prof, 2026, 11))!;
        depois.Fechamento.Should().NotBeNull();
        depois.Total.Should().Be(190m, "o fechado é o que estava na prévia");
    }
}
