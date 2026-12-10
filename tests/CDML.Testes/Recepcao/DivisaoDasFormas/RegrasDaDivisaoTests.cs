using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao.DivisaoDasFormas;

/// <summary>v118: o plano da correção da divisão (domínio puro, dados fictícios). O total nunca muda.</summary>
public class RegrasDaDivisaoTests
{
    private static readonly Autor Quem = new(Guid.NewGuid(), "Fernanda Fictícia");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static ValorNaForma Dinheiro(decimal v) => new(FormaNoBalcao.Dinheiro, v);
    private static ValorNaForma Pix(decimal v) => new(FormaNoBalcao.Pix, v);
    private static ValorNaForma Debito(decimal v) => new(FormaNoBalcao.CartaoDeDebito, v);

    private static RecebimentoNoBalcao Recebido(params ValorNaForma[] partes)
    {
        var total = partes.Sum(p => p.Valor);
        var informadas = RegrasDoBalcao.ConferirPagamento(total, 0m, partes.Select(p => new ParteInformada(p.Forma, p.Valor)).ToList());
        return RecebimentoNoBalcao.Registrar(1, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Consulta fictícia", total, total, 0m, null,
            informadas.Select(p => (p, Guid.NewGuid())).ToList(), Guid.NewGuid(), new DateOnly(2026, 11, 12), Quem, Agora);
    }

    private static IEnumerable<(FormaNoBalcao, decimal)> Formas(RecebimentoNoBalcao r) => r.Partes.OrderBy(p => p.Forma).Select(p => (p.Forma, p.Valor));

    [Fact]
    public void Inverter_cem_e_dez_so_troca_as_formas_e_cada_lancamento_fica_com_o_valor_dele()
    {
        var r = Recebido(Pix(100m), Dinheiro(10m));
        var doCem = r.Partes.Single(p => p.Valor == 100m).MovimentoId;

        var plano = r.PlanejarDivisao([Dinheiro(100m), Pix(10m)]);
        (plano.Mudam.Count, plano.Ajustam.Count, plano.Saem.Count, plano.Entram.Count).Should().Be((2, 0, 0, 0));
        r.CorrigirDivisao(plano, new Dictionary<ParteDoRecebimento, Guid>(), []);

        Formas(r).Should().Equal((FormaNoBalcao.Dinheiro, 100m), (FormaNoBalcao.Pix, 10m));
        r.Partes.Single(p => p.Forma == FormaNoBalcao.Dinheiro).MovimentoId.Should().Be(doCem);
        r.Total.Should().Be(110m);
    }

    [Fact]
    public void Valores_diferentes_nas_mesmas_formas_ajustam_cada_uma()
    {
        var r = Recebido(Dinheiro(60m), Pix(50m));
        var plano = r.PlanejarDivisao([Dinheiro(100m), Pix(10m)]);
        (plano.Mudam.Count, plano.Ajustam.Count).Should().Be((0, 2));
        r.CorrigirDivisao(plano, plano.Ajustam.ToDictionary(a => a.Parte, _ => Guid.NewGuid()), []);
        Formas(r).Should().Equal((FormaNoBalcao.Dinheiro, 100m), (FormaNoBalcao.Pix, 10m));
    }

    [Fact]
    public void Juntar_duas_formas_numa_so_e_separar_uma_em_duas()
    {
        var junta = Recebido(Dinheiro(60m), Pix(50m));
        var plano = junta.PlanejarDivisao([Debito(110m)]);
        (plano.Saem.Count, plano.Entram.Count).Should().Be((2, 1));
        junta.CorrigirDivisao(plano, new Dictionary<ParteDoRecebimento, Guid>(), [(plano.Entram[0], Guid.NewGuid())]);
        Formas(junta).Should().Equal((FormaNoBalcao.CartaoDeDebito, 110m));

        var separa = Recebido(Pix(110m));
        var outro = separa.PlanejarDivisao([Pix(100m), Dinheiro(10m)]);
        (outro.Ajustam.Count, outro.Entram.Count).Should().Be((1, 1));
        separa.CorrigirDivisao(outro, outro.Ajustam.ToDictionary(a => a.Parte, _ => Guid.NewGuid()), [(outro.Entram[0], Guid.NewGuid())]);
        Formas(separa).Should().Equal((FormaNoBalcao.Dinheiro, 10m), (FormaNoBalcao.Pix, 100m));
    }

    [Fact]
    public void Total_diferente_valor_zero_forma_repetida_e_nada_mudado_sao_recusados()
    {
        var r = Recebido(Dinheiro(100m), Pix(10m));
        Recusa(r, [Dinheiro(100m)]).Should().Contain("Falta R$").And.Contain("10,00");
        Recusa(r, [Dinheiro(100m), Pix(20m)]).Should().Contain("Passou R$");
        Recusa(r, [Dinheiro(110m), Pix(0m)]).Should().Contain("maior que zero");
        Recusa(r, [Dinheiro(100m), Dinheiro(10m)]).Should().Contain("uma vez");
        Recusa(r, [Pix(10m), Dinheiro(100m)]).Should().Contain("iguais");
        Recusa(r, []).Should().Contain("cada forma");
        Formas(r).Should().Equal((FormaNoBalcao.Dinheiro, 100m), (FormaNoBalcao.Pix, 10m));
    }

    [Fact]
    public void Comprovante_devolvido_inteiro_nao_se_corrige()
    {
        var r = Recebido(Pix(110m));
        r.RegistrarEstorno("Desistiu (fictício)", Quem, Agora);
        Recusa(r, [Dinheiro(110m)]).Should().Contain("devolvido");
    }

    private static string Recusa(RecebimentoNoBalcao r, ValorNaForma[] certa) =>
        r.Invoking(x => x.PlanejarDivisao(certa)).Should().Throw<RegraVioladaException>().Which.Message;
}
