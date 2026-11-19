using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Os dados de um recado interno: para uma pessoa da equipe (com aviso no sino dela) ou para todos.</summary>
public sealed record DadosDoRecadoInterno(bool ParaTodos, Guid? ParaUsuarioId, string? Assunto, string? Texto, bool Urgente);

/// <summary>
/// O recado interno (decisão do dono, 19/11/2026): a gerência, o Master e a recepção deixam um recado para uma pessoa da
/// equipe, que recebe o aviso no sino, ou para todos (um mural). É diferente do recado de quem ligou (<see cref="Recado"/>):
/// não tem telefone nem retorno a dar. Nunca leva dado de saúde de paciente. Nada se apaga; quem leu e quando fica em
/// <see cref="LeituraDeRecadoInterno"/>.
/// </summary>
public sealed class RecadoInterno
{
    public const int AssuntoMaximo = 120;
    public const int TextoMaximo = 1000;

    private RecadoInterno() { }

    public Guid Id { get; private set; }

    public Guid? DeId { get; private set; }

    public string DeNome { get; private set; } = string.Empty;

    public bool ParaTodos { get; private set; }

    public Guid? ParaUsuarioId { get; private set; }

    public string? ParaNome { get; private set; }

    public string Assunto { get; private set; } = string.Empty;

    public string? Texto { get; private set; }

    public bool Urgente { get; private set; }

    public DateTimeOffset EnviadoEm { get; private set; }

    public static RecadoInterno Enviar(DadosDoRecadoInterno dados, string? paraNome, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        var erros = new List<ErroDeCampo>();
        if (!dados.ParaTodos && dados.ParaUsuarioId is null)
        {
            erros.Add(new ErroDeCampo("para", "Escolha para quem é o recado, ou \"Todos\"."));
        }

        if (dados.ParaTodos && dados.ParaUsuarioId is not null)
        {
            erros.Add(new ErroDeCampo("para", "Escolha uma pessoa ou \"Todos\", não os dois."));
        }

        if (dados.ParaUsuarioId is { } p && p == autor.Id)
        {
            erros.Add(new ErroDeCampo("para", "O recado é para outra pessoa: escolha quem vai receber."));
        }

        var assunto = dados.Assunto?.Trim();
        if (string.IsNullOrWhiteSpace(assunto))
        {
            erros.Add(new ErroDeCampo("assunto", "Escreva o assunto em poucas palavras (por exemplo: reunião às 18h)."));
        }
        else if (assunto.Length > AssuntoMaximo)
        {
            erros.Add(new ErroDeCampo("assunto", $"O assunto passa de {AssuntoMaximo} caracteres: resuma e use o texto para o resto."));
        }

        var texto = string.IsNullOrWhiteSpace(dados.Texto) ? null : dados.Texto.Trim();
        if (texto is { Length: > TextoMaximo })
        {
            erros.Add(new ErroDeCampo("texto", $"O recado passa de {TextoMaximo} caracteres: resuma."));
        }

        if (erros.Count > 0)
        {
            throw erros.Count == 1 ? new RegraVioladaException(erros[0].Frase, erros[0].Campo) : new RegrasVioladasException(erros);
        }

        return new RecadoInterno
        {
            Id = Guid.NewGuid(),
            DeId = autor.Id,
            DeNome = autor.Nome,
            ParaTodos = dados.ParaTodos,
            ParaUsuarioId = dados.ParaTodos ? null : dados.ParaUsuarioId,
            ParaNome = dados.ParaTodos ? null : paraNome?.Trim(),
            Assunto = assunto!,
            Texto = texto,
            Urgente = dados.Urgente,
            EnviadoEm = agora,
        };
    }

    /// <summary>É para esta pessoa? (para ela, ou para todos, e não foi ela quem mandou).</summary>
    public bool EhPara(Guid usuarioId) => (ParaTodos || ParaUsuarioId == usuarioId) && DeId != usuarioId;
}

/// <summary>Quem leu um recado interno e quando. Uma linha por pessoa e recado.</summary>
public sealed class LeituraDeRecadoInterno
{
    private LeituraDeRecadoInterno() { }

    public Guid Id { get; private set; }

    public Guid RecadoId { get; private set; }

    public Guid UsuarioId { get; private set; }

    public DateTimeOffset LidoEm { get; private set; }

    public static LeituraDeRecadoInterno Registrar(Guid recadoId, Guid usuarioId, DateTimeOffset agora) =>
        new() { Id = Guid.NewGuid(), RecadoId = recadoId, UsuarioId = usuarioId, LidoEm = agora };
}
