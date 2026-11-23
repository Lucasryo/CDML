using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Implantacao;

/// <summary>
/// De onde veio cada registro importado de outro sistema (importação da Amplimed, dono, 23/11/2026): o sistema, a tabela e o id
/// de lá, e a entidade e o id daqui. Uma linha por registro de origem (sistema + tabela + id é único): rodar a importação de novo
/// acha a linha e não duplica. Não guarda dado pessoal, só os ids. Nunca se apaga: é a trilha da implantação.
/// </summary>
public sealed class OrigemImportada
{
    public const int SistemaMaximo = 40;
    public const int TabelaMaxima = 64;
    public const int IdDeOrigemMaximo = 64;
    public const int EntidadeMaxima = 64;

    private OrigemImportada()
    {
        Sistema = string.Empty;
        Tabela = string.Empty;
        IdDeOrigem = string.Empty;
        Entidade = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>"amplimed".</summary>
    public string Sistema { get; private set; }

    /// <summary>A tabela de lá ("pacientes", "eventos", "consulta").</summary>
    public string Tabela { get; private set; }

    /// <summary>O id da linha de lá, como texto.</summary>
    public string IdDeOrigem { get; private set; }

    /// <summary>O nome da entidade daqui ("Paciente", "Agendamento", "AtendimentoClinico").</summary>
    public string Entidade { get; private set; }

    /// <summary>O id daqui. No CPF repetido, dois ids de lá apontam o mesmo paciente daqui.</summary>
    public Guid IdNoCdml { get; private set; }

    public DateTimeOffset ImportadaEm { get; private set; }

    public static OrigemImportada Registrar(string sistema, string tabela, string idDeOrigem, string entidade, Guid idNoCdml, DateTimeOffset agora)
    {
        string Conferir(string? v, int max, string campo)
        {
            var t = v?.Trim();
            if (string.IsNullOrEmpty(t) || t.Length > max)
            {
                throw new RegraVioladaException($"A origem importada precisa de {campo} (até {max} caracteres).", campo);
            }

            return t;
        }

        if (idNoCdml == Guid.Empty)
        {
            throw new RegraVioladaException("A origem importada precisa do id no CDML.", "idNoCdml");
        }

        return new OrigemImportada
        {
            Id = Guid.NewGuid(), Sistema = Conferir(sistema, SistemaMaximo, "sistema"), Tabela = Conferir(tabela, TabelaMaxima, "tabela"),
            IdDeOrigem = Conferir(idDeOrigem, IdDeOrigemMaximo, "idDeOrigem"), Entidade = Conferir(entidade, EntidadeMaxima, "entidade"),
            IdNoCdml = idNoCdml, ImportadaEm = agora,
        };
    }
}
