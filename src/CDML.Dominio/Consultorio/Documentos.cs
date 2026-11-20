using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// De onde o documento clínico nasce (dono, 20/11/2026: "o médico prescreve sem entrar em atendimento"): do atendimento, ou
/// sem atendimento, do paciente e do profissional que assina. A mesma regra de cada documento vale nos dois casos.
/// </summary>
public sealed record OrigemDoDocumento(Guid? AtendimentoId, Guid PacienteId, Guid ProfissionalId)
{
    public static OrigemDoDocumento DoAtendimento(AtendimentoClinico atendimento)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        return new OrigemDoDocumento(atendimento.Id, atendimento.PacienteId, atendimento.ProfissionalId);
    }

    public static OrigemDoDocumento SemAtendimento(Guid pacienteId, Guid profissionalId) => new(null, pacienteId, profissionalId);
}

/// <summary>
/// Uma prescrição emitida no atendimento: itens livres (medicamento e como usar), mais orientações. Não se apaga nem se
/// altera: prescrição errada se refaz com outra.
/// </summary>
public sealed class Prescricao
{
    public const int ItensMaximos = 30;
    public const int ItemMaximo = 300;
    public const int OrientacoesMaximas = 2000;

    private Prescricao()
    {
        Itens = [];
        ProfissionalNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Nulo: emitido sem atendimento (Documentos › Novo documento).</summary>
    public Guid? AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    public List<string> Itens { get; private set; }

    public string? Orientacoes { get; private set; }

    public string ProfissionalNome { get; private set; }

    public DateTimeOffset EmitidaEm { get; private set; }

    public static Prescricao Emitir(AtendimentoClinico atendimento, IEnumerable<string>? itens, string? orientacoes, Autor autor, DateTimeOffset agora) =>
        Emitir(OrigemDoDocumento.DoAtendimento(atendimento), itens, orientacoes, autor, agora);

    public static Prescricao Emitir(OrigemDoDocumento origem, IEnumerable<string>? itens, string? orientacoes, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(autor);
        var lista = LimparItens(itens);
        if (lista.Count == 0)
        {
            throw new RegraVioladaException("Escreva pelo menos um item da prescrição.", "itens");
        }

        // Notificação de receita (amarela ou azul) não sai em papel comum: requisito sanitário L6.
        RegrasDaNotificacaoDeReceita.Conferir(lista);
        return new Prescricao
        {
            Id = Guid.NewGuid(), AtendimentoId = origem.AtendimentoId, PacienteId = origem.PacienteId, ProfissionalId = origem.ProfissionalId, Itens = lista,
            Orientacoes = RegrasDoConsultorio.Texto(orientacoes, OrientacoesMaximas, "orientacoes", "As orientações"), ProfissionalNome = autor.Nome, EmitidaEm = agora,
        };
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    /// <summary>Os itens limpos (sem linha vazia), conferidos no tamanho. Regra única da prescrição e do modelo.</summary>
    public static List<string> LimparItens(IEnumerable<string>? itens)
    {
        var lista = (itens ?? []).Select(i => i?.Trim() ?? string.Empty).Where(i => i.Length > 0).ToList();
        if (lista.Count > ItensMaximos)
        {
            throw new RegraVioladaException($"A prescrição tem mais de {ItensMaximos} itens: divida em duas.", "itens");
        }

        var longo = lista.FindIndex(i => i.Length > ItemMaximo);
        return longo >= 0
            ? throw new RegraVioladaException($"O item {longo + 1} passa de {ItemMaximo} caracteres: resuma ou use as orientações.", "itens")
            : lista;
    }
}

/// <summary>Um modelo de prescrição do profissional (a receita que ele repete). Arquivar tira da lista; nada se apaga.</summary>
public sealed class ModeloDePrescricao
{
    public const int NomeMaximo = 80;

    private ModeloDePrescricao()
    {
        Nome = string.Empty;
        Itens = [];
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    public string Nome { get; private set; }

    public List<string> Itens { get; private set; }

    public string? Orientacoes { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset AlteradoEm { get; private set; }

    public static ModeloDePrescricao Criar(Guid profissionalId, string? nome, IEnumerable<string>? itens, string? orientacoes, DateTimeOffset agora)
    {
        var m = new ModeloDePrescricao { Id = Guid.NewGuid(), ProfissionalId = profissionalId, Ativo = true };
        m.Alterar(nome, itens, orientacoes, agora);
        return m;
    }

    public void Alterar(string? nome, IEnumerable<string>? itens, string? orientacoes, DateTimeOffset agora)
    {
        var n = RegrasDoConsultorio.Texto(nome, NomeMaximo, "nome", "O nome do modelo")
            ?? throw new RegraVioladaException("Dê um nome ao modelo (por exemplo: Gripe adulto).", "nome");
        var lista = Prescricao.LimparItens(itens);
        if (lista.Count == 0)
        {
            throw new RegraVioladaException("O modelo precisa de pelo menos um item.", "itens");
        }

        // O modelo não guarda o que a receita não pode levar (notificação de receita, L6): a recusa vem ao salvar, não na emissão.
        RegrasDaNotificacaoDeReceita.Conferir(lista);

        Nome = n;
        Itens = lista;
        Orientacoes = RegrasDoConsultorio.Texto(orientacoes, Prescricao.OrientacoesMaximas, "orientacoes", "As orientações");
        AlteradoEm = agora;
    }

    public void Arquivar(DateTimeOffset agora)
    {
        Ativo = false;
        AlteradoEm = agora;
    }
}

/// <summary>
/// Um atestado emitido no atendimento. O CID só se grava com a autorização do paciente (Código de Ética Médica): sem ela,
/// o atestado sai sem diagnóstico. Não se apaga.
/// </summary>
public sealed class Atestado
{
    public const int DiasMaximos = 365;
    public const int ObservacaoMaxima = 500;

    private Atestado()
    {
        Codigo = string.Empty;
        ProfissionalNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Nulo: emitido sem atendimento (Documentos › Novo documento).</summary>
    public Guid? AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public string Codigo { get; private set; }

    public DateOnly Data { get; private set; }

    /// <summary>Dias de afastamento; 0 = só o período do atendimento.</summary>
    public int Dias { get; private set; }

    public string? Cid { get; private set; }

    public string? Observacao { get; private set; }

    public string ProfissionalNome { get; private set; }

    public DateTimeOffset EmitidoEm { get; private set; }

    /// <summary>
    /// O CID que vai no atestado (C37): só com a autorização do paciente; sem ela, o atestado sai sem CID, como a confirmação diz.
    /// A tela manda este, e a frase da confirmação vem de <see cref="FraseDoCid"/>: as duas dizem a mesma coisa.
    /// </summary>
    public static string? CidQueVai(string? cid, bool cidAutorizado) => cidAutorizado && !string.IsNullOrWhiteSpace(cid) ? cid.Trim().ToUpperInvariant() : null;

    /// <summary>A frase da confirmação sobre o CID, a partir do que a pessoa escreveu e marcou.</summary>
    public static string FraseDoCid(string? cid, bool cidAutorizado) =>
        CidQueVai(cid, cidAutorizado) is { } vai ? $"com o CID {vai}"
        : string.IsNullOrWhiteSpace(cid) ? "sem CID"
        : $"sem o CID {cid.Trim().ToUpperInvariant()} (o paciente não autorizou)";

    public static Atestado Emitir(AtendimentoClinico atendimento, DateOnly data, int dias, string? cid, bool cidAutorizado, string? observacao, Autor autor, DateTimeOffset agora) =>
        Emitir(OrigemDoDocumento.DoAtendimento(atendimento), data, dias, cid, cidAutorizado, observacao, autor, agora);

    public static Atestado Emitir(OrigemDoDocumento origem, DateOnly data, int dias, string? cid, bool cidAutorizado, string? observacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(autor);
        if (dias is < 0 or > DiasMaximos)
        {
            throw new RegraVioladaException($"Os dias de afastamento vão de 0 a {DiasMaximos}.", "dias");
        }

        var c = RegrasDoConsultorio.Cid(cid);
        if (c is not null && !cidAutorizado)
        {
            throw new RegraVioladaException("O CID só vai no atestado com a autorização do paciente: marque a autorização ou deixe o CID em branco.", "cid");
        }

        var id = Guid.NewGuid();
        return new Atestado
        {
            Id = id, AtendimentoId = origem.AtendimentoId, PacienteId = origem.PacienteId, Codigo = $"AT-{agora:yyyy}-{id.ToString("N")[..8].ToUpperInvariant()}",
            Data = data, Dias = dias, Cid = c, Observacao = RegrasDoConsultorio.Texto(observacao, ObservacaoMaxima, "observacao", "A observação"),
            ProfissionalNome = autor.Nome, EmitidoEm = agora,
        };
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>
/// O pedido de exame do profissional. Se o exame é do catálogo e feito em parceria, a recepção registra o pedido em parceria
/// (que cria o rascunho da guia) e o liga aqui, uma vez.
/// </summary>
public sealed class PedidoDeExame
{
    public const int ExameMaximo = 120;
    public const int IndicacaoMaxima = 500;

    private PedidoDeExame()
    {
        Exame = string.Empty;
        ProfissionalNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Nulo: emitido sem atendimento (Documentos › Novo documento).</summary>
    public Guid? AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>O exame do catálogo da clínica (Configuração › Especialidades e exames), quando há.</summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    public string Exame { get; private set; }

    public bool EmParceria { get; private set; }

    public string? Indicacao { get; private set; }

    public string ProfissionalNome { get; private set; }

    public DateTimeOffset PedidoEm { get; private set; }

    /// <summary>O <see cref="Recepcao.PedidoDeExameEmParceria"/> que a recepção registrou para este pedido.</summary>
    public Guid? PedidoEmParceriaId { get; private set; }

    public DateTimeOffset? LigadoEm { get; private set; }

    public static PedidoDeExame Registrar(AtendimentoClinico atendimento, Guid? tipoDeAtendimentoId, string? exame, bool emParceria, string? indicacao, Autor autor, DateTimeOffset agora) =>
        Registrar(OrigemDoDocumento.DoAtendimento(atendimento), tipoDeAtendimentoId, exame, emParceria, indicacao, autor, agora);

    public static PedidoDeExame Registrar(OrigemDoDocumento origem, Guid? tipoDeAtendimentoId, string? exame, bool emParceria, string? indicacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(autor);
        var nome = RegrasDoConsultorio.Texto(exame, ExameMaximo, "exame", "O nome do exame")
            ?? throw new RegraVioladaException("Escolha o exame do catálogo ou escreva o nome.", "exame");
        return new PedidoDeExame
        {
            Id = Guid.NewGuid(), AtendimentoId = origem.AtendimentoId, PacienteId = origem.PacienteId, ProfissionalId = origem.ProfissionalId,
            TipoDeAtendimentoId = tipoDeAtendimentoId, Exame = nome, EmParceria = emParceria,
            Indicacao = RegrasDoConsultorio.Texto(indicacao, IndicacaoMaxima, "indicacao", "A indicação"), ProfissionalNome = autor.Nome, PedidoEm = agora,
        };
    }

    public void LigarAoPedidoEmParceria(Recepcao.PedidoDeExameEmParceria pedido, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (PedidoEmParceriaId is not null)
        {
            throw new RegraVioladaException("Este pedido já foi encaminhado.", "pedido");
        }

        if (pedido.PacienteId != PacienteId)
        {
            throw new RegraVioladaException("O pedido em parceria é de outro paciente.", "pedido");
        }

        PedidoEmParceriaId = pedido.Id;
        LigadoEm = agora;
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>
/// Um arquivo na ficha do paciente (exame trazido, laudo, imagem). O conteúdo fica na porta de arquivos; aqui, o que é, de
/// quando, quem enviou. Não se apaga.
/// </summary>
public sealed class AnexoDoPaciente
{
    public const int DescricaoMaxima = 200;
    public const long TamanhoMaximo = 20L * 1024 * 1024;

    private AnexoDoPaciente()
    {
        Descricao = string.Empty;
        Chave = string.Empty;
        NomeOriginal = string.Empty;
        TipoDeConteudo = string.Empty;
        Sha256 = string.Empty;
        EnviadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid? AtendimentoId { get; private set; }

    public TipoDeAnexo Tipo { get; private set; }

    public string Descricao { get; private set; }

    public DateOnly? DataDoDocumento { get; private set; }

    public string Chave { get; private set; }

    public string NomeOriginal { get; private set; }

    public string TipoDeConteudo { get; private set; }

    public long Tamanho { get; private set; }

    public string Sha256 { get; private set; }

    public Guid? EnviadoPorId { get; private set; }

    public string EnviadoPorNome { get; private set; }

    public DateTimeOffset EnviadoEm { get; private set; }

    /// <summary>Confere o que se pode conferir antes de guardar o arquivo (tipo e tamanho).</summary>
    public static void ConferirAntes(TipoDeAnexo tipo, DateOnly? dataDoDocumento, DateOnly hoje, long? tamanho)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha o tipo do arquivo.", "tipo");
        }

        if (dataDoDocumento is { } d && d > hoje)
        {
            throw new RegraVioladaException("A data do documento não pode ser depois de hoje.", "data");
        }

        if (tamanho is 0)
        {
            throw new RegraVioladaException("O arquivo está vazio.", "arquivo");
        }

        if (tamanho > TamanhoMaximo)
        {
            throw new RegraVioladaException("O arquivo passa de 20 MB: envie uma versão menor (PDF ou foto com menos resolução).", "arquivo");
        }
    }

    public static AnexoDoPaciente Registrar(Guid pacienteId, Guid? atendimentoId, TipoDeAnexo tipo, string? descricao, DateOnly? dataDoDocumento,
        string chave, string nomeOriginal, string tipoDeConteudo, long tamanho, string sha256, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirAntes(tipo, dataDoDocumento, hoje, tamanho);
        if (tamanho > TamanhoMaximo)
        {
            throw new RegraVioladaException("O arquivo passa de 20 MB: envie uma versão menor.", "arquivo");
        }

        var nome = string.IsNullOrWhiteSpace(nomeOriginal) ? "arquivo" : nomeOriginal.Trim();
        return new AnexoDoPaciente
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, AtendimentoId = atendimentoId, Tipo = tipo,
            Descricao = RegrasDoConsultorio.Texto(descricao, DescricaoMaxima, "descricao", "A descrição") ?? RotulosDoConsultorio.Rotulo(tipo),
            DataDoDocumento = dataDoDocumento, Chave = chave, NomeOriginal = nome.Length > 200 ? nome[..200] : nome, TipoDeConteudo = tipoDeConteudo,
            Tamanho = tamanho, Sha256 = sha256, EnviadoPorId = autor.Id, EnviadoPorNome = autor.Nome, EnviadoEm = agora,
        };
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>
/// O resumo clínico do paciente (alergias e medicamentos em uso), um por paciente: o que o profissional precisa ver antes de
/// tudo. A última versão vale; a trilha guarda quem mudou.
/// </summary>
public sealed class ResumoClinicoDoPaciente
{
    public const int TextoMaximo = 1000;

    private ResumoClinicoDoPaciente()
    {
        AtualizadoPorNome = string.Empty;
    }

    /// <summary>O mesmo id do paciente (um resumo por paciente).</summary>
    public Guid Id { get; private set; }

    public string? Alergias { get; private set; }

    public string? MedicamentosEmUso { get; private set; }

    public DateTimeOffset AtualizadoEm { get; private set; }

    public string AtualizadoPorNome { get; private set; }

    public static ResumoClinicoDoPaciente Novo(Guid pacienteId) => new() { Id = pacienteId };

    public void Atualizar(string? alergias, string? medicamentos, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Alergias = RegrasDoConsultorio.Texto(alergias, TextoMaximo, "alergias", "As alergias");
        MedicamentosEmUso = RegrasDoConsultorio.Texto(medicamentos, TextoMaximo, "medicamentos", "Os medicamentos em uso");
        AtualizadoEm = agora;
        AtualizadoPorNome = autor.Nome;
    }
}
