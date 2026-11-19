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
