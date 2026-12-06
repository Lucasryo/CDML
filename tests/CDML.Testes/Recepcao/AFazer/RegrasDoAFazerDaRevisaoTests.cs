using CDML.Aplicacao.Recepcao.AFazer;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao.AFazer;

/// <summary>
/// v115, achados da revisão do PR #24 no "A fazer agora" (regras puras, dados fictícios): a dispensa da cobrança volta quando a
/// dívida cresce; a mesma pessoa não aparece duas vezes (falta e retorno); a falta adiada fora da janela volta pela decisão.
/// Prova negativa (feita): com a chave do cobrar sem a contagem, ou sem o <c>UmaVezPorPessoa</c>, estes testes caem.
/// </summary>
public class RegrasDoAFazerDaRevisaoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Exemplo");
    private static readonly Guid Devedor = new("00000000-0000-4000-8000-00000000c0b1");

    private static SugestaoNaTela Cobrar(int parcelas) =>
        new(RegrasDoAFazer.ChaveDoCobrar(Devedor, Hoje.AddDays(-40), parcelas), TipoDeSugestao.Cobrar, "Devedor Fictício", "-", "Cobrar", 40, Hoje.AddDays(-40), Valor: 100m * parcelas);

    [Fact]
    public void A_dispensa_da_cobranca_volta_quando_vence_mais_uma_parcela_e_continua_se_a_divida_diminui()
    {
        var dispensa = DecisaoSobreSugestao.Dispensar(Cobrar(2).Chave, "Combinou pagar no balcão", Joana, Agora);

        RegrasDoAFazer.Separar([Cobrar(2)], [dispensa], Hoje).NaFila.Should().BeEmpty("a mesma dívida: a dispensa vale");
        RegrasDoAFazer.Separar([Cobrar(1)], [dispensa], Hoje).NaFila.Should().BeEmpty("pagou uma das parcelas: a dívida diminuiu, a dispensa continua");
        var (naFila, deixadas) = RegrasDoAFazer.Separar([Cobrar(3)], [dispensa], Hoje);
        naFila.Should().ContainSingle("venceu mais uma parcela: a dívida cresceu e a cobrança volta à fila");
        deixadas.Should().BeEmpty();

        // A decisão de outro devedor ou de outra parcela mais antiga nunca vale.
        RegrasDoAFazer.DecisaoVale(RegrasDoAFazer.ChaveDoCobrar(Guid.NewGuid(), Hoje.AddDays(-40), 5), Cobrar(1).Chave).Should().BeFalse();
        RegrasDoAFazer.DecisaoVale(RegrasDoAFazer.ChaveDoCobrar(Devedor, Hoje.AddDays(-41), 5), Cobrar(1).Chave).Should().BeFalse();
        RegrasDoAFazer.DecisaoVale("falta:a", "falta:a").Should().BeTrue();
        RegrasDoAFazer.DecisaoVale("falta:a", "falta:b").Should().BeFalse();
    }

    [Fact]
    public void Quem_faltou_e_tem_retorno_devido_aparece_uma_vez_so_na_falta_com_o_aviso_do_retorno()
    {
        var ana = Guid.NewGuid();
        var bia = Guid.NewGuid();
        var falta = new SugestaoNaTela("falta:a", TipoDeSugestao.Falta, "Ana Fictícia", "Faltou ontem.", "Oferecer novo horário", 20, PacienteId: ana);
        var retornoDaAna = new SugestaoNaTela("retorno:a", TipoDeSugestao.Retorno, "Ana Fictícia", "Retorno.", "Agendar retorno", 45, PacienteId: ana);
        var retornoDaBia = new SugestaoNaTela("retorno:b", TipoDeSugestao.Retorno, "Bia Fictícia", "Retorno.", "Agendar retorno", 45, PacienteId: bia);

        var fila = RegrasDoAFazer.Separar([falta, retornoDaAna, retornoDaBia], [], Hoje).NaFila;
        fila.Select(s => s.Chave).Should().Equal("falta:a", "retorno:b");
        fila[0].PorQue.Should().Be($"Faltou ontem. {RegrasDoAFazer.TambemRetorno}");

        // A falta dispensada não esconde o retorno: ele volta a aparecer sozinho.
        var dispensa = DecisaoSobreSugestao.Dispensar("falta:a", "Remarcou em outra unidade", Joana, Agora);
        RegrasDoAFazer.Separar([falta, retornoDaAna], [dispensa], Hoje).NaFila.Select(s => s.Chave).Should().Equal("retorno:a");
    }

    [Fact]
    public void A_falta_adiada_volta_pela_decisao_mesmo_fora_da_janela_e_a_dispensada_nao()
    {
        var adiada = Guid.NewGuid();
        var dispensada = Guid.NewGuid();
        var vencidaHaMuito = Guid.NewGuid();
        var reaberta = Guid.NewGuid();
        var desde = Hoje.AddDays(4);   // a janela de um dia bem depois da falta
        var decisoes = new[]
        {
            DecisaoSobreSugestao.Adiar(RegrasDoAFazer.ChaveDaFalta(adiada), Hoje.AddDays(5), null, Joana, Agora, Hoje),
            DecisaoSobreSugestao.Dispensar(RegrasDoAFazer.ChaveDaFalta(dispensada), "Não quer remarcar", Joana, Agora),
            DecisaoSobreSugestao.Adiar(RegrasDoAFazer.ChaveDaFalta(vencidaHaMuito), Hoje.AddDays(1), null, Joana, Agora, Hoje),
            DecisaoSobreSugestao.Adiar(RegrasDoAFazer.ChaveDaFalta(reaberta), Hoje.AddDays(9), null, Joana, Agora, Hoje),
            DecisaoSobreSugestao.Reabrir(RegrasDoAFazer.ChaveDaFalta(reaberta), Joana, Agora.AddDays(4)),
        };

        RegrasDoAFazer.FaltasQueVoltam(decisoes, desde).Should().BeEquivalentTo([adiada, reaberta]);
    }
}
