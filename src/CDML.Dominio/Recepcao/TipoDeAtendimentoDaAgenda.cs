using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// Onde o atendimento acontece: na clínica (ocupa a grade de um profissional; a coleta ocupa a de quem coleta) ou em parceria (feito
/// via convênio, fora da grade: a recepção registra o pedido e ele gera a guia para o convênio parceiro).
/// </summary>
public enum LocalDoAtendimento
{
    NaClinica = 0,
    EmParceria = 1,
}

/// <summary>
/// Um tipo de atendimento do cadastro da clínica (consulta, retorno, exame de ultrassom, sessão de psicologia…): a duração
/// própria, como vai para a guia (<see cref="Natureza"/>), a especialidade que o atende (opcional, para achar horário) e as
/// instruções de preparo que a recepção lê ao paciente. Nunca dado clínico do paciente: é texto da clínica, igual para todos.
/// Nada se apaga: o tipo que sai de uso é desativado (os agendamentos antigos continuam apontando para ele).
/// </summary>
public sealed class TipoDeAtendimentoDaAgenda
{
    public const int NomeMaximo = 80;
    public const int EspecialidadeMaxima = 120;
    public const int PreparoMaximo = 1000;
    /// <summary>Quantos convênios parceiros um exame em parceria aceita (a lista é escolha, não cadastro).</summary>
    public const int ConveniosMaximos = 30;

    /// <summary>O exame em parceria não ocupa a grade: a duração não é usada, e guarda-se este padrão porque a coluna é obrigatória.</summary>
    public const int DuracaoDaParceria = 30;

    private TipoDeAtendimentoDaAgenda()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
        ConveniosParceiros = [];
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Como o atendimento vai para o faturamento: consulta e retorno viram guia de consulta; exame, guia SP/SADT.</summary>
    public TipoDeAgendamento Natureza { get; private set; }

    public int DuracaoEmMinutos { get; private set; }

    /// <summary>A especialidade que atende este tipo (achar horário procura entre os profissionais dela). Nula: qualquer uma.</summary>
    public string? Especialidade { get; private set; }

    /// <summary>Código TUSS que vai na guia. Nulo: na consulta, o da agenda do profissional; no exame, o faturamento escolhe.</summary>
    public string? CodigoDoProcedimento { get; private set; }

    /// <summary>O que a recepção lê ao paciente ao marcar (jejum, roupa, exames a trazer). Texto da clínica, igual para todos.</summary>
    public string? InstrucoesDePreparo { get; private set; }

    /// <summary>Feito na clínica (marca-se na grade) ou em parceria (não ocupa a agenda; o pedido gera a guia para o convênio parceiro).</summary>
    public LocalDoAtendimento Local { get; private set; }

    /// <summary>
    /// Os convênios do cadastro do faturamento que fazem o exame em parceria ("os parceiros são os convênios", decisão do dono,
    /// 16/11/2026). Vazia: ninguém ligado ainda (o pedido recusa até a gerência ligar). Só com <see cref="LocalDoAtendimento.EmParceria"/>.
    /// </summary>
    public Guid[] ConveniosParceiros { get; private set; }

    /// <summary>Feito em parceria: não se marca na grade de nenhum profissional da clínica.</summary>
    public bool EmParceria => Local == LocalDoAtendimento.EmParceria;

    /// <summary>O convênio faz este exame em parceria (está entre os ligados).</summary>
    public bool FeitoPor(Guid convenioId) => EmParceria && ConveniosParceiros.Contains(convenioId);

    public bool Ativo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    public static TipoDeAtendimentoDaAgenda Criar(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo,
        string? preparo, Autor autor, DateTimeOffset agora, LocalDoAtendimento local = LocalDoAtendimento.NaClinica, IEnumerable<Guid>? convenios = null)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var t = new TipoDeAtendimentoDaAgenda { Id = Guid.NewGuid(), Ativo = true, CriadoEm = agora, CriadoPorNome = autor.Nome };
        t.Definir(nome, natureza, duracaoEmMinutos, especialidade, codigo, preparo, local, convenios);
        return t;
    }

    /// <summary>Muda o cadastro. O que já foi marcado guarda a duração com que foi marcado. Onde é feito vai sempre explícito (nunca volta à clínica por esquecimento).</summary>
    public void Alterar(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo, string? preparo, Autor autor, DateTimeOffset agora,
        LocalDoAtendimento local, IEnumerable<Guid>? convenios)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Definir(nome, natureza, duracaoEmMinutos, especialidade, codigo, preparo, local, convenios);
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Desativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Ativo)
        {
            throw new RegraVioladaException("Este tipo de atendimento já está desativado.", "tipo");
        }

        Ativo = false;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Reativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Ativo = true;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>
    /// Onde o exame aparece no mapa do corpo (chave de <see cref="Consultorio.RegioesDoCorpo"/>; nula: fora do mapa). Cadastro da
    /// clínica, não código: o eco liga ao coração, o Doppler às carótidas (dono, fase 2 do mapa, 20/11/2026).
    /// </summary>
    public string? RegiaoDoCorpo { get; private set; }

    /// <summary>A medida em número que o exame dá, para a série no tempo ("FE", "Glicemia"). Nula: o exame é só texto.</summary>
    public string? MedidaDaSerie { get; private set; }

    public string? UnidadeDaSerie { get; private set; }

    /// <summary>A linha de referência do gráfico (54 na FE, 99 na glicemia de jejum).</summary>
    public decimal? ReferenciaDaSerie { get; private set; }

    /// <summary>Verdadeiro: a referência é o mínimo (abaixo dela é alterado, como a FE); falso: é o máximo (acima é alterado).</summary>
    public bool ReferenciaEhMinima { get; private set; }

    public const int MedidaMaxima = 40;
    public const int UnidadeMaxima = 16;

    /// <summary>Liga o exame a uma região do mapa do corpo e, quando dá número, à série com a linha de referência.</summary>
    public void DefinirNoMapa(string? regiao, string? medida, string? unidade, decimal? referencia, bool referenciaEhMinima, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var erros = new List<ErroDeCampo>();
        // "corpo": o exame sistêmico (glicemia, hemograma), que aparece no "Corpo inteiro" e não num órgão.
        var chave = regiao?.Trim();
        var r = string.IsNullOrEmpty(chave) ? null : chave == Consultorio.RegioesDoCorpo.Corpo ? chave : Consultorio.RegioesDoCorpo.Achar(chave)?.Chave;
        if (!string.IsNullOrWhiteSpace(regiao) && r is null) erros.Add(new ErroDeCampo("regiaoDoCorpo", "Escolha uma região do mapa do corpo."));
        var m = medida?.Trim();
        var u = unidade?.Trim();
        if (m is { Length: > MedidaMaxima }) erros.Add(new ErroDeCampo("medidaDaSerie", $"A medida tem até {MedidaMaxima} caracteres."));
        if (u is { Length: > UnidadeMaxima }) erros.Add(new ErroDeCampo("unidadeDaSerie", $"A unidade tem até {UnidadeMaxima} caracteres."));
        if (string.IsNullOrEmpty(m) && (referencia is not null || !string.IsNullOrEmpty(u))) erros.Add(new ErroDeCampo("medidaDaSerie", "Diga a medida (ex.: FE) antes da unidade e da referência."));
        if (!string.IsNullOrEmpty(m) && r is null) erros.Add(new ErroDeCampo("regiaoDoCorpo", "A série aparece no órgão: escolha a região do corpo."));
        if (erros.Count > 0) throw new RegrasVioladasException(erros);
        RegiaoDoCorpo = r;
        MedidaDaSerie = string.IsNullOrEmpty(m) ? null : m;
        UnidadeDaSerie = string.IsNullOrEmpty(m) || string.IsNullOrEmpty(u) ? null : u;
        ReferenciaDaSerie = string.IsNullOrEmpty(m) ? null : referencia;
        ReferenciaEhMinima = !string.IsNullOrEmpty(m) && referencia is not null && referenciaEhMinima;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>A especialidade foi renomeada no cadastro: o tipo passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = novoNome;

    private void Definir(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo, string? preparo,
        LocalDoAtendimento local, IEnumerable<Guid>? convenios)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0)
        {
            throw new RegraVioladaException("Dê um nome ao tipo (por exemplo: Consulta, Retorno, Sessão de psicologia).", "nome");
        }

        if (n.Length > NomeMaximo)
        {
            throw new RegraVioladaException($"O nome passa de {NomeMaximo} caracteres: resuma.", "nome");
        }

        if (!Enum.IsDefined(natureza))
        {
            throw new RegraVioladaException("Escolha como vai para a guia: consulta, retorno ou exame.", "natureza");
        }

        if (duracaoEmMinutos is < AgendaDoProfissional.DuracaoMinima or > AgendaDoProfissional.DuracaoMaxima || duracaoEmMinutos % 5 != 0)
        {
            throw new RegraVioladaException($"A duração vai de {AgendaDoProfissional.DuracaoMinima} a {AgendaDoProfissional.DuracaoMaxima} minutos, de 5 em 5.", "duracao");
        }

        var e = string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim();
        if (e?.Length > EspecialidadeMaxima)
        {
            throw new RegraVioladaException($"A especialidade passa de {EspecialidadeMaxima} caracteres.", "especialidade");
        }

        string? c = null;
        if (!string.IsNullOrWhiteSpace(codigo))
        {
            c = Faturamento.Procedimento.LimparCodigo(codigo);
            if (c.Length is < 8 or > 10)
            {
                throw new RegraVioladaException("O código do procedimento tem de 8 a 10 números (TUSS).", "procedimento");
            }
        }

        var p = string.IsNullOrWhiteSpace(preparo) ? null : preparo.Trim();
        if (p?.Length > PreparoMaximo)
        {
            throw new RegraVioladaException($"As instruções de preparo passam de {PreparoMaximo} caracteres: resuma.", "preparo");
        }

        if (!Enum.IsDefined(local))
        {
            throw new RegraVioladaException("Escolha onde é feito: na clínica ou em parceria.", "local");
        }

        // O convênio parceiro só existe no exame em parceria; a ordem é a da escolha, sem repetir.
        var cv = local == LocalDoAtendimento.EmParceria ? (convenios ?? []).Where(c => c != Guid.Empty).Distinct().ToArray() : [];
        if (cv.Length > ConveniosMaximos)
        {
            throw new RegraVioladaException($"Escolha até {ConveniosMaximos} convênios parceiros.", "convenios");
        }

        Nome = n;
        Natureza = natureza;
        DuracaoEmMinutos = duracaoEmMinutos;
        Especialidade = e;
        CodigoDoProcedimento = c;
        InstrucoesDePreparo = p;
        Local = local;
        ConveniosParceiros = cv;
    }
}
