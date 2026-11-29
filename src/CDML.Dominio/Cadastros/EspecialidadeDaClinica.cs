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

    /// <summary>
    /// v89: o que a clínica escreveu no antigo "Quem atende" e a ligação automática não achou entre os profissionais (nomes que não
    /// bateram ou ficaram ambíguos). É pendência do passo "Ligar as especialidades a quem atende"; nulo quando não há o que ligar.
    /// </summary>
    public string? TextoALigar { get; private set; }

    /// <summary>Quando a ligação automática conferiu o texto (uma vez só: idempotente).</summary>
    public DateTimeOffset? TextoConferidoEm { get; private set; }

    /// <summary>A gerência dispensou a ligação (a especialidade fica sem profissional, de propósito).</summary>
    public bool LigacaoDispensada { get; private set; }

    /// <summary>A ligação automática conferiu o texto: o que sobrou fica "a ligar".</summary>
    public void TextoConferido(string? sobra, DateTimeOffset agora)
    {
        TextoALigar = string.IsNullOrWhiteSpace(sobra) ? null : sobra.Trim();
        TextoConferidoEm = agora;
    }

    /// <summary>Profissionais escolhidos na tela: o texto antigo deixa de ser pendência.</summary>
    public void QuemAtendeEscolhido(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        TextoALigar = null;
        TextoConferidoEm ??= agora;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void DispensarLigacao(bool dispensada, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        LigacaoDispensada = dispensada;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>v93 (dono): o retorno da consulta é grátis por padrão em até 30 dias.</summary>
    public const int RetornoGratisPadrao = 30;

    /// <summary>O maior prazo do retorno grátis (o mesmo teto do retorno devido).</summary>
    public const int RetornoGratisMaximo = 365;

    /// <summary>
    /// v93 (dono, "Serviços e preços"): a regra do retorno é da consulta da especialidade. Até este número de dias depois de uma
    /// consulta da especialidade, o retorno do paciente sai grátis; 0: o retorno é cobrado pelo preço da tabela (Retorno). Quem aplica
    /// é a <c>RegraDoRetorno</c> (Aplicação): o Agendar, a conta prevista e o balcão leem dela.
    /// </summary>
    public int RetornoGratisEmDias { get; private set; } = RetornoGratisPadrao;

    /// <summary>Muda o prazo do retorno grátis (0 = retorno cobrado). Não mexe no que já foi marcado nem cobrado.</summary>
    public void DefinirRetorno(int dias, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (dias is < 0 or > RetornoGratisMaximo)
        {
            throw new RegraVioladaException($"O retorno grátis vai de 0 (retorno cobrado) a {RetornoGratisMaximo} dias.", "retornoGratisEmDias");
        }

        RetornoGratisEmDias = dias;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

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

/// <summary>
/// v89 (dono, 28/11/2026): quem atende a especialidade, escolhido entre os profissionais cadastrados (vários por especialidade). A
/// contagem da especialidade e a escolha de profissional no Agendar usam esta ligação, além da especialidade do próprio profissional.
/// </summary>
public sealed class ProfissionalDaEspecialidade
{
    private ProfissionalDaEspecialidade()
    {
        LigadoPorNome = string.Empty;
    }

    public Guid EspecialidadeId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    public DateTimeOffset LigadoEm { get; private set; }

    public string LigadoPorNome { get; private set; }

    public static ProfissionalDaEspecialidade Ligar(Guid especialidadeId, Guid profissionalId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        return new ProfissionalDaEspecialidade { EspecialidadeId = especialidadeId, ProfissionalId = profissionalId, LigadoEm = agora, LigadoPorNome = autor.Nome };
    }
}

/// <summary>
/// A ligação automática do texto antigo "Quem atende" aos profissionais (v89): compara os nomes sem maiúscula, acento, "Dr."/"Dra."
/// nem espaço; liga quando bate com UM profissional só. Sem banco: uma regra, um lugar, um teste.
/// </summary>
public static class NomesDeQuemAtende
{
    private static readonly string[] Tratamentos = ["dr", "dra", "dr.", "dra.", "doutor", "doutora", "psic", "psic.", "fga", "fga.", "ft", "ft.", "enf", "enf.", "tec", "tec.", "téc", "téc."];

    /// <summary>O nome comparável: minúsculo, sem acento, sem tratamento na frente e sem espaço nem pontuação.</summary>
    public static string Comparavel(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) return string.Empty;
        var semAcento = new string(nome.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray())
            .ToLowerInvariant();
        var partes = semAcento.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();
        while (partes.Count > 1 && Tratamentos.Contains(partes[0])) partes.RemoveAt(0);
        return new string(string.Concat(partes).Where(char.IsLetterOrDigit).ToArray());
    }

    /// <summary>Os nomes de um texto livre ("Dra. Ana Lima, Dr. Bruno e Carla / Davi"): separa por vírgula, ponto e vírgula, barra, quebra de linha e " e ".</summary>
    public static IReadOnlyList<string> Separar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? [] : System.Text.RegularExpressions.Regex.Split(texto, @"\s*(?:,|;|/|\n|\s+e\s+)\s*")
            .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

    /// <summary>
    /// Liga cada nome do texto a UM profissional (o nome comparável igual; ou, sem igual, o único que começa por ele). O que não bate,
    /// ou bate com mais de um, volta como sobra ("a ligar").
    /// </summary>
    public static (IReadOnlyList<Guid> Ligados, IReadOnlyList<string> Sobra) Ligar(string? texto, IEnumerable<(Guid Id, string Nome)> profissionais)
    {
        var lista = profissionais.Select(p => (p.Id, Nome: Comparavel(p.Nome))).Where(p => p.Nome.Length > 0).ToList();
        var ligados = new List<Guid>();
        var sobra = new List<string>();
        foreach (var nome in Separar(texto))
        {
            var c = Comparavel(nome);
            var iguais = lista.Where(p => p.Nome == c).ToList();
            if (iguais.Count == 0 && c.Length >= 4) iguais = lista.Where(p => p.Nome.StartsWith(c, StringComparison.Ordinal)).ToList();
            if (iguais.Count == 1) { if (!ligados.Contains(iguais[0].Id)) ligados.Add(iguais[0].Id); }
            else sobra.Add(nome);
        }

        return (ligados, sobra);
    }
}
