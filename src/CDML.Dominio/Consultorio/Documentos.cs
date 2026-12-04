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

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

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

        if (FaltaPosologia(lista) is { } falta)
        {
            throw new RegraVioladaException(falta, "itens");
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

    /// <summary>
    /// M1 (teste de uso do Médico, 01/12/2026): a busca de medicamentos põe "Dipirona 500 mg comprimido — " e a posologia vai depois
    /// do travessão. Item que termina no travessão está sem posologia: a receita (do atendimento, dos documentos e sem atendimento)
    /// não sai. Devolve a frase com os itens que faltam, ou nulo. Item escrito à mão, sem travessão, é do médico: passa.
    /// </summary>
    public static string? FaltaPosologia(IEnumerable<string>? itens)
    {
        var sem = (itens ?? []).Select(i => i?.Trim() ?? string.Empty).Where(i => i.EndsWith('—') || i.EndsWith('–'))
            .Select(i => i.TrimEnd('—', '–').Trim()).ToList();
        return sem.Count == 0 ? null
            : $"Falta a posologia de: {string.Join("; ", sem)}. Escreva depois do travessão como tomar (dose, intervalo e por quantos dias).";
    }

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

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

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
/// O pedido de exame do profissional. <see cref="EmParceria"/>, <see cref="PedidoEmParceriaId"/> e <see cref="LigadoEm"/> são
/// colunas dos antigos exames em parceria (saíram do sistema em 22/11/2026): o código não lê nem grava mais.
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

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    /// <summary>O exame do catálogo da clínica (Configuração › Especialidades e exames), quando há.</summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    public string Exame { get; private set; }

    public bool EmParceria { get; private set; }

    public string? Indicacao { get; private set; }

    public string ProfissionalNome { get; private set; }

    public DateTimeOffset PedidoEm { get; private set; }

    public Guid? PedidoEmParceriaId { get; private set; }

    public DateTimeOffset? LigadoEm { get; private set; }

    public static PedidoDeExame Registrar(AtendimentoClinico atendimento, Guid? tipoDeAtendimentoId, string? exame, string? indicacao, Autor autor, DateTimeOffset agora) =>
        Registrar(OrigemDoDocumento.DoAtendimento(atendimento), tipoDeAtendimentoId, exame, indicacao, autor, agora);

    public static PedidoDeExame Registrar(OrigemDoDocumento origem, Guid? tipoDeAtendimentoId, string? exame, string? indicacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(autor);
        var nome = RegrasDoConsultorio.Texto(exame, ExameMaximo, "exame", "O nome do exame")
            ?? throw new RegraVioladaException("Escolha o exame do catálogo ou escreva o nome.", "exame");
        return new PedidoDeExame
        {
            Id = Guid.NewGuid(), AtendimentoId = origem.AtendimentoId, PacienteId = origem.PacienteId, ProfissionalId = origem.ProfissionalId,
            TipoDeAtendimentoId = tipoDeAtendimentoId, Exame = nome,
            Indicacao = RegrasDoConsultorio.Texto(indicacao, IndicacaoMaxima, "indicacao", "A indicação"), ProfissionalNome = autor.Nome, PedidoEm = agora,
        };
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>
/// Um arquivo na ficha do paciente (exame trazido, laudo, imagem). O conteúdo fica na porta de arquivos; aqui, o que é, de
/// quando, quem enviou. Não se apaga: o enviado por engano sai das listas com motivo e trilha (v100), e o arquivo fica guardado.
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

    /// <summary>v100 (dono, 01/12/2026): o horário em que o paciente trouxe o exame (anexado ao agendar ou na recepção).</summary>
    public Guid? AgendamentoId { get; private set; }

    public DateTimeOffset? ApagadoEm { get; private set; }

    public string? ApagadoPorNome { get; private set; }

    public string? MotivoDaExclusao { get; private set; }

    public bool Apagado => ApagadoEm is not null;

    /// <summary>Confere o que se pode conferir antes de guardar o arquivo (tipo e tamanho).</summary>
    /// <summary>O PDF que o próprio sistema gera (as imagens do exame DICOM, 28/11/2026): pode passar dos 20 MB de um envio.</summary>
    public const long TamanhoMaximoGerado = 100L * 1024 * 1024;

    public static void ConferirAntes(TipoDeAnexo tipo, DateOnly? dataDoDocumento, DateOnly hoje, long? tamanho, long? tamanhoMaximo = null)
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

        if (tamanho > (tamanhoMaximo ?? TamanhoMaximo))
        {
            throw new RegraVioladaException(tamanhoMaximo is null
                ? "O arquivo passa de 20 MB: envie uma versão menor (PDF ou foto com menos resolução)."
                : "O PDF passa do limite: marque menos imagens.", "arquivo");
        }
    }

    public static AnexoDoPaciente Registrar(Guid pacienteId, Guid? atendimentoId, TipoDeAnexo tipo, string? descricao, DateOnly? dataDoDocumento,
        string chave, string nomeOriginal, string tipoDeConteudo, long tamanho, string sha256, DateOnly hoje, Autor autor, DateTimeOffset agora,
        long? tamanhoMaximo = null)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirAntes(tipo, dataDoDocumento, hoje, tamanho, tamanhoMaximo);
        if (tamanho > (tamanhoMaximo ?? TamanhoMaximo))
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

    /// <summary>Liga o anexo ao horário em que o paciente o trouxe (v100).</summary>
    public void LigarAoAgendamento(Guid agendamentoId) => AgendamentoId = agendamentoId;

    /// <summary>
    /// Tira o anexo das listas (enviado por engano, do paciente errado): só com motivo; quem e quando ficam no registro. O arquivo
    /// continua guardado (a porta de arquivos nunca apaga).
    /// </summary>
    public void Apagar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Apagado)
        {
            throw new RegraVioladaException("Este arquivo já foi apagado.", "arquivo");
        }

        MotivoDaExclusao = RegrasDoConsultorio.Texto(motivo, DescricaoMaxima, "motivo", "O motivo")
            ?? throw new RegraVioladaException("Diga por que o arquivo sai (ex.: exame de outro paciente).", "motivo");
        ApagadoEm = agora;
        ApagadoPorNome = autor.Nome;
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
