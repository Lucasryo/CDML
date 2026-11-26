using CDML.Aplicacao.Implantacao;

namespace CDML.Web.Ligacoes;

/// <summary>Que botão cada linha da primeira configuração leva.</summary>
public enum AcaoDoPasso
{
    /// <summary>A pessoa não pode abrir a tela do passo (nada de botão que leva a "sem permissão").</summary>
    Nenhuma,

    /// <summary>Passo pronto ou não conferido: "Abrir", texto, para rever ou conferir à mão.</summary>
    Abrir,

    /// <summary>"Configurar" como botão de texto, no fim da linha.</summary>
    Texto,

    /// <summary>O primeiro passo que falta: o único botão cheio da tela (uma ação principal por vista).</summary>
    Principal,
}

/// <summary>
/// A primeira configuração na tela: só traduz o <see cref="RoteiroAvaliado"/> (nenhuma regra nova) para o botão de cada
/// linha da tabela e o rótulo da situação.
/// </summary>
public static class PassosDaPrimeiraConfiguracao
{
    public static AcaoDoPasso Acao(RoteiroAvaliado roteiro, PassoDaConfiguracao passo, Func<string, bool> podeAbrir)
    {
        ArgumentNullException.ThrowIfNull(roteiro);
        ArgumentNullException.ThrowIfNull(passo);
        ArgumentNullException.ThrowIfNull(podeAbrir);
        if (!podeAbrir(passo.Endereco))
        {
            return AcaoDoPasso.Nenhuma;
        }

        if (passo.Situacao != SituacaoDoPasso.Falta)
        {
            return AcaoDoPasso.Abrir;
        }

        var primeiroQueAPessoaResolve = roteiro.Passos.FirstOrDefault(p => p.Situacao == SituacaoDoPasso.Falta && podeAbrir(p.Endereco));
        return primeiroQueAPessoaResolve?.Id == passo.Id ? AcaoDoPasso.Principal : AcaoDoPasso.Texto;
    }

    /// <summary>O selo do cabeçalho: o que falta, não a conta de prontos ("Falta 1 passo"; tudo pronto, "Pronta para abrir").</summary>
    public static (string Texto, string Tipo) Progresso(RoteiroAvaliado roteiro)
    {
        ArgumentNullException.ThrowIfNull(roteiro);
        var faltam = roteiro.Passos.Count(p => !p.Pronto);
        return faltam == 0 ? ("Pronta para abrir", "sucesso") : (faltam == 1 ? "Falta 1 passo" : $"Faltam {faltam} passos", "atencao");
    }

    /// <summary>
    /// "Termine a configuração" (catálogo de fluxos, 26/11/2026): o passo que o cartão do Início sugere. É o primeiro que falta,
    /// que a pessoa pode abrir e que ela não pulou. Pular só adia. Quando todos os que faltam foram pulados, a volta recomeça do
    /// primeiro que falta. Nulo quando nada falta ou quando o que falta é de outra pessoa (o Master).
    /// </summary>
    public static PassoDaConfiguracao? ProximoDoGuia(RoteiroAvaliado roteiro, IReadOnlySet<string> pulados, Func<string, bool> podeAbrir)
    {
        ArgumentNullException.ThrowIfNull(roteiro);
        ArgumentNullException.ThrowIfNull(pulados);
        ArgumentNullException.ThrowIfNull(podeAbrir);
        var dela = roteiro.Passos.Where(p => !p.Pronto && podeAbrir(p.Endereco)).ToList();
        return dela.FirstOrDefault(p => !pulados.Contains(p.Id)) ?? dela.FirstOrDefault();
    }

    /// <summary>Quantos passos que faltam a pessoa resolve: o Pular só aparece quando há outro para onde ir.</summary>
    public static int QueFaltamParaElaResolver(RoteiroAvaliado roteiro, Func<string, bool> podeAbrir)
    {
        ArgumentNullException.ThrowIfNull(roteiro);
        ArgumentNullException.ThrowIfNull(podeAbrir);
        return roteiro.Passos.Count(p => !p.Pronto && podeAbrir(p.Endereco));
    }

    public static (string Texto, string Tipo) Situacao(PassoDaConfiguracao passo)
    {
        ArgumentNullException.ThrowIfNull(passo);
        return passo.Situacao switch
        {
            SituacaoDoPasso.Pronto => ("Pronto", "sucesso"),
            SituacaoDoPasso.Falta => ("Falta", "atencao"),
            _ => ("Não conferido", string.Empty),
        };
    }
}
