using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.BaixaDaConta;

/// <summary>
/// v118 (M3 e M4 do teste de leigo): o pagar e o receber pela lista aceitam a data (hoje por padrão) e, no receber, parte do valor;
/// o desfazer do recebimento só vale com motivo, que fica no estorno.
/// </summary>
public class BaixaComDataEValorNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 16);

    [FatoComBanco]
    public async Task Paga_na_data_informada_recebe_uma_parte_e_o_desfazer_do_recebimento_pede_motivo()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Usuario.EntrarComoGestor();
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco · conta movimento", data: Hoje.AddDays(-30));
        var contas = a.Servico<IServicoDasContasSimples>();

        async Task<Guid> ContaAsync(NaturezaDoTitulo natureza, TipoDeContraparte tipo, string nome)
        {
            var quem = await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(tipo, nome, null, null, null, null, null, null, null));
            quem.Sucesso.Should().BeTrue(quem.Mensagem);
            (await contas.CriarAsync(new ContaNova(natureza, quem.Valor, 300m, Hoje.AddDays(3)))).Sucesso.Should().BeTrue();
            return (await contas.ListarAsync(new FiltroDasContas(natureza, Busca: nome))).Linhas.Single().ParcelaId;
        }

        var aPagar = await ContaAsync(NaturezaDoTitulo.Pagar, TipoDeContraparte.Fornecedor, "Fornecedor Exemplo Data");
        (await contas.PagarAsync(aPagar, Guid.NewGuid(), data: Hoje.AddDays(1))).Campo.Should().Be("data", "data futura não vale");
        var pago = await contas.PagarAsync(aPagar, Guid.NewGuid(), data: Hoje.AddDays(-4));
        pago.Sucesso.Should().BeTrue(pago.Mensagem);
        (await a.Banco().Set<Movimento>().SingleAsync(m => m.Id == pago.Valor)).Data.Should().Be(Hoje.AddDays(-4));

        var aReceber = await ContaAsync(NaturezaDoTitulo.Receber, TipoDeContraparte.Convenio, "Convênio Exemplo Parte");
        var forma = await a.FormaAsync();
        (await contas.PagarAsync(aReceber, Guid.NewGuid(), formaId: forma, valor: 300.01m)).Campo.Should().Be("valor", "mais que o saldo não");
        (await contas.PagarAsync(aReceber, Guid.NewGuid(), formaId: forma, valor: 0m)).Campo.Should().Be("valor");
        var parte = await contas.PagarAsync(aReceber, Guid.NewGuid(), formaId: forma, valor: 100m);
        parte.Sucesso.Should().BeTrue(parte.Mensagem);
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber))).Linhas.Single(l => l.ParcelaId == aReceber).Saldo.Should().Be(200m);

        (await contas.DesfazerAsync(parte.Valor, "  ")).Campo.Should().Be("motivo");
        var desfeito = await contas.DesfazerAsync(parte.Valor, "Cliquei na conta errada");
        desfeito.Sucesso.Should().BeTrue(desfeito.Mensagem);
        (await a.Banco().Set<Movimento>().SingleAsync(m => m.EstornoDeId == parte.Valor)).MotivoDoEstorno.Should().Be("Cliquei na conta errada");
        (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Receber))).Linhas.Single(l => l.ParcelaId == aReceber).Saldo.Should().Be(300m);
    }
}
