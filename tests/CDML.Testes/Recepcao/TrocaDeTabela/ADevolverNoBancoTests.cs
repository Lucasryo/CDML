using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Dominio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114 (decisão do Chefe, 05/12/2026): "Devolver R$ X" fica à vista na linha do dia e em Contas a receber, e some quando a
/// devolução é registrada. Caso: particular pago (R$ 280) vai para a assistência sem ANS (R$ 173): sobram R$ 107.
/// </summary>
public class ADevolverNoBancoTests
{
    private static async Task<(Cenario C, Guid Id)> PagoETrocadoAsync()
    {
        var c = await CenarioAsync();
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 280m));
        var r = await c.A.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, c.Assistencia, Motivo);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return (c, id);
    }

    /// <summary>A pendência pela lista (Contas a receber, Entradas e saídas) e pela linha do dia: as duas leituras batem.</summary>
    private static async Task PendenteAsync(Cenario c, Guid id, decimal? valor)
    {
        ComoRecepcao(c.A);
        var lista = await c.A.Servico<IDevolucoesPendentes>().ListarAsync();
        if (valor is null) lista.Should().BeEmpty();
        else lista.Should().ContainSingle().Which.Valor.Should().Be(valor.Value);
        (await c.A.Servico<IConsultasDaRecepcao>().AgendamentoAsync(id))!.ADevolver.Should().Be(valor);
    }

    [FatoComBanco]
    public async Task A_troca_marca_a_saida_ligada_baixa_e_a_saida_desfeita_volta_a_marcar()
    {
        var (c, id) = await PagoETrocadoAsync();
        await PendenteAsync(c, id, 107m);

        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao,
            PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.DevolverAoPaciente]);
        var balcao = c.A.Servico<IServicoDasEntradasESaidas>();
        var categoria = (await balcao.CategoriasDeSaidaAsync())[0].Id;
        var saida = await balcao.LancarSaidaAsync(new SaidaInformada(100m, FormaNoBalcao.Dinheiro, "Devolução fictícia", categoria, Guid.NewGuid(), ConfirmouNegativo: true, AgendamentoId: id));
        saida.Sucesso.Should().BeTrue(saida.Mensagem);
        await PendenteAsync(c, id, 7m);
        // A saída desce o recebido e o valor da conta; o movimento passa a ser dela (não conta como despesa).
        (await ContaUnicaAsync(c.A, id)).Should().Be((180m, 180m));
        var movimento = await c.A.Banco().Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == saida.Valor);
        movimento.TituloId.Should().NotBeNull();
        movimento.ValorPrincipal.Should().Be(-100m);

        c.A.Usuario.Entrar("Renata Gestora", [PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDoFinanceiro.Estornar]);
        var desfeita = await balcao.EstornarSaidaAsync(saida.Valor, "Lançada por engano (fictício)");
        desfeita.Sucesso.Should().BeTrue(desfeita.Mensagem);
        await PendenteAsync(c, id, 107m);
        (await ContaUnicaAsync(c.A, id)).Should().Be((280m, 280m));
    }

    /// <summary>2e: o comprovante já devolvido em parte antes da troca: sobra a devolver só o que ainda está com a clínica.</summary>
    [FatoComBanco]
    public async Task Troca_com_comprovante_devolvido_em_parte_deve_so_o_que_sobrou()
    {
        var c = await CenarioAsync();
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 280m));
        ComoGestora(c.A);
        var recibo = await c.A.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == id);
        var parte = await c.A.Servico<IServicoDoBalcao>().DevolverParteAsync(new DevolucaoParcial(recibo.Id, 50m, FormaNoBalcao.Pix, "Desconto combinado (fictício)", Guid.NewGuid()));
        parte.Sucesso.Should().BeTrue(parte.Mensagem);
        (await ContaUnicaAsync(c.A, id)).Should().Be((230m, 230m));

        ComoGestora(c.A);
        var troca = await c.A.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, c.Assistencia, Motivo);
        troca.Sucesso.Should().BeTrue(troca.Mensagem);
        await PendenteAsync(c, id, 57m);   // 230 que ficaram − 173 da assistência

        ComoGestora(c.A);
        parte = await c.A.Servico<IServicoDoBalcao>().DevolverParteAsync(new DevolucaoParcial(recibo.Id, 57m, FormaNoBalcao.Pix, "Troca de tabela (fictício)", Guid.NewGuid()));
        parte.Sucesso.Should().BeTrue(parte.Mensagem);
        await PendenteAsync(c, id, null);
        (await ContaUnicaAsync(c.A, id)).Should().Be((173m, 173m));
    }

    [FatoComBanco]
    public async Task Depois_da_saida_a_volta_ao_particular_cobra_de_novo_o_que_voltou()
    {
        var (c, id) = await PagoETrocadoAsync();
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDoFinanceiro.DevolverAoPaciente]);
        var balcao = c.A.Servico<IServicoDasEntradasESaidas>();
        var categoria = (await balcao.CategoriasDeSaidaAsync())[0].Id;
        var saida = await balcao.LancarSaidaAsync(new SaidaInformada(107m, FormaNoBalcao.Dinheiro, "Devolução fictícia", categoria, Guid.NewGuid(), ConfirmouNegativo: true, AgendamentoId: id));
        saida.Sucesso.Should().BeTrue(saida.Mensagem);
        await PendenteAsync(c, id, null);
        (await ContaUnicaAsync(c.A, id)).Should().Be((173m, 173m));

        ComoRecepcao(c.A);
        var volta = await c.A.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, null, Motivo);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        (await ContaUnicaAsync(c.A, id)).Should().Be((280m, 173m));
    }

    [FatoComBanco]
    public async Task A_devolucao_de_parte_do_comprovante_baixa_ate_sumir()
    {
        var (c, id) = await PagoETrocadoAsync();
        ComoGestora(c.A);
        var recibo = await c.A.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == id);
        var parte = await c.A.Servico<IServicoDoBalcao>().DevolverParteAsync(new DevolucaoParcial(recibo.Id, 107m, FormaNoBalcao.Pix, "Troca de tabela (fictício)", Guid.NewGuid()));
        parte.Sucesso.Should().BeTrue(parte.Mensagem);
        await PendenteAsync(c, id, null);
        (await ContaUnicaAsync(c.A, id)).Should().Be((173m, 173m));
    }

    [FatoComBanco]
    public async Task O_estorno_do_comprovante_inteiro_deixa_a_conta_no_valor_certo_sem_pendencia()
    {
        var (c, id) = await PagoETrocadoAsync();
        ComoGestora(c.A);
        var recibo = await c.A.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == id);
        var estorno = await c.A.Servico<IServicoDoBalcao>().EstornarAsync(recibo.Id, "Receber de novo no valor certo (fictício)");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        await PendenteAsync(c, id, null);
        (await ContaUnicaAsync(c.A, id)).Should().Be((173m, 0m));
    }

    /// <summary>Revisão da Qualidade: a saída que baixou a pendência da consulta não é descontada de novo na do extra.</summary>
    [FatoComBanco]
    public async Task Com_consulta_e_extra_a_saida_so_conta_na_conta_que_ela_baixou()
    {
        var c = await CenarioAsync();
        var id = await ItensNaTrocaDeTabelaNoBancoTests.ComExtraAsync(c, pagar: true);
        var atendimento = c.A.Servico<IServicoDoAtendimento>();
        (await atendimento.TrocarFormaAsync(id, c.Assistencia, Motivo)).Sucesso.Should().BeTrue();
        await PendenteDaLinhaAsync(c, id, 137m);   // consulta 107 + extra 30

        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDoFinanceiro.DevolverAoPaciente]);
        var balcao = c.A.Servico<IServicoDasEntradasESaidas>();
        var categoria = (await balcao.CategoriasDeSaidaAsync())[0].Id;
        var saida = await balcao.LancarSaidaAsync(new SaidaInformada(107m, FormaNoBalcao.Dinheiro, "Devolução fictícia", categoria, Guid.NewGuid(), ConfirmouNegativo: true, AgendamentoId: id));
        saida.Sucesso.Should().BeTrue(saida.Mensagem);
        await PendenteDaLinhaAsync(c, id, 30m);

        (await atendimento.TrocarFormaAsync(id, null, Motivo)).Sucesso.Should().BeTrue();
        (await atendimento.TrocarFormaAsync(id, c.Assistencia, Motivo)).Sucesso.Should().BeTrue();
        await PendenteDaLinhaAsync(c, id, 30m);
    }

    private static async Task PendenteDaLinhaAsync(Cenario c, Guid id, decimal? valor)
    {
        ComoRecepcao(c.A);
        (await c.A.Servico<IConsultasDaRecepcao>().AgendamentoAsync(id))!.ADevolver.Should().Be(valor);
    }

    [FatoComBanco]
    public async Task O_estorno_com_o_mes_da_conta_fechado_ajusta_no_mes_de_hoje()
    {
        var (c, id) = await PagoETrocadoAsync();
        var banco = c.A.Banco();
        banco.Add(FechamentoDeMes.Fechar(2026, 11, new DateOnly(2026, 12, 1), new Autor(Guid.NewGuid(), "Gestora Exemplo"), c.A.Relogio.Agora));
        await banco.SaveChangesAsync();
        c.A.Relogio.Hoje = new DateOnly(2026, 12, 2);
        ComoGestora(c.A);
        var recibo = await c.A.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == id);
        var estorno = await c.A.Servico<IServicoDoBalcao>().EstornarAsync(recibo.Id, "Receber de novo (fictício)");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        var titulo = (await ContasAsync(c.A, id)).Single();
        var ajustes = await c.A.Banco().Set<AjusteDeValorDoTitulo>().AsNoTracking().Where(x => x.TituloId == titulo.Id && x.Origem == ServicoDoBalcao.OrigemDaDevolucaoParcial).ToListAsync();
        ajustes.Should().ContainSingle().Which.Competencia.Should().Be(new DateOnly(2026, 12, 1));
    }

    [FatoComBanco]
    public async Task A_troca_de_volta_ao_particular_tira_a_pendencia()
    {
        var (c, id) = await PagoETrocadoAsync();
        ComoRecepcao(c.A);
        var volta = await c.A.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, null, Motivo);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        await PendenteAsync(c, id, null);
    }
}
