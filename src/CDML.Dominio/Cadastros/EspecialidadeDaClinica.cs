using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Cadastros;

/// <summary>
/// Uma especialidade que a clínica atende (Pediatria, Dermatologia, Fonoaudiologia…). É cadastro da clínica, não código: o
/// profissional, o tipo de atendimento, o pedido da lista de espera, a regra de retenção e o retorno devido ESCOLHEM daqui e
/// guardam o <see cref="Nome"/> (docs/decisoes/especialidades-e-exames.md). Nada se apaga: a que sai de uso é desativada, e o
/// que já foi gravado com ela continua com o nome.
/// </summary>
public sealed class EspecialidadeDaClinica
{
    /// <summary>O menor tamanho das colunas que guardam o nome (a do profissional tem 100).</summary>
    public const int NomeMaximo = 100;

    public const int TituloMaximo = 60;

    public const int OrdemMaxima = 9999;

    private EspecialidadeDaClinica()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O nome da especialidade, como aparece na escolha e nos filtros ("Pediatria").</summary>
    public string Nome { get; private set; }

    /// <summary>Como se chama quem atende ("Pediatra"), só para exibição. Opcional.</summary>
    public string? TituloDoProfissional { get; private set; }

    /// <summary>A posição na lista (menor primeiro; empate, pelo nome).</summary>
    public int Ordem { get; private set; }

    public bool Ativa { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    public static EspecialidadeDaClinica Criar(string? nome, string? tituloDoProfissional, int ordem, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var e = new EspecialidadeDaClinica { Id = Guid.NewGuid(), Ativa = true, CriadoEm = agora, CriadoPorNome = autor.Nome };
        e.Definir(nome, tituloDoProfissional, ordem);
        return e;
    }

    public void Alterar(string? nome, string? tituloDoProfissional, int ordem, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Definir(nome, tituloDoProfissional, ordem);
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Desativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Ativa)
        {
            throw new RegraVioladaException("Esta especialidade já está desativada.", "especialidade");
        }

        Ativa = false;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Reativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Ativa = true;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>O nome limpo para guardar (espaços das pontas e repetidos fora); nulo se vazio.</summary>
    public static string? Limpar(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            return null;
        }

        return string.Join(' ', nome.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>A mesma especialidade? Sem diferença de maiúscula nem de espaço (a regra única de comparação do nome).</summary>
    public static bool MesmoNome(string? a, string? b) =>
        Limpar(a) is { } x && Limpar(b) is { } y && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

    private void Definir(string? nome, string? titulo, int ordem)
    {
        var n = Limpar(nome);
        if (n is null)
        {
            throw new RegraVioladaException("Dê o nome da especialidade (por exemplo: Pediatria).", "nome");
        }

        if (n.Length > NomeMaximo)
        {
            throw new RegraVioladaException($"O nome passa de {NomeMaximo} caracteres: resuma.", "nome");
        }

        var t = Limpar(titulo);
        if (t?.Length > TituloMaximo)
        {
            throw new RegraVioladaException($"O nome de quem atende passa de {TituloMaximo} caracteres: resuma.", "titulo");
        }

        if (ordem is < 0 or > OrdemMaxima)
        {
            throw new RegraVioladaException($"A ordem vai de 0 a {OrdemMaxima}.", "ordem");
        }

        Nome = n;
        TituloDoProfissional = t;
        Ordem = ordem;
    }
}
