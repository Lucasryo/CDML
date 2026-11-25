namespace CDML.Web.Moldura;

/// <summary>
/// Os avisos da central já abertos nesta sessão do navegador (por circuito). Fica fora do componente porque o sino é
/// desenhado de novo a cada troca de tela, e o aviso lido não pode voltar a parecer novo por isso.
/// </summary>
public sealed class LidosDaCentral
{
    private readonly HashSet<string> _lidos = new(StringComparer.Ordinal);

    public bool Contem(string chave) => _lidos.Contains(chave);

    public void Marcar(string chave) => _lidos.Add(chave);
}
