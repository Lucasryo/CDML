using CDML.Dominio.Recepcao;

namespace CDML.Web.Telas.Recepcao.Crm;

/// <summary>Como o CRM escreve o que mostra (vocabulário da tela, não regra).</summary>
public static class RotulosDoCrm
{
    /// <summary>O telefone gravado só com algarismos, como se lê: "(99) 99811-0001".</summary>
    public static string Telefone(string algarismos) => algarismos.Length switch
    {
        11 => $"({algarismos[..2]}) {algarismos[2..7]}-{algarismos[7..]}",
        10 => $"({algarismos[..2]}) {algarismos[2..6]}-{algarismos[6..]}",
        13 when algarismos.StartsWith("55", StringComparison.Ordinal) => Telefone(algarismos[2..]),
        _ => algarismos,
    };

    public static string Situacao(SituacaoDoAgendamento s) => RotulosDaRecepcao.De(s);

    public static string Tom(SituacaoDoAgendamento s) => RotulosDaRecepcao.Tom(s);
}
