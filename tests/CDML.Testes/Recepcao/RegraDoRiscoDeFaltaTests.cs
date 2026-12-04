using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111, "Confirmar primeiro": a regra pura do risco de falta, em tabela. As últimas situações vêm como letras, da mais recente
/// para a mais antiga: F faltou, V veio. Dados fictícios.
/// </summary>
public class RegraDoRiscoDeFaltaTests
{
    private static RiscoDeFalta Avaliar(int veio, int faltou, string ultimas, bool primeiraVez, int dias, bool confirmou) =>
        RegraDoRiscoDeFalta.Avaliar(new SinaisDoRiscoDeFalta(veio, faltou,
            ultimas.Select(c => c == 'F' ? SituacaoDoAgendamento.Faltou : SituacaoDoAgendamento.Atendido).ToList(), primeiraVez, dias, confirmou));

    [Theory]
    // Sem histórico e sem outro sinal: baixo, sem texto (confirmado ou não).
    [InlineData(0, 0, "", false, 0, false, FaixaDoRiscoDeFalta.Baixo, "")]
    [InlineData(0, 0, "", false, 0, true, FaixaDoRiscoDeFalta.Baixo, "")]
    [InlineData(4, 0, "VVVV", false, 5, false, FaixaDoRiscoDeFalta.Baixo, "")]
    [InlineData(4, 0, "VVVV", false, 13, false, FaixaDoRiscoDeFalta.Baixo, "")]
    [InlineData(10, 2, "VVVV", false, 0, false, FaixaDoRiscoDeFalta.Baixo, "")]
    // Primeira consulta: sozinha não basta; com antecedência, médio.
    [InlineData(0, 0, "", true, 1, false, FaixaDoRiscoDeFalta.Baixo, "Sem consulta anterior registrada · ainda não confirmou")]
    [InlineData(0, 0, "", true, 14, false, FaixaDoRiscoDeFalta.Medio, "Marcado 14 dias antes da consulta · sem consulta anterior registrada · ainda não confirmou")]
    [InlineData(0, 0, "", true, 40, false, FaixaDoRiscoDeFalta.Medio, "Marcado 40 dias antes da consulta · sem consulta anterior registrada · ainda não confirmou")]
    [InlineData(0, 0, "", true, 40, true, FaixaDoRiscoDeFalta.Baixo, "Marcado 40 dias antes da consulta · sem consulta anterior registrada · já confirmou")]
    // Faltas recentes.
    [InlineData(2, 2, "FVFV", false, 40, false, FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · marcado 40 dias antes da consulta · ainda não confirmou")]
    [InlineData(2, 2, "FVFV", false, 40, true, FaixaDoRiscoDeFalta.Medio, "Faltou 2 das últimas 4 · marcado 40 dias antes da consulta · já confirmou")]
    [InlineData(2, 2, "FVFV", false, 2, false, FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 4 · ainda não confirmou")]
    [InlineData(2, 2, "FVFV", false, 2, true, FaixaDoRiscoDeFalta.Medio, "Faltou 2 das últimas 4 · já confirmou")]
    [InlineData(3, 1, "VFVV", false, 3, false, FaixaDoRiscoDeFalta.Medio, "Faltou 1 das últimas 4 · ainda não confirmou")]
    [InlineData(3, 1, "VFVV", false, 3, true, FaixaDoRiscoDeFalta.Baixo, "Faltou 1 das últimas 4 · já confirmou")]
    [InlineData(3, 1, "VFVV", false, 14, false, FaixaDoRiscoDeFalta.Medio, "Faltou 1 das últimas 4 · marcado 14 dias antes da consulta · ainda não confirmou")]
    [InlineData(3, 1, "VFVV", false, 30, false, FaixaDoRiscoDeFalta.Alto, "Faltou 1 das últimas 4 · marcado 30 dias antes da consulta · ainda não confirmou")]
    [InlineData(0, 1, "F", false, 0, false, FaixaDoRiscoDeFalta.Medio, "Faltou na última consulta · ainda não confirmou")]
    [InlineData(0, 2, "FF", false, 0, false, FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 2 · ainda não confirmou")]
    [InlineData(1, 3, "FFFV", false, 20, false, FaixaDoRiscoDeFalta.Alto, "Faltou 3 das últimas 4 · marcado 20 dias antes da consulta · ainda não confirmou")]
    [InlineData(1, 3, "FFFV", false, 20, true, FaixaDoRiscoDeFalta.Medio, "Faltou 3 das últimas 4 · marcado 20 dias antes da consulta · já confirmou")]
    // Antecedência sozinha.
    [InlineData(4, 0, "VVVV", false, 30, false, FaixaDoRiscoDeFalta.Medio, "Marcado 30 dias antes da consulta · ainda não confirmou")]
    [InlineData(4, 0, "VVVV", false, 29, false, FaixaDoRiscoDeFalta.Baixo, "Marcado 29 dias antes da consulta · ainda não confirmou")]
    [InlineData(4, 0, "VVVV", false, 30, true, FaixaDoRiscoDeFalta.Baixo, "Marcado 30 dias antes da consulta · já confirmou")]
    // Histórico antigo (nenhuma falta nas últimas 4): pesa pouco. Só as 4 mais recentes contam como "últimas".
    [InlineData(6, 3, "VVVV", false, 0, false, FaixaDoRiscoDeFalta.Baixo, "Faltou 3 de 9 vezes · ainda não confirmou")]
    [InlineData(6, 3, "VVVV", false, 30, false, FaixaDoRiscoDeFalta.Medio, "Faltou 3 de 9 vezes · marcado 30 dias antes da consulta · ainda não confirmou")]
    [InlineData(4, 2, "VVVVFF", false, 0, false, FaixaDoRiscoDeFalta.Baixo, "Faltou 2 de 6 vezes · ainda não confirmou")]
    public void A_faixa_e_o_por_que_de_cada_caso(int veio, int faltou, string ultimas, bool primeiraVez, int dias, bool confirmou,
        FaixaDoRiscoDeFalta faixa, string porQue)
    {
        var r = Avaliar(veio, faltou, ultimas, primeiraVez, dias, confirmou);
        (r.Faixa, r.PorQue).Should().Be((faixa, porQue));
    }

    [Fact]
    public void Quem_ja_confirmou_nunca_e_alto_e_o_por_que_cabe_em_uma_linha()
    {
        foreach (var ultimas in new[] { "", "F", "FF", "FFFF", "VFVF", "VVVV" })
        {
            foreach (var dias in new[] { 0, 14, 30, 400 })
            {
                foreach (var primeira in new[] { false, true })
                {
                    var faltou = ultimas.Count(c => c == 'F');
                    var confirmado = Avaliar(ultimas.Length - faltou, faltou, ultimas, primeira, dias, true);
                    var aberto = Avaliar(ultimas.Length - faltou, faltou, ultimas, primeira, dias, false);
                    confirmado.Faixa.Should().NotBe(FaixaDoRiscoDeFalta.Alto, $"{ultimas}/{dias}: quem confirmou nunca é alto");
                    ((int)confirmado.Faixa).Should().BeLessThanOrEqualTo((int)aberto.Faixa, "confirmar nunca aumenta o risco");
                    aberto.PorQue.Should().NotContain("\n").And.NotContain("{");
                    (aberto.PorQue.Length == 0).Should().Be(aberto.Pontos == 0, "sem sinal, sem texto; com sinal, o porquê aparece");
                }
            }
        }
    }

    [Fact]
    public void O_selo_tem_texto_alem_da_cor_e_o_recurso_esta_no_catalogo()
    {
        RegraDoRiscoDeFalta.Rotulo(FaixaDoRiscoDeFalta.Alto).Should().Be("Risco alto");
        RegraDoRiscoDeFalta.Rotulo(FaixaDoRiscoDeFalta.Medio).Should().Be("Risco médio");
        var recurso = CatalogoDeRecursos.Todos.Single(r => r.Chave == RecursosDoRiscoDeFalta.ConfirmarPrimeiro);
        (recurso.Area, recurso.LigadoPorPadrao, recurso.NovoDesde).Should().Be(("Recepção", true, "v111"));
    }
}
