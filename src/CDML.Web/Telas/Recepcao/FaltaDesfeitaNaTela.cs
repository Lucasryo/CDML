using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v110 (dono, 03/12/2026: "a opção de desfazer o faltou caso o paciente fique marcado como faltou e depois chegue"). As frases do
/// "Desfazer falta" num lugar só (a linha, o detalhe e a ligação com o motor). A regra é do motor (Agendamento.DesfazerFalta).
/// </summary>
public static class FaltaDesfeitaNaTela
{
    public const string Acao = "Desfazer falta";
    public const string Pergunta = "O paciente chegou?";
    public const string Feito = "Falta desfeita.";

    /// <summary>A linha de hoje em "Faltou", para quem registra a chegada (dia passado fica: a falta já contou no dia).</summary>
    public static bool Pode(AgendamentoNaTela a, DateOnly hoje, bool registraChegada)
    {
        ArgumentNullException.ThrowIfNull(a);
        return registraChegada && a.Situacao == SituacaoDoAgendamento.Faltou && a.Data == hoje;
    }

    /// <summary>A mudança na linha na hora do clique: volta ao que era (confirmado, se tinha confirmado).</summary>
    public static MudancaNaLinha NaLinha(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return new(a.ConfirmadoEm is null ? SituacaoDoAgendamento.Agendado : SituacaoDoAgendamento.Confirmado);
    }

    /// <summary>A frase da confirmação: diz para onde o horário volta (a tela diz a verdade).</summary>
    public static string Explicacao(AgendamentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return $"A falta sai e o horário volta a {(a.ConfirmadoEm is null ? "agendado" : "confirmado")}.";
    }

    /// <summary>
    /// "Falta desfeita." e, se outro paciente já ocupa o horário (encaixe depois da falta), o aviso da sobreposição: desfaz assim
    /// mesmo (o paciente está ali) e pede para combinar a ordem. Termina no parêntese: o aviso não ganha o nome do paciente no fim.
    /// </summary>
    public static string Mensagem(FaltaDesfeita? desfeita) =>
        desfeita?.Sobreposicao is { } s ? $"{Feito} Atenção: combine a ordem com o profissional; {s}" : Feito;
}
