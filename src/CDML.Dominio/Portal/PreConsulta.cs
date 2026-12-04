using System.Text.Encodings.Web;
using System.Text.Json;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Portal;

/// <summary>Em que ponto da janela a consulta está para a pré-consulta.</summary>
public enum JanelaDaPreConsulta
{
    /// <summary>Faltam mais de <see cref="PreConsulta.DiasAntes"/> dias: ainda não abre.</summary>
    Cedo = 1,

    /// <summary>O paciente responde e edita.</summary>
    Aberta = 2,

    /// <summary>A hora da consulta chegou: não edita mais.</summary>
    Encerrada = 3,
}

/// <summary>
/// A pré-consulta (v111): o que o paciente conta pelo portal, antes de vir, para o médico abrir o atendimento com isso lido. É um
/// recado estruturado do paciente para o médico, nunca triagem: nada aqui classifica urgência, pontua ou sugere conduta. Uma por
/// agendamento. Dado clínico: só o próprio paciente (no portal) e quem lê o prontuário (no consultório) veem as respostas; a
/// recepção só sabe que foi respondida. Sem <see cref="RespondidaEm"/>, é rascunho do paciente e o médico não vê.
/// </summary>
public sealed class PreConsulta
{
    /// <summary>A partir de quantos dias antes da consulta o paciente pode responder.</summary>
    public const int DiasAntes = 3;

    /// <summary>
    /// O teto do JSON guardado (o tamanho da coluna). Os limites das perguntas somam 2000 letras; com as chaves e com aspas e
    /// barras escapadas (cada uma vira duas) o pior caso comum fica perto de 4400. Passou disso (caracteres de controle, que
    /// viram seis), <see cref="Responder"/> recusa com a frase, antes de chegar ao banco.
    /// </summary>
    public const int RespostasMaximo = 6000;

    public const string Abertura = "Paciente refere, em pré-consulta pelo portal:";

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private PreConsulta()
    {
        Respostas = "[]";
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    /// <summary>As respostas (chave da pergunta, valor e complemento), em JSON: as perguntas podem variar por tipo de atendimento.</summary>
    public string Respostas { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    /// <summary>Quando o paciente enviou ao médico; nulo no rascunho.</summary>
    public DateTimeOffset? RespondidaEm { get; private set; }

    public DateTimeOffset AtualizadaEm { get; private set; }

    /// <summary>Quando o médico copiou para a evolução (a última vez).</summary>
    public DateTimeOffset? CopiadaParaAEvolucaoEm { get; private set; }

    public bool Enviada => RespondidaEm is not null;

    public static JanelaDaPreConsulta Janela(DateOnly data, TimeOnly inicio, DateTime agoraNaClinica) =>
        agoraNaClinica >= data.ToDateTime(inicio) ? JanelaDaPreConsulta.Encerrada
        : DateOnly.FromDateTime(agoraNaClinica) < data.AddDays(-DiasAntes) ? JanelaDaPreConsulta.Cedo
        : JanelaDaPreConsulta.Aberta;

    public static PreConsulta Iniciar(Guid agendamentoId, Guid pacienteId, DateTimeOffset agora)
    {
        if (agendamentoId == Guid.Empty) throw new RegraVioladaException("Escolha a consulta.", "consulta");
        if (pacienteId == Guid.Empty) throw new RegraVioladaException("Escolha o paciente.", "paciente");
        return new PreConsulta { Id = Guid.NewGuid(), AgendamentoId = agendamentoId, PacienteId = pacienteId, CriadaEm = agora, AtualizadaEm = agora };
    }

    public IReadOnlyList<RespostaDaPreConsulta> Lidas() => Ler(Respostas);

    public RespostaDaPreConsulta? De(string chave) => Lidas().FirstOrDefault(r => string.Equals(r.Chave, chave, StringComparison.Ordinal));

    /// <summary>
    /// Grava (ou troca) a resposta de uma pergunta; em branco, apaga (a pergunta foi pulada). O texto livre tem limite, a opção tem
    /// de ser uma das da pergunta, e o "qual" só fica com o "sim".
    /// </summary>
    public void Responder(PerguntaDaPreConsulta pergunta, string? valor, string? complemento, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(pergunta);
        var texto = Limpo(valor);
        var qual = Limpo(complemento);
        var respostas = Lidas().Where(r => !string.Equals(r.Chave, pergunta.Chave, StringComparison.Ordinal)).ToList();
        if (texto is not null)
        {
            if (pergunta.Tipo == TipoDePergunta.Texto)
            {
                if (texto.Length > pergunta.Maximo) throw new RegraVioladaException($"Escreva em até {pergunta.Maximo} letras. O médico lê o resto na consulta.", pergunta.Chave);
                qual = null;
            }
            else
            {
                texto = pergunta.Opcoes.FirstOrDefault(o => string.Equals(o, texto, StringComparison.OrdinalIgnoreCase))
                    ?? throw new RegraVioladaException("Escolha uma das opções.", pergunta.Chave);
                if (pergunta.Tipo != TipoDePergunta.SimComQual || texto != PerguntasDaPreConsulta.Sim) qual = null;
                if (qual is { Length: var n } && n > pergunta.Maximo) throw new RegraVioladaException($"Escreva em até {pergunta.Maximo} letras.", pergunta.Chave);
            }

            respostas.Add(new RespostaDaPreConsulta(pergunta.Chave, texto, qual));
        }

        var json = JsonSerializer.Serialize(respostas, Json);
        if (json.Length > RespostasMaximo) throw new RegraVioladaException("As respostas ficaram longas demais. Encurte o texto.", pergunta.Chave);
        Respostas = json;
        AtualizadaEm = agora;
    }

    /// <summary>O paciente conferiu o resumo e enviou. Enviar de novo não muda a data da primeira vez.</summary>
    public void Enviar(DateTimeOffset agora)
    {
        if (Lidas().Count == 0) throw new RegraVioladaException("Responda pelo menos uma pergunta antes de enviar.", "respostas");
        RespondidaEm ??= agora;
        AtualizadaEm = agora;
    }

    public void MarcarCopiada(DateTimeOffset agora) => CopiadaParaAEvolucaoEm = agora;

    /// <summary>A alergia que o paciente informou ("sim: qual"); nula quando disse que não, não respondeu ou não disse qual.</summary>
    public string? AlergiaInformada() =>
        De(PerguntasDaPreConsulta.Alergia) is { Valor: PerguntasDaPreConsulta.Sim, Complemento: { Length: > 0 } qual } ? qual : null;

    /// <summary>
    /// O parágrafo que o médico copia para a evolução, na ordem das perguntas, só com o que foi respondido. Começa sempre por
    /// <see cref="Abertura"/>; o médico edita e assina como sempre.
    /// </summary>
    public string ParagrafoParaAEvolucao(IReadOnlyList<PerguntaDaPreConsulta> perguntas)
    {
        ArgumentNullException.ThrowIfNull(perguntas);
        var lidas = Lidas();
        var partes = new List<string>();
        foreach (var p in perguntas)
        {
            if (lidas.FirstOrDefault(r => string.Equals(r.Chave, p.Chave, StringComparison.Ordinal)) is not { } r) continue;
            var valor = r.Complemento is { Length: > 0 } qual ? $"{r.Valor.ToLowerInvariant()} ({SemPontoFinal(qual)})"
                : p.Tipo == TipoDePergunta.Texto ? SemPontoFinal(r.Valor) : r.Valor.ToLowerInvariant();
            partes.Add($"{p.NoResumo.ToLowerInvariant()}: {valor}");
        }

        return partes.Count == 0 ? Abertura : $"{Abertura} {string.Join("; ", partes)}.";
    }

    private static string SemPontoFinal(string texto) => texto.Trim().TrimEnd('.', ';', ' ');

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : string.Join(' ', texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static List<RespostaDaPreConsulta> Ler(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<RespostaDaPreConsulta>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
