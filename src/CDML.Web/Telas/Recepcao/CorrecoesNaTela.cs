using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>v111: os textos e as regras de tela das correções do gerente (a regra de quais cabem é do motor: CorrecoesDoGerenteNaLinha).</summary>
public static class CorrecoesNaTela
{
    public const string Acao = "Corrigir atendimento…";
    public const string AcaoDoDia = CDML.Aplicacao.Recepcao.Apoio.RegrasDoAgora.MarcarODia;

    /// <param name="pode">v114: cada correção tem a sua permissão; nulo, todas (o motor confere de novo no ato).</param>
    public static IReadOnlyList<TipoDeCorrecao> Possiveis(AgendamentoNaTela a, DateOnly hoje, Func<string, bool>? pode = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        return CorrecoesDoGerenteNaLinha.Possiveis(a.Situacao, a.Data, hoje, a.Guia == GuiaDoAtendimento.Enviada, a.SemHorario, a.Remarcacoes > 0)
            .Where(t => pode is null || pode(CorrecoesDoGerenteNaLinha.Permissao(t))).ToList();
    }

    /// <summary>Quem tem ao menos uma das quatro permissões de correção.</summary>
    public static bool PodeAlguma(Func<string, bool> pode) => CorrecoesDoGerenteNaLinha.Permissoes.Any(pode);

    /// <summary>Quem ainda está para atender no dia (o que o "marcar o dia" alcança), por profissional.</summary>
    public static IReadOnlyList<(Guid ProfissionalId, string Profissional, int Horarios)> PendentesDoDia(IEnumerable<AgendamentoNaTela> itens, DateOnly hoje) =>
        (itens ?? []).Where(a => Possiveis(a, hoje).Contains(TipoDeCorrecao.AtendidoForaDoSistema))
            .GroupBy(a => (a.ProfissionalId, a.Profissional)).OrderBy(g => g.Key.Profissional, StringComparer.Ordinal)
            .Select(g => (g.Key.ProfissionalId, g.Key.Profissional, g.Count())).ToList();

    public static string QuantosHorarios(int n) => n == 1 ? "1 horário" : $"{n} horários";

    /// <summary>O que o "marcar o dia" fez: quantos entraram e, se houve, os que recusaram (a hora e a frase de cada um).</summary>
    public static string DoDia(DiaCorrigido d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var feitos = d.Marcados == 1 ? "1 marcado como atendido." : $"{d.Marcados} marcados como atendidos.";
        return d.Recusas.Count == 0 ? feitos : $"{feitos} {(d.Recusas.Count == 1 ? "1 ficou de fora" : $"{d.Recusas.Count} ficaram de fora")}: {string.Join("; ", d.Recusas)}";
    }

    /// <summary>Com recusas, o aviso do dia pede atenção (fica na tela até fechar).</summary>
    public static bool PedeAtencao(string mensagem) => (mensagem ?? string.Empty).Contains("de fora:", StringComparison.Ordinal);
}
