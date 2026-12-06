using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114 (decisão do Chefe, 05/12/2026): na troca de tabela, o extra acrescentado na recepção segue a tabela nova, pela regra do
/// dinheiro da consulta. O caso da cliente: particular já pago, vai para a assistência sem ANS, perfil Recepção.
/// </summary>
public class ItensNaTrocaDeTabelaNoBancoTests
{
    private const string Motivo = "Marcado na forma errada no balcão";

    /// <summary>Acrescenta o curativo (particular R$ 80) e o gelo (R$ 30, sem preço na assistência), que a assistência cobra a R$ 50.</summary>
    internal static async Task<Guid> ComExtraAsync(Cenario c, bool pagar)
    {
        ComoGestora(c.A);
        var tabela = c.A.Servico<IServicoDaTabelaDoParticular>();
        var de = new DateOnly(2026, 1, 1);
        foreach (var p in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, "30101123", null, "Curativo", 80m, de),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, "30101123", null, "Curativo (assistência)", 50m, de, null, null, c.Assistencia),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, "30101999", null, "Gelo", 30m, de),
                 })
        {
            var r = await tabela.IncluirPrecoAsync(p);
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        ComoRecepcao(c.A);
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        var procedimentos = c.A.Servico<IServicoDosProcedimentosNoBalcao>();
        var lista = (await procedimentos.PrepararAsync(id))!.Opcoes;
        foreach (var nome in new[] { "Curativo", "Gelo" })
        {
            var r = await procedimentos.AcrescentarAsync(new AcrescimoInformado(id, lista.Single(o => o.Descricao == nome).Id, 1, null, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        if (pagar)
        {
            // Primeiro a consulta, depois o extra.
            await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 280m));
            await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 110m));
        }

        return id;
    }

    private static Task<Titulo> ExtraAsync(Cenario c, Guid id)
    {
        var chave = ServicoDoBalcao.ChaveDoExtra(id);
        return c.A.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave);
    }

    [FatoComBanco]
    public async Task Extra_ja_pago_a_previa_lista_item_por_item_e_a_diferenca_fica_a_devolver()
    {
        var c = await CenarioAsync();
        var id = await ComExtraAsync(c, pagar: true);
        var atendimento = c.A.Servico<IServicoDoAtendimento>();

        var previa = await atendimento.PreverTrocaDeFormaAsync(id, c.Assistencia);
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        previa.Valor!.Itens.Should().BeEquivalentTo(new[]
        {
            new ItemNaTroca("Curativo", 80m, 50m, null),
            new ItemNaTroca("Gelo", 30m, 30m, $"sem preço na tabela de Assistência Fictícia Delta: fica {Dinheiro.Formatar(30m)}"),
        });
        previa.Valor.Aviso.Should().Contain($"devolver {Dinheiro.Formatar(30m)}");
        (await ExtraAsync(c, id)).ValorTotal.Should().Be(110m, "a prévia não grava");

        var r = await atendimento.TrocarFormaAsync(id, c.Assistencia, Motivo);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Feito.Should().Contain("Extra:").And.Contain($"devolver {Dinheiro.Formatar(30m)}");
        var extra = await ExtraAsync(c, id);
        extra.ValorTotal.Should().Be(110m, "o recebido não se abate: fica a pendência de devolver");
        extra.Parcelas.Sum(p => p.ValorBaixado).Should().Be(110m);
        var curativo = await c.A.Banco().Set<ProcedimentoNoAtendimento>().AsNoTracking().SingleAsync(p => p.AgendamentoId == id && p.Descricao == "Curativo");
        curativo.Valor.Should().Be(50m);
    }

    /// <summary>Revisão da Qualidade: o que o extra pago tem além dos itens (ajuste à mão) não vira "Devolver" na troca.</summary>
    [FatoComBanco]
    public async Task Extra_pago_com_valor_alem_dos_itens_so_devolve_a_diferenca_dos_itens()
    {
        var c = await CenarioAsync();
        var id = await ComExtraAsync(c, pagar: false);
        var banco = c.A.Banco();
        var chave = ServicoDoBalcao.ChaveDoExtra(id);
        var aberto = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave);
        banco.Add(aberto.SomarNaUltimaParcela(20m, Hoje, aberto.Competencia, "Ajuste (fictício)", null, "Taxa fictícia",
            new Autor(Guid.NewGuid(), "Gestora Exemplo"), c.A.Relogio.Agora));
        await banco.SaveChangesAsync();
        ComoRecepcao(c.A);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 280m));
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 130m));

        var r = await c.A.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, c.Assistencia, Motivo);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Feito.Should().Contain($"devolver {Dinheiro.Formatar(30m)}");
        (await ExtraAsync(c, id)).ADevolver.Should().Be(30m);
    }

    /// <summary>2d, operadora: o extra é sempre particular; indo da assistência para o convênio com guia, volta à tabela do particular.</summary>
    [FatoComBanco]
    public async Task Indo_para_a_operadora_o_extra_volta_a_tabela_do_particular()
    {
        var c = await CenarioAsync();
        var id = await ComExtraAsync(c, pagar: false);
        var atendimento = c.A.Servico<IServicoDoAtendimento>();
        (await atendimento.TrocarFormaAsync(id, c.Assistencia, Motivo)).Sucesso.Should().BeTrue();
        (await ExtraAsync(c, id)).ValorTotal.Should().Be(80m);

        var r = await atendimento.TrocarFormaAsync(id, c.Operadora, Motivo);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await ExtraAsync(c, id)).ValorTotal.Should().Be(110m);
    }

    /// <summary>2d, pacote: a consulta é do pacote (sem conta), e o extra segue a tabela nova do mesmo jeito.</summary>
    [FatoComBanco]
    public async Task Coberto_pelo_pacote_o_extra_segue_a_tabela_nova()
    {
        var c = await CenarioAsync();
        ComoGestora(c.A);
        var pacotes = c.A.Servico<IServicoDePacotes>();
        var noCatalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 5", TipoDeAgendamento.Consulta, null, 5, 900m, 90));
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, noCatalogo.Valor))).Sucesso.Should().BeTrue();
        var id = await ComExtraAsync(c, pagar: false);
        (await ContasAsync(c.A, id)).Should().BeEmpty("a consulta é do pacote: não há conta dela");

        var r = await c.A.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, c.Assistencia, Motivo);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await ExtraAsync(c, id)).ValorTotal.Should().Be(80m);
    }

    /// <summary>
    /// 2d, médico: o item cobrado no extra fica ligado a ele. Com o extra abatido à mão (menor que o item), deduzir pelo valor
    /// deixaria o item fora; pelo vínculo, ele segue a tabela nova.
    /// </summary>
    [FatoComBanco]
    public async Task Procedimento_do_medico_no_extra_segue_a_tabela_pelo_vinculo_e_nao_pelo_valor()
    {
        var c = await CenarioAsync();
        var id = await ComExtraAsync(c, pagar: false);
        var procedimentos = c.A.Servico<IServicoDosProcedimentosNoBalcao>();
        var banco = c.A.Banco();
        // Fica só o curativo, como marcado pelo médico e cobrado no extra pela finalização.
        foreach (var p in await banco.Set<ProcedimentoNoAtendimento>().AsNoTracking().Where(p => p.AgendamentoId == id).ToListAsync())
        {
            (await procedimentos.TirarAsync(id, p.Id, "Trocado (fictício)")).Sucesso.Should().BeTrue();
        }

        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Pix, 280m));
        c.A.Relogio.Hora = c.A.Relogio.Hora.AddMinutes(20);
        var autor = new Autor(null, "Dra. Exemplo Fictícia");
        banco = c.A.Banco();
        var atendimento = AtendimentoClinico.Abrir(await banco.Set<Agendamento>().SingleAsync(x => x.Id == id), Hoje, autor, c.A.Relogio.Agora);
        var preco = await banco.Set<PrecoDoParticular>().SingleAsync(p => p.Descricao == "Curativo");
        banco.Add(atendimento);
        var doMedico = ProcedimentoNoAtendimento.Marcar(atendimento, preco, 1, autor, c.A.Relogio.Agora);
        banco.Add(doMedico);
        await banco.SaveChangesAsync();
        (await ExtraDoAtendimentoNoBancoTests.FinalizarAsync(c.A, id)).Should().Be(80m);
        banco = c.A.Banco();
        var chave = ServicoDoBalcao.ChaveDoExtra(id);
        var extra = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null);
        banco.Add(extra.AbaterDoValor(10m, Hoje, extra.Competencia, "Ajuste (fictício)", null, "Abatimento fictício", autor, c.A.Relogio.Agora));
        await banco.SaveChangesAsync();
        ComoGestora(c.A);

        var r = await c.A.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, c.Assistencia, Motivo);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await c.A.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null);
        depois.ValorTotal.Should().Be(40m, "80 do curativo menos 10 de abatimento, com o curativo a 50");
        (await c.A.Banco().Set<ProcedimentoNoAtendimento>().AsNoTracking().SingleAsync(p => p.Id == doMedico.Id)).NoExtra.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Extra_em_aberto_muda_de_valor_e_a_volta_ao_particular_sobe_de_novo()
    {
        var c = await CenarioAsync();
        var id = await ComExtraAsync(c, pagar: false);
        var atendimento = c.A.Servico<IServicoDoAtendimento>();

        var ida = await atendimento.TrocarFormaAsync(id, c.Assistencia, Motivo);
        ida.Sucesso.Should().BeTrue(ida.Mensagem);
        (await ExtraAsync(c, id)).ValorTotal.Should().Be(80m);

        var volta = await atendimento.TrocarFormaAsync(id, null, Motivo);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        (await ExtraAsync(c, id)).ValorTotal.Should().Be(110m);
    }
}
