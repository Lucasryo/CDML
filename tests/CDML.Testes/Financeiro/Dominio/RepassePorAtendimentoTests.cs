using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// v121: a regra de valor fixo por atendimento (paga uma vez, quantos procedimentos o atendimento tiver), ao lado da por item, que
/// segue contando a consulta e cada procedimento; e a correção de uma linha do dia, que vira ajuste com motivo. Dados inventados.
/// </summary>
public class RepassePorAtendimentoTests
{
    private static readonly Autor Renata = new(Guid.NewGuid(), "Renata Gestora");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 10, 5);
    private static readonly DateOnly Fim = new(2026, 10, 31);

    private static RegraDeRepasse Regra(TipoDeRepasse tipo, decimal valor, Guid? convenio = null, OrigemDaRegra origem = OrigemDaRegra.Particular) =>
        RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, convenio, null, null, tipo, valor, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), origem, null,
            CalculoDoParticular.Liquido, null), Renata, Agora);

    private static ProducaoParticular Atendimento(decimal cobrado = 400m) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "2026/7", "Paciente Fictício", Dia, Dia, cobrado, 0m,
            [new("consulta", TipoDeAgendamento.Consulta, null, "Consulta", 1, 200m), new("p1", null, "90000011", "Infiltração", 1, 100m), new("p2", null, "90000012", "Curativo", 1, 100m)]);

    private static IReadOnlyList<LinhaDaProducao> Linhas(ProducaoParticular p, RegraDeRepasse regra) =>
        MotorDoRepasseParticular.Calcular(Profissional, [p], [], [regra], Fim).Linhas;

    [Fact]
    public void Por_atendimento_paga_uma_vez_e_por_item_paga_a_consulta_e_cada_procedimento()
    {
        var porAtendimento = Linhas(Atendimento(), Regra(TipoDeRepasse.ValorFixoPorAtendimento, 300m));
        porAtendimento.Select(l => l.Valor).Should().Equal(300m, 0m, 0m);
        porAtendimento.Sum(l => l.Valor).Should().Be(300m);
        porAtendimento.Skip(1).Should().OnlyContain(l => l.Regra == "valor por atendimento já contado neste atendimento");
        porAtendimento[0].Regra.Should().Be($"{Dinheiro.Formatar(300m)} por atendimento particular");

        // A regra de antes não muda: R$ 300 por item num atendimento com consulta e dois procedimentos dá R$ 900.
        Linhas(Atendimento(), Regra(TipoDeRepasse.ValorFixo, 300m)).Sum(l => l.Valor).Should().Be(900m);
        Regra(TipoDeRepasse.ValorFixo, 300m).EmFraseNoParticular().Should().Be($"{Dinheiro.Formatar(300m)} por item (consulta e cada procedimento)");
    }

    [Fact]
    public void Complemento_extra_e_recibo_ja_repassado_em_parte_nao_pagam_o_atendimento_de_novo()
    {
        var regra = Regra(TipoDeRepasse.ValorFixoPorAtendimento, 300m);

        Linhas(Atendimento(50m) with { Complemento = true }, regra).Sum(l => l.Valor).Should().Be(0m);
        Linhas(Atendimento(100m) with { DoExtra = true }, regra).Sum(l => l.Valor).Should().Be(0m);
        Linhas(Atendimento() with { ItensJaRepassados = new Dictionary<string, decimal> { ["consulta"] = 200m } }, regra).Sum(l => l.Valor).Should().Be(0m);

        // Prova negativa: o mesmo recibo, primeiro e sem nada repassado, paga.
        Linhas(Atendimento(), regra).Sum(l => l.Valor).Should().Be(300m);
    }

    [Fact]
    public void Por_atendimento_so_vale_no_particular()
    {
        var convenio = () => Regra(TipoDeRepasse.ValorFixoPorAtendimento, 300m, Guid.NewGuid(), OrigemDaRegra.Convenio);
        convenio.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("tipo");
        var semValor = () => Regra(TipoDeRepasse.ValorFixoPorAtendimento, 0m);
        semValor.Should().Throw<RegraVioladaException>().WithMessage("Informe o valor por atendimento*");
        Regra(TipoDeRepasse.ValorFixoPorAtendimento, 300m).Alcanca(Guid.NewGuid(), "10101012").Should().BeFalse("guia de convênio não tem atendimento do balcão");
    }

    [Fact]
    public void Corrigir_a_linha_do_dia_guarda_a_diferenca_com_o_dia_a_linha_e_o_motivo()
    {
        var ajuste = AjusteDeRepasse.CorrigirLinhaDoDia(Profissional, Dia, "particular:abc:consulta", 900m, 300m, "Valor por atendimento", Renata, Agora);

        (ajuste.Valor, ajuste.Dia, ajuste.ChaveDaLinha, ajuste.Ano, ajuste.Mes).Should().Be((-600m, Dia, "particular:abc:consulta", 2026, 10));
        var linha = ajuste.ComoLinha();
        (linha.Origem, linha.Data, linha.Descricao, linha.Valor, linha.Regra).Should().Be((OrigemDaProducao.Ajuste, Dia, "Correção do valor", -600m, "correção com motivo"));

        // O ajuste do mês segue como era.
        AjusteDeRepasse.Criar(Profissional, 2026, 10, 50m, "Bônus", Renata, Agora).ComoLinha().Should().Match<LinhaDaProducao>(l => l.Descricao == "Ajuste" && l.Data == Fim);
    }

    [Theory]
    [InlineData("300", "Valor por atendimento", "valor")]
    [InlineData("-1", "Valor por atendimento", "valor")]
    [InlineData("10.005", "Valor por atendimento", "valor")]
    [InlineData("100", " ", "motivo")]
    public void Corrigir_recusa_o_mesmo_valor_o_negativo_a_terceira_casa_e_o_motivo_em_branco(string certo, string motivo, string campo)
    {
        var valor = decimal.Parse(certo, System.Globalization.CultureInfo.InvariantCulture);
        var corrigir = () => AjusteDeRepasse.CorrigirLinhaDoDia(Profissional, Dia, "particular:abc:consulta", 300m, valor, motivo, Renata, Agora);
        corrigir.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }

    [Fact]
    public void Corrigir_para_zero_vale_e_so_particular_e_sessao_se_corrigem()
    {
        AjusteDeRepasse.CorrigirLinhaDoDia(Profissional, Dia, "particular:abc:p1", 300m, 0m, "Não era dele", Renata, Agora).Valor.Should().Be(-300m);
        AjusteDeRepasse.Corrigivel(OrigemDaProducao.Particular).Should().BeTrue();
        AjusteDeRepasse.Corrigivel(OrigemDaProducao.SessaoDePacote).Should().BeTrue();
        AjusteDeRepasse.Corrigivel(OrigemDaProducao.Ajuste).Should().BeFalse();
        AjusteDeRepasse.Corrigivel(OrigemDaProducao.EstornoDoParticular).Should().BeFalse();
        AjusteDeRepasse.Corrigivel(OrigemDaProducao.Glosa).Should().BeFalse();
    }
}
