using CDML.Aplicacao.Financeiro;

namespace CDML.Web.Ligacoes;

/// <summary>O que acontece ao desfazer junto o que a linha do extrato lançou, dito antes do clique.</summary>
public static class FraseDoDesfazer
{
    public static string Para(OQueALinhaCriou criou, string descricao, bool entrada) => criou switch
    {
        OQueALinhaCriou.Lancamento => $"A {(entrada ? "receita" : "despesa")} “{descricao}”, lançada por esta linha, é desfeita e cancelada.",
        OQueALinhaCriou.BaixaDeConta => $"A conta “{descricao}” volta a ficar em aberto.",
        OQueALinhaCriou.Tarifa => $"A tarifa “{descricao}”, lançada por esta linha, é desfeita.",
        _ => $"A transferência “{descricao}”, lançada por esta linha, é desfeita nas duas contas."
    };
}
