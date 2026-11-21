namespace CDML.Dominio.Crm;

/// <summary>
/// Até quando a conversa foi lida pela equipe (uma linha por conversa). A chave é "p:{pacienteId}" ou, para número fora do
/// cadastro, "t:{telefone}". Não lidas = mensagens do paciente depois de <see cref="LidaAte"/>.
/// </summary>
public sealed class LeituraDaConversaDoCrm
{
    public const int ChaveMaxima = 60;

    private LeituraDaConversaDoCrm()
    {
        Chave = PorNome = string.Empty;
    }

    public string Chave { get; private set; }

    public DateTimeOffset LidaAte { get; private set; }

    public string PorNome { get; private set; }

    public uint Versao { get; private set; }

    public static LeituraDaConversaDoCrm Nova(string chave, DateTimeOffset agora, string porNome) => new() { Chave = chave, LidaAte = agora, PorNome = porNome };

    public void Ler(DateTimeOffset agora, string porNome)
    {
        if (agora > LidaAte) LidaAte = agora;
        PorNome = porNome;
    }
}
