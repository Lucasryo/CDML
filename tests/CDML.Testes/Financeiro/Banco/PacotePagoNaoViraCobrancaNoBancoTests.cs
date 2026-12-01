using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portal;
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
/// Teste de uso de 01/12/2026, num PostgreSQL de verdade (dados fictícios; hoje é quinta, 12/11/2026).
/// B62: as sessões de um pacote já pago, marcadas no fluxo "Vender pacote", nunca viram cobrança: nem conta prevista, nem "A pagar"
/// no portal. D2: a consulta avulsa já paga no balcão não é contada como sessão do pacote (nem no "já tem horário", nem na baixa).
/// </summary>
public class PacotePagoNaoViraCobrancaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static async Task PrecoDaConsultaAsync(AmbienteComBanco a) =>
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta exemplo", 120m,
            new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();

    private static async Task<Guid> PacotePagoAsync(AmbienteComBanco a, Guid paciente)
    {
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Pacote fictício de 5 consultas", TipoDeAgendamento.Consulta, null, 5, 480m, 90))).Valor;
        var venda = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        return venda.Valor;
    }

    [FatoComBanco]
    public async Task Sessoes_do_pacote_pago_nao_viram_conta_prevista_nem_cobranca_no_portal()
    {
        var (a, prof, paciente) = await PacotesNoBancoTests.MontarAsync();
        await using var _ = a;
        await PrecoDaConsultaAsync(a);
        await PacotePagoAsync(a, paciente);

        var pedido = new PedidoDeSessoes(paciente, prof, [DayOfWeek.Monday, DayOfWeek.Thursday], new TimeOnly(11, 0), 4, Hoje.AddDays(1), PeloPacote: true);
        var marcadas = await a.Servico<IServicoDaMarcacao>().MarcarSessoesAsync(pedido);
        marcadas.Sucesso.Should().BeTrue(marcadas.Mensagem);
        marcadas.Valor!.Marcadas.Should().HaveCount(4);

        var banco = a.Banco();
        var sessoes = await banco.Set<Agendamento>().Where(x => x.SerieId == marcadas.Valor.SerieId).Select(x => x.Id).ToListAsync();
        var chaves = sessoes.Select(ServicoDoBalcao.ChaveDoAtendimento).ToList();
        (await banco.Set<Titulo>().CountAsync(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem) && t.CanceladoEm == null))
            .Should().Be(0, "a sessão de pacote pago não cria conta prevista ao marcar (regra de 20/11)");

        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        (await portal.PendenciasAsync(paciente)).Should().BeEmpty("o pacote foi pago em dinheiro e as 4 sessões são dele: nada em aberto no portal");
        var consultas = (await portal.ConsultasAsync(paciente)).Where(c => sessoes.Contains(c.AgendamentoId)).ToList();
        consultas.Should().HaveCount(4).And.OnlyContain(c => c.PeloPacote && !c.Pago, "a sessão aparece como \"Pacote · já pago\", nunca \"A pagar\"");

        // Controle: outra paciente, sem pacote, com consulta marcada: o portal continua cobrando o preço da tabela.
        var outra = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Avulsa", null, new DateOnly(1990, 3, 4),
            RecepcaoNoBancoTests.Cpf("518237463"), SexoDoPaciente.Feminino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(outra, prof, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null)))
            .Sucesso.Should().BeTrue();
        (await portal.PendenciasAsync(outra)).Should().ContainSingle().Which.Valor.Should().Be(120m);
        (await portal.ConsultasAsync(outra)).Should().ContainSingle().Which.PeloPacote.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Consulta_avulsa_ja_paga_nao_conta_como_sessao_do_pacote()
    {
        var (a, prof, paciente) = await PacotesNoBancoTests.MontarAsync();
        await using var _ = a;
        await PrecoDaConsultaAsync(a);

        // A consulta de hoje, avulsa, paga por PIX no balcão ANTES da venda do pacote.
        var hoje = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        var pago = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(hoje, null, 0m, null, [new ParteInformada(FormaNoBalcao.Pix, 120m)], true, Guid.NewGuid()));
        pago.Sucesso.Should().BeTrue(pago.Mensagem);
        await PacotePagoAsync(a, paciente);

        var dados = a.Servico<IDadosDoFinanceiro>();
        var saldo = (await PacoteQueCobre.ParaMarcarAsync(dados, paciente, TipoDeAgendamento.Consulta, null, Hoje, default, todos: true))!;
        (saldo.JaMarcadas, saldo.SemHorario).Should().Be((0, 5), "a consulta avulsa paga não é sessão do pacote: as 5 continuam a marcar");
        var agendamento = await dados.PrimeiroAsync(dados.Ler<Agendamento>().Where(x => x.Id == hoje));
        (await PacoteQueCobre.DoAtendimentoAsync(dados, agendamento!, Hoje, default)).Should().BeNull("o pacote não cobre (nem gasta sessão com) o que já foi pago avulso");

        // Controle: uma consulta marcada SEM pagamento continua sendo do pacote (já tem horário).
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje.AddDays(4), new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null)))
            .Sucesso.Should().BeTrue();
        var depois = (await PacoteQueCobre.ParaMarcarAsync(dados, paciente, TipoDeAgendamento.Consulta, null, Hoje, default, todos: true))!;
        (depois.JaMarcadas, depois.SemHorario).Should().Be((1, 4));
    }
}
