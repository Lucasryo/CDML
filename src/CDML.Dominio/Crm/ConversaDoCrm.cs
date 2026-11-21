using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Crm;

/// <summary>
/// O estado de uma conversa do WhatsApp na caixa do CRM (uma linha por conversa): até quando foi lida, quem cuida e se foi
/// encerrada. A chave é "p:{pacienteId}" ou, para número fora do cadastro, "t:{telefone}". As mensagens não moram aqui: vêm da
/// confirmação da agenda, dos envios do CRM e das respostas do webhook. Não lidas = mensagens do paciente depois de
/// <see cref="LidaAte"/>. Encerrada volta a aberta sozinha quando o paciente escreve de novo (a lista calcula; nada se grava).
/// </summary>
public sealed class ConversaDoCrm
{
    public const int ChaveMaxima = 60;

    private ConversaDoCrm()
    {
        Chave = PorNome = string.Empty;
    }

    public string Chave { get; private set; }

    public DateTimeOffset LidaAte { get; private set; }

    public string PorNome { get; private set; }

    public Guid? ResponsavelId { get; private set; }

    public string? ResponsavelNome { get; private set; }

    public DateTimeOffset? EncerradaEm { get; private set; }

    public string? EncerradaPorNome { get; private set; }

    public uint Versao { get; private set; }

    public static ConversaDoCrm Nova(string chave, DateTimeOffset agora, string porNome) => new() { Chave = chave, LidaAte = agora, PorNome = porNome };

    public void Ler(DateTimeOffset agora, string porNome)
    {
        if (agora > LidaAte) LidaAte = agora;
        PorNome = porNome;
    }

    /// <summary>Quem passa a cuidar da conversa (assumir é transferir para si). Reabre se estava encerrada.</summary>
    public void DefinirResponsavel(Guid? id, string nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraVioladaException("Escolha quem vai cuidar da conversa.", "responsavel");
        ResponsavelId = id;
        ResponsavelNome = nome.Trim();
        EncerradaEm = null;
        EncerradaPorNome = null;
    }

    public void Encerrar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        EncerradaEm = agora;
        EncerradaPorNome = autor.Nome;
        if (agora > LidaAte) LidaAte = agora;
    }

    /// <summary>Encerrada e sem mensagem nova do paciente depois disso.</summary>
    public bool EstaEncerrada(DateTimeOffset? ultimaDoPaciente) => EncerradaEm is { } e && (ultimaDoPaciente is null || ultimaDoPaciente <= e);
}
