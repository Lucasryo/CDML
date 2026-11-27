using System.Collections.Concurrent;
using System.Threading.Channels;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio.Dicom;

/// <summary>Uma importação em andamento (em memória: a pasta temporária é dela e some com ela).</summary>
public sealed class ImportacaoDicom
{
    internal ImportacaoDicom(Guid id, Guid? pacienteId, Guid? atendimentoId, Guid? usuarioId, string pasta, DateTimeOffset criadaEm)
    {
        Id = id;
        PacienteId = pacienteId;
        AtendimentoId = atendimentoId;
        UsuarioId = usuarioId;
        Pasta = pasta;
        CriadaEm = criadaEm;
    }

    public Guid Id { get; }

    /// <summary>Nulo na importação sem paciente (Exames de imagem › Importar): escolhido depois, pela sugestão ou pela busca.</summary>
    public Guid? PacienteId { get; internal set; }

    public Guid? AtendimentoId { get; }

    /// <summary>Quem enviou: só essa pessoa vê as miniaturas e guarda (a importação ainda não é prontuário).</summary>
    public Guid? UsuarioId { get; }

    public string Pasta { get; }

    public string ArquivoZip => Path.Combine(Pasta, "exame.zip");

    public DateTimeOffset CriadaEm { get; }

    public SituacaoDaImportacaoDicom Situacao { get; internal set; } = SituacaoDaImportacaoDicom.NaFila;

    public int Percentual { get; internal set; }

    public string Etapa { get; internal set; } = "Na fila";

    public string? Erro { get; internal set; }

    public LeituraDoExameDicom? Leitura { get; internal set; }

    internal CancellationTokenSource Cancelamento { get; } = new();
}

/// <summary>
/// A fila do segundo plano dos exames DICOM (singleton): uma importação por vez (a máquina é pequena), o andamento para a tela, e a
/// pasta temporária de cada uma apagada SEMPRE: ao guardar, ao cancelar, em erro e, esquecida, em 2 h (<see cref="Varrer"/>).
/// </summary>
public sealed class FilaDeExamesDicom
{
    private readonly ConcurrentDictionary<Guid, ImportacaoDicom> _importacoes = new();
    private readonly Channel<Guid> _canal = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public FilaDeExamesDicom(string? pastaBase = null)
    {
        PastaBase = pastaBase ?? Path.Combine(Path.GetTempPath(), "cdml-dicom");
        Directory.CreateDirectory(PastaBase);
    }

    public string PastaBase { get; }

    public ImportacaoDicom Criar(Guid? pacienteId, Guid? atendimentoId, Guid? usuarioId, DateTimeOffset agora)
    {
        var id = Guid.NewGuid();
        var pasta = Path.Combine(PastaBase, id.ToString("N"));
        Directory.CreateDirectory(pasta);
        var importacao = new ImportacaoDicom(id, pacienteId, atendimentoId, usuarioId, pasta, agora);
        _importacoes[id] = importacao;
        return importacao;
    }

    public void Enfileirar(ImportacaoDicom importacao)
    {
        ArgumentNullException.ThrowIfNull(importacao);
        _canal.Writer.TryWrite(importacao.Id);
    }

    public ImportacaoDicom? Obter(Guid id) => _importacoes.TryGetValue(id, out var i) ? i : null;

    /// <summary>Tira a importação e apaga a pasta dela (cancela o processamento, se estiver rodando).</summary>
    public void Remover(Guid id)
    {
        if (_importacoes.TryRemove(id, out var i))
        {
            i.Cancelamento.Cancel();
            ApagarPasta(i.Pasta);
            i.Cancelamento.Dispose();
        }
    }

    /// <summary>A espera do segundo plano: processa as importações na ordem, uma por vez, até o fim do serviço.</summary>
    public async Task ExecutarAsync(IProcessadorDeExameDicom processador, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(processador);
        await foreach (var id in _canal.Reader.ReadAllAsync(ct).ConfigureAwait(false))
        {
            if (Obter(id) is { } importacao)
            {
                await ProcessarAsync(importacao, processador, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Processa uma importação. Nunca lança: o erro vira a frase da tela, e a pasta é limpa (fica só o estado, para a mensagem).</summary>
    public static async Task ProcessarAsync(ImportacaoDicom importacao, IProcessadorDeExameDicom processador, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(importacao);
        ArgumentNullException.ThrowIfNull(processador);
        if (importacao.Situacao != SituacaoDaImportacaoDicom.NaFila)
        {
            return;
        }

        using var junto = CancellationTokenSource.CreateLinkedTokenSource(ct, importacao.Cancelamento.Token);
        try
        {
            var progresso = new AoVivo(a =>
            {
                if (importacao.Situacao is SituacaoDaImportacaoDicom.Cancelada or SituacaoDaImportacaoDicom.Falhou or SituacaoDaImportacaoDicom.Pronta) return;
                (importacao.Situacao, importacao.Percentual, importacao.Etapa) = (a.Situacao, Math.Clamp(a.Percentual, 0, 99), a.Etapa);
            });
            importacao.Situacao = SituacaoDaImportacaoDicom.Lendo;
            importacao.Etapa = "Abrindo o zip";
            var leitura = await processador.ProcessarAsync(importacao.ArquivoZip, importacao.Pasta, progresso, junto.Token).ConfigureAwait(false);
            ApagarArquivo(importacao.ArquivoZip); // o zip original não fica (nem na pasta temporária, depois de lido)
            importacao.Leitura = leitura;
            importacao.Percentual = 100;
            importacao.Etapa = $"{leitura.Estudos.Sum(e => e.Series.Sum(s => s.Imagens.Count))} imagens lidas";
            importacao.Situacao = SituacaoDaImportacaoDicom.Pronta;
        }
        catch (OperationCanceledException)
        {
            importacao.Situacao = SituacaoDaImportacaoDicom.Cancelada;
            importacao.Etapa = "Cancelada";
            ApagarPasta(importacao.Pasta);
        }
        catch (ZipDicomRecusadoException e)
        {
            Falhar(importacao, e.Message);
        }
#pragma warning disable CA1031 // qualquer outra falha vira a frase da tela; nada fica pela metade na pasta
        catch (Exception)
        {
            Falhar(importacao, "Não foi possível ler o exame. Confira se o zip é o que sai da máquina (DICOM) e tente de novo.");
        }
#pragma warning restore CA1031
    }

    /// <summary>Apaga as importações esquecidas (mais de 2 h) e as pastas órfãs (de antes de o serviço reiniciar).</summary>
    public void Varrer(DateTimeOffset agora)
    {
        foreach (var i in _importacoes.Values.Where(i => agora - i.CriadaEm > RegrasDoExameDicom.ImportacaoEsquecida).ToList())
        {
            Remover(i.Id);
        }

        if (!Directory.Exists(PastaBase))
        {
            return;
        }

        foreach (var pasta in Directory.EnumerateDirectories(PastaBase))
        {
            if (!Guid.TryParseExact(Path.GetFileName(pasta), "N", out var id) || !_importacoes.ContainsKey(id))
            {
                ApagarPasta(pasta);
            }
        }
    }

    private static void Falhar(ImportacaoDicom importacao, string frase)
    {
        importacao.Situacao = SituacaoDaImportacaoDicom.Falhou;
        importacao.Erro = frase;
        importacao.Etapa = "Não foi possível ler";
        ApagarPasta(importacao.Pasta);
    }

    internal static void ApagarPasta(string pasta)
    {
        try
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void ApagarArquivo(string arquivo)
    {
        try
        {
            File.Delete(arquivo);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>O andamento aplicado na hora (o Progress do .NET posta num contexto; aqui a tela só lê o estado).</summary>
    private sealed class AoVivo(Action<AndamentoDicom> aplicar) : IProgress<AndamentoDicom>
    {
        public void Report(AndamentoDicom value) => aplicar(value);
    }
}
