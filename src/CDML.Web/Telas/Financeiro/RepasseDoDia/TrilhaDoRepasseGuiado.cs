using CDML.Aplicacao.Financeiro;
using CDML.Web.Design;

namespace CDML.Web.Telas.Financeiro;

/// <summary>A conta a pagar que o fechamento acabou de gerar, como o passo "Pronto" mostra (issue #10).</summary>
/// <param name="LinkParaPagar">Nulo quando a conta já está paga ou espera aprovação: não há pagamento a registrar ainda.</param>
public sealed record ContaGeradaNoFechamento(decimal Valor, DateOnly? Vencimento, string LinkDaConta, string? LinkParaPagar);

/// <summary>
/// O fechamento guiado do repasse em três passos da Trilha viva (issue #10): Conferir → Confirmar → Pronto. Só tradução do que o
/// serviço conferiu: nenhuma regra aqui. Nunca "atual" (o único estado que gira): quem decide é a pessoa, então o passo dela fica
/// em "espera" ("Precisa de você"); o bloqueio fica em "falha", com a frase.
/// </summary>
public static class TrilhaDoRepasseGuiado
{
    public static readonly IReadOnlyList<string> Passos = ["Conferir", "Confirmar", "Pronto"];

    /// <summary>"conferir", "confirmar" ou "pronto": o passo em que a pessoa está.</summary>
    public static string Passo(ConferenciaDoRepasse conferencia, ContaGeradaNoFechamento? pronto)
    {
        ArgumentNullException.ThrowIfNull(conferencia);
        return pronto is not null ? "pronto" : conferencia.PodeFechar ? "confirmar" : "conferir";
    }

    public static EstadoTrilha Montar(ConferenciaDoRepasse conferencia, ContaGeradaNoFechamento? pronto)
    {
        ArgumentNullException.ThrowIfNull(conferencia);
        var bloqueios = conferencia.Bloqueios.Count();
        var avisos = conferencia.Avisos.Count();
        var conferir = new EtapaDaTrilha("conferir", "Conferir antes de fechar",
            bloqueios > 0 ? EstadoDaEtapa.Falha : EstadoDaEtapa.Feita,
            Detalhe: bloqueios > 0 ? conferencia.Bloqueios.First().Frase
                : avisos > 0 ? $"{conferencia.Titulo}: {Formato.Quantos(avisos, "ponto para olhar", "pontos para olhar")}" : conferencia.Titulo,
            Selo: bloqueios > 0 ? "Não dá para fechar ainda" : avisos > 0 ? "Atenção" : "Conferido");
        var confirmar = new EtapaDaTrilha("confirmar", "Confirmar o vencimento e a categoria",
            pronto is not null ? EstadoDaEtapa.Feita : bloqueios > 0 ? EstadoDaEtapa.Pendente : EstadoDaEtapa.Espera,
            Detalhe: pronto is not null ? "Confirmado" : bloqueios > 0 ? "Depois de resolver o que impede" : "Confira o vencimento e feche",
            Selo: pronto is null && bloqueios == 0 ? "Precisa de você" : null);
        var feito = new EtapaDaTrilha("pronto", "Conta a pagar gerada",
            pronto is not null ? EstadoDaEtapa.Feita : EstadoDaEtapa.Pendente,
            Detalhe: pronto is { } p ? FraseDoPronto(p) : null);
        var anuncio = pronto is not null ? "Repasse fechado: a conta a pagar foi gerada."
            : bloqueios > 0 ? "Não dá para fechar ainda." : conferencia.Titulo + ".";
        return new EstadoTrilha($"Fechar o repasse de {conferencia.Periodo}", [conferir, confirmar, feito],
            Contexto: $"{conferencia.Nome} · {Formato.Dinheiro(conferencia.Total)}", Anuncio: anuncio);
    }

    /// <summary>"Conta a pagar de R$ 1.200,00, com vencimento em 10/01/2027."</summary>
    public static string FraseDoPronto(ContaGeradaNoFechamento p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return $"Conta a pagar de {Formato.Dinheiro(p.Valor)}" + (p.Vencimento is { } v ? $", com vencimento em {Formato.Data(v)}." : ".");
    }

    /// <summary>O resumo da conferência em uma frase: o total, sobre quanto e quantos atendimentos entram.</summary>
    public static string Resumo(ConferenciaDoRepasse c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var sobre = c.Base > 0 ? $" sobre {Formato.Dinheiro(c.Base)} que entraram" : string.Empty;
        return $"{Formato.Dinheiro(c.Total)} de repasse{sobre}, em {Formato.Quantos(c.Atendimentos, "atendimento", "atendimentos")}.";
    }

    /// <summary>O tipo do aviso do título: sucesso, atenção ou erro.</summary>
    public static string TipoDoNivel(NivelDaConferencia n) => n switch
    {
        NivelDaConferencia.Bloqueio => "erro",
        NivelDaConferencia.Aviso => "atencao",
        _ => "sucesso",
    };
}

/// <summary>O que o mês e o dia fazem igual em volta dos passos: ler a conferência sem derrubar a tela, a categoria sugerida e o "Pronto".</summary>
public static class PassosDoFechamentoNaTela
{
    /// <summary>A conferência, ou nulo se a leitura falhou: a tela segue como antes e o fechamento confere de novo no servidor.</summary>
    public static async Task<ConferenciaDoRepasse?> ConferirAsync(Func<CancellationToken, Task<ConferenciaDoRepasse?>> conferir, Action<Exception> aoFalhar)
    {
        ArgumentNullException.ThrowIfNull(conferir);
        try
        {
            return await conferir(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            aoFalhar?.Invoke(ex);
            return null;
        }
    }

    /// <summary>A categoria já escolhida: com uma opção só, é ela (com mais de uma, a pessoa escolhe).</summary>
    public static string? CategoriaSugerida(IReadOnlyList<OpcaoDeLista>? opcoes) => opcoes is [{ } unica] ? unica.Id.ToString() : null;

    /// <summary>O passo "Pronto" a partir do fechamento gravado. Paga ou esperando aprovação, não há pagamento a registrar.</summary>
    public static ContaGeradaNoFechamento Pronto(decimal valor, RepasseFechado f, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(f);
        return Pronto(valor, f.Conta, f.Vencimento, f.Paga, f.AguardaAprovacao, hoje);
    }

    /// <summary>O mesmo, do fechamento do dia.</summary>
    public static ContaGeradaNoFechamento Pronto(FechamentoDoDia f, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(f);
        return Pronto(f.Total, f.Conta, f.Vencimento, f.Paga, f.AguardaAprovacao, hoje);
    }

    private static ContaGeradaNoFechamento Pronto(decimal valor, string? conta, DateOnly? vencimento, bool paga, bool aguarda, DateOnly hoje) =>
        new(valor, vencimento, Ligacoes.FormularioDoRepasseDoDia.LinkDaConta(conta, vencimento, paga, hoje),
            paga || aguarda ? null : Ligacoes.FormularioDoRepasseDoDia.LinkParaPagar(conta, vencimento, hoje));
}
