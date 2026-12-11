using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v118: "Trocar a forma" em Contas a receber, num PostgreSQL de verdade com dados fictícios. Só o recebimento de hoje, com o caixa
/// aberto; motivo obrigatório; trilha; o do balcão passa pelo serviço da Recepção.
/// </summary>
public class TrocaDeFormaNaContaNoBancoTests
{
    private const string Motivo = "Lançada a forma errada (fictício)";

    private static void Corrige(AmbienteComBanco a) =>
        a.Usuario.Entrar("Fernanda Financeiro", [.. UsuarioFalso.TodasAsPermissoes], Guid.NewGuid());

    private static async Task<Guid> FormaAsync(AmbienteComBanco a, TipoDeFormaDePagamento tipo) =>
        (await a.Banco().Set<FormaDePagamento>().AsNoTracking().Where(f => f.Tipo == tipo && f.Ativa).FirstAsync()).Id;

    /// <summary>Recebido no balcão em PIX; quem corrige é a conta do atendimento, em Contas a receber.</summary>
    private static async Task<(Cenario C, Guid Recebimento, Guid Movimento)> NoBalcaoAsync(params ParteInformada[] partes)
    {
        var c = await CenarioAsync();
        var recebido = (await c.A.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(c.Agendamento, partes))).Valor!;
        var r = await c.A.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(x => x.Id == recebido.RecebimentoId);
        return (c, r.Id, r.Partes[^1].MovimentoId);
    }

    [FatoComBanco]
    public async Task Recebimento_do_balcao_troca_pelo_servico_da_recepcao_com_motivo_e_trilha()
    {
        var (c, recebimento, movimento) = await NoBalcaoAsync(new ParteInformada(FormaNoBalcao.Pix, 350m));
        await using var a = c.A;
        var contas = a.Servico<IServicoDasContasSimples>();
        var debito = await FormaAsync(a, TipoDeFormaDePagamento.CartaoDeDebito);

        a.Usuario.Entrar("Sem Permissão", [PermissoesDoFinanceiro.Ver], Guid.NewGuid());
        (await contas.TrocarFormaAsync(movimento, debito, Motivo)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);

        // A permissão da Recepção basta: não precisa ver o financeiro.
        a.Usuario.Entrar("Joana Recepção", [PermissoesDoFinanceiro.CorrigirFormaDePagamento], Guid.NewGuid());
        var opcoes = await contas.FormasParaTrocarAsync(movimento);
        opcoes.Recusa.Should().BeNull();
        opcoes.Opcoes.Select(o => o.Id).Should().Contain(debito).And.NotContain(await FormaAsync(a, TipoDeFormaDePagamento.Pix));
        (await contas.TrocarFormaAsync(movimento, debito, " ")).Campo.Should().Be("motivo");
        (await contas.TrocarFormaAsync(movimento, null, Motivo)).Campo.Should().Be("forma");
        (await contas.TrocarFormaAsync(movimento, debito, new string('a', 301))).Campo.Should().Be("motivo", "o servidor também limita o motivo");

        var feita = await contas.TrocarFormaAsync(movimento, debito, Motivo);
        feita.Sucesso.Should().BeTrue(feita.Mensagem);
        (await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(x => x.Id == recebimento)).Partes.Single().Forma.Should().Be(FormaNoBalcao.CartaoDeDebito);
        var m = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync();
        (m.Id, m.FormaDePagamentoId, m.Valor).Should().Be((movimento, debito, 350m), "o mesmo lançamento, sem devolver nem receber de novo");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "balcao.forma-trocada")).Motivo.Should().Be(Motivo);
    }

    [FatoComBanco]
    public async Task Outro_dia_ou_caixa_fechado_manda_devolver_mesmo_para_quem_pode_tudo()
    {
        var (c, recebimento, movimento) = await NoBalcaoAsync(new ParteInformada(FormaNoBalcao.Pix, 350m));
        await using var a = c.A;
        var contas = a.Servico<IServicoDasContasSimples>();
        Corrige(a);
        var debito = await FormaAsync(a, TipoDeFormaDePagamento.CartaoDeDebito);

        var hoje = a.Relogio.Hoje;
        a.Relogio.Hoje = hoje.AddDays(1);
        (await contas.FormasParaTrocarAsync(movimento)).Recusa.Should().Be(ServicoDasContasSimples.SoODeHoje);
        (await contas.TrocarFormaAsync(movimento, debito, Motivo)).Mensagem.Should().Be(ServicoDasContasSimples.SoODeHoje);

        a.Relogio.Hoje = hoje;
        var banco = a.Banco();
        var r = await banco.Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(x => x.Id == recebimento);
        (await banco.Set<SessaoDeCaixa>().SingleAsync(s => s.Id == r.SessaoDeCaixaId))
            .FecharAutomaticamente(100m, new DateTimeOffset(hoje.ToDateTime(new TimeOnly(23, 0)), TimeSpan.FromHours(-3)));
        await banco.SaveChangesAsync();
        (await contas.TrocarFormaAsync(movimento, debito, Motivo)).Mensagem.Should().Be(ServicoDasContasSimples.SoODeHoje);

        (await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(x => x.Id == recebimento)).Partes.Single().Forma.Should().Be(FormaNoBalcao.Pix);
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(1, "recusada, nada nasce");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "balcao.forma-trocada")).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Pagamento_dividido_manda_corrigir_a_divisao()
    {
        var (c, _, movimento) = await NoBalcaoAsync(new ParteInformada(FormaNoBalcao.Dinheiro, 100m), new ParteInformada(FormaNoBalcao.Pix, 250m));
        await using var a = c.A;
        Corrige(a);
        (await a.Servico<IServicoDasContasSimples>().FormasParaTrocarAsync(movimento)).Recusa.Should().Be(ServicoDasContasSimples.Dividido);
    }

    /// <summary>Recebido pela própria lista (sem comprovante do balcão): muda só a forma; o valor, a conta e o título ficam.</summary>
    [FatoComBanco]
    public async Task Recebido_pela_lista_muda_so_a_forma_e_grava_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Corrige(a);
        var contas = a.Servico<IServicoDasContasSimples>();
        var quem = await a.ContraparteAsync("Convênio Exemplo", TipoDeContraparte.Convenio);
        var criada = await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Receber, quem, 120m, a.Relogio.Hoje));
        criada.Sucesso.Should().BeTrue(criada.Mensagem);
        var parcela = (await a.Banco().Set<Titulo>().Include(t => t.Parcelas).AsNoTracking().SingleAsync(t => t.Id == criada.Valor)).Parcelas.Single().Id;
        var pix = await FormaAsync(a, TipoDeFormaDePagamento.Pix);
        var recebido = await contas.PagarAsync(parcela, Guid.NewGuid(), formaId: pix);
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        var antes = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == recebido.Valor);

        var debito = await FormaAsync(a, TipoDeFormaDePagamento.CartaoDeDebito);
        var feita = await contas.TrocarFormaAsync(antes.Id, debito, Motivo);
        feita.Sucesso.Should().BeTrue(feita.Mensagem);

        var depois = await a.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == antes.Id);
        (depois.FormaDePagamentoId, depois.ContaFinanceiraId, depois.Valor).Should().Be((debito, antes.ContaFinanceiraId, 120m));
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(1);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == ServicoDasContasSimples.AcaoDaForma);
        trilha.Motivo.Should().Be(Motivo);
        trilha.Resumo.Should().Contain("Contas a receber").And.Contain("120,00");
    }
}
