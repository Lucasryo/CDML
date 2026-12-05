namespace CDML.Dominio.Financeiro;

/// <summary>
/// v114 (dono, 05/12/2026): a troca que deixa a conta paga mais barata não devolve nada sozinha. O que falta devolver ao paciente
/// fica na própria conta até a devolução ser lançada no caixa, para aparecer como pendência.
/// </summary>
public sealed partial class Titulo
{
    /// <summary>Quanto falta devolver ao paciente desta conta; nulo: nada pendente.</summary>
    public decimal? ADevolver { get; private set; }

    /// <summary>Marca (ou, com zero ou nulo, limpa) o que falta devolver. Só em conta a receber.</summary>
    public void MarcarADevolver(decimal? valor)
    {
        if (valor is { } v && (v < 0 || !Dinheiro.TemDuasCasas(v) || Natureza != NaturezaDoTitulo.Receber))
        {
            throw new RegraVioladaException("O valor a devolver é de conta a receber, em zero ou mais, com duas casas.", "valor");
        }

        ADevolver = valor is > 0m ? valor : null;
    }
}
