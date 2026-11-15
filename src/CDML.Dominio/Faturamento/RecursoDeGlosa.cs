using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Faturamento;

/// <summary>Em que passo o recurso está. O sistema não envia nada ao convênio: a pessoa recorre no portal e registra aqui.</summary>
public enum EtapaDoRecurso
{
    /// <summary>Justificativa escrita; ainda não foi ao portal do convênio.</summary>
    EmPreparo = 1,

    /// <summary>A pessoa registrou que recorreu no portal (data e protocolo); aguarda o convênio.</summary>
    Enviado = 2,

    /// <summary>O convênio respondeu (acatado, em parte ou negado).</summary>
    Respondido = 3
}

public enum ResultadoDoRecurso
{
    Acatado = 1,
    AcatadoEmParte = 2,
    Negado = 3
}

/// <summary>
/// O recurso de uma glosa (um por guia), em três passos: preparo (justificativa), envio (a data e o protocolo que o portal do
/// convênio deu, copiados pela pessoa) e resposta (resultado e valor recuperado). Cada passo guarda quem fez e quando; nada se
/// apaga. As regras estão em docs/decisoes/glosa-e-recurso.md.
/// </summary>
public sealed class RecursoDeGlosa
{
    public const int MaximoDaJustificativa = 500;
    public const int MaximoDoProtocolo = 40;

    private RecursoDeGlosa()
    {
        Justificativa = string.Empty;
        PreparadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid GuiaId { get; private set; }

    public EtapaDoRecurso Etapa { get; private set; }

    /// <summary>Até 500 caracteres: o que a pessoa vai colar no portal do convênio.</summary>
    public string Justificativa { get; private set; }

    /// <summary>A glosa em aberto quando o recurso foi preparado (o que se disputa).</summary>
    public decimal ValorRecorrido { get; private set; }

    public DateTimeOffset PreparadoEm { get; private set; }

    public string PreparadoPorNome { get; private set; }

    /// <summary>O dia em que a pessoa recorreu no portal do convênio.</summary>
    public DateOnly? EnviadoEm { get; private set; }

    /// <summary>O protocolo que o portal do convênio deu (texto copiado; o sistema não fala com o convênio).</summary>
    public string? Protocolo { get; private set; }

    public DateTimeOffset? EnvioRegistradoEm { get; private set; }

    public string? EnvioRegistradoPorNome { get; private set; }

    public DateOnly? RespondidoEm { get; private set; }

    public ResultadoDoRecurso? Resultado { get; private set; }

    public decimal? ValorRecuperado { get; private set; }

    public DateTimeOffset? RespostaRegistradaEm { get; private set; }

    public string? RespostaRegistradaPorNome { get; private set; }

    /// <summary>Prepara o recurso de uma guia em recurso (justificativa obrigatória, até 500 caracteres).</summary>
    public static RecursoDeGlosa Preparar(Guia guia, string justificativa, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(guia);
        ArgumentNullException.ThrowIfNull(autor);
        if (guia.Situacao is not (SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso) || guia.GlosaEmAberto <= 0)
        {
            throw new RegraVioladaException($"A guia {guia.Numero} não tem glosa em recurso.", "situacao");
        }

        var r = new RecursoDeGlosa
        {
            Id = Guid.NewGuid(),
            GuiaId = guia.Id,
            Etapa = EtapaDoRecurso.EmPreparo,
            ValorRecorrido = guia.GlosaEmAberto,
        };
        r.Justificar(justificativa, autor, agora);
        return r;
    }

    /// <summary>Reescreve a justificativa enquanto o recurso está em preparo (depois de enviado, o que foi ao portal fica como está).</summary>
    public void ReescreverJustificativa(string justificativa, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Etapa != EtapaDoRecurso.EmPreparo)
        {
            throw new RegraVioladaException("O recurso já foi enviado ao convênio: a justificativa fica como foi.", "etapa");
        }

        Justificar(justificativa, autor, agora);
    }

    /// <summary>Registra que a pessoa recorreu no portal: a data (não futura, não antes do retorno) e o protocolo.</summary>
    public void RegistrarEnvio(DateOnly data, string protocolo, DateOnly? retornoEm, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Etapa != EtapaDoRecurso.EmPreparo)
        {
            throw new RegraVioladaException("O envio deste recurso já foi registrado.", "etapa");
        }

        if (data > hoje)
        {
            throw new RegraVioladaException("A data do envio não pode ser futura.", "data");
        }

        if (retornoEm is { } retorno && data < retorno)
        {
            throw new RegraVioladaException($"A data do envio não pode ser antes do retorno da glosa ({retorno:dd/MM/yyyy}).", "data");
        }

        var p = (protocolo ?? string.Empty).Trim();
        if (p.Length == 0)
        {
            throw new RegraVioladaException("Informe o protocolo que o portal do convênio deu ao recurso.", "protocolo");
        }

        if (p.Length > MaximoDoProtocolo)
        {
            throw new RegraVioladaException($"O protocolo passa de {MaximoDoProtocolo} caracteres: confira.", "protocolo");
        }

        EnviadoEm = data;
        Protocolo = p;
        EnvioRegistradoEm = agora;
        EnvioRegistradoPorNome = autor.Nome;
        Etapa = EtapaDoRecurso.Enviado;
    }

    /// <summary>
    /// Registra a resposta do convênio. Acatado: recupera a glosa em aberto inteira (valor nulo = ela toda). Em parte: entre
    /// zero e a glosa, exclusive. Negado: nada recuperado. A guia recebe a resposta no mesmo passo (<see cref="Guia"/> soma o
    /// recuperado no pago e, acatado inteiro, fica paga).
    /// </summary>
    public void RegistrarResposta(Guia guia, DateOnly data, ResultadoDoRecurso resultado, decimal? valorRecuperado, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(guia);
        ArgumentNullException.ThrowIfNull(autor);
        if (guia.Id != GuiaId)
        {
            throw new RegraVioladaException("Este recurso é de outra guia.", "guia");
        }

        if (Etapa != EtapaDoRecurso.Enviado)
        {
            throw new RegraVioladaException(Etapa == EtapaDoRecurso.EmPreparo
                ? "Registre o envio do recurso (data e protocolo) antes da resposta do convênio."
                : "A resposta deste recurso já foi registrada.", "etapa");
        }

        if (data > hoje)
        {
            throw new RegraVioladaException("A data da resposta não pode ser futura.", "data");
        }

        if (data < EnviadoEm)
        {
            throw new RegraVioladaException($"A data da resposta não pode ser antes do envio ({EnviadoEm:dd/MM/yyyy}).", "data");
        }

        if (!Enum.IsDefined(resultado))
        {
            throw new RegraVioladaException("Escolha a resposta do convênio.", "resultado");
        }

        var emAberto = guia.GlosaEmAberto;
        var recuperado = resultado switch
        {
            ResultadoDoRecurso.Acatado => valorRecuperado ?? emAberto,
            ResultadoDoRecurso.Negado => valorRecuperado ?? 0m,
            _ => valorRecuperado ?? throw new RegraVioladaException("Informe quanto o convênio aceitou pagar.", "valorRecuperado"),
        };

        if (recuperado < 0 || !Dinheiro.TemDuasCasas(recuperado))
        {
            throw new RegraVioladaException("Informe o valor recuperado (zero ou mais, duas casas).", "valorRecuperado");
        }

        switch (resultado)
        {
            case ResultadoDoRecurso.Acatado when recuperado != emAberto:
                throw new RegraVioladaException($"Acatado é a glosa inteira ({Dinheiro.Formatar(emAberto)}). Se o convênio pagou menos, escolha \"acatado em parte\".", "valorRecuperado");
            case ResultadoDoRecurso.AcatadoEmParte when recuperado <= 0 || recuperado >= emAberto:
                throw new RegraVioladaException($"Em parte é mais que zero e menos que a glosa ({Dinheiro.Formatar(emAberto)}).", "valorRecuperado");
            case ResultadoDoRecurso.Negado when recuperado != 0:
                throw new RegraVioladaException("Negado não recupera nada. Se o convênio pagou uma parte, escolha \"acatado em parte\".", "valorRecuperado");
        }

        guia.AplicarRespostaDoRecurso(recuperado);
        RespondidoEm = data;
        Resultado = resultado;
        ValorRecuperado = recuperado;
        RespostaRegistradaEm = agora;
        RespostaRegistradaPorNome = autor.Nome;
        Etapa = EtapaDoRecurso.Respondido;
    }

    /// <summary>
    /// A perda da glosa com recurso: recurso enviado e sem resposta segura a perda (o convênio ainda pode pagar); em preparo ou
    /// respondido, a gestora decide.
    /// </summary>
    public static void ConferirPerda(RecursoDeGlosa? recurso)
    {
        if (recurso?.Etapa == EtapaDoRecurso.Enviado)
        {
            throw new RegraVioladaException("O recurso foi enviado ao convênio e ainda não teve resposta: registre a resposta antes de dar a glosa como perda.", "situacao");
        }
    }

    public static string EmTexto(ResultadoDoRecurso resultado) => resultado switch
    {
        ResultadoDoRecurso.Acatado => "acatado",
        ResultadoDoRecurso.AcatadoEmParte => "acatado em parte",
        _ => "negado",
    };

    private void Justificar(string justificativa, Autor autor, DateTimeOffset agora)
    {
        var j = (justificativa ?? string.Empty).Trim();
        if (j.Length == 0)
        {
            throw new RegraVioladaException("Escreva a justificativa do recurso (o que vai no portal do convênio).", "justificativa");
        }

        if (j.Length > MaximoDaJustificativa)
        {
            throw new RegraVioladaException($"A justificativa passa de {MaximoDaJustificativa} caracteres ({j.Length}): resuma.", "justificativa");
        }

        Justificativa = j;
        PreparadoEm = agora;
        PreparadoPorNome = autor.Nome;
    }
}

/// <summary>
/// A glosa no recebível do convênio, num lugar só (docs/decisoes/glosa-e-recurso.md):
/// <list type="bullet">
/// <item>No retorno com glosa, o título da guia é abatido da glosa, até o saldo em aberto dele (o já recebido não se abate).
/// Título cancelado não é abatido (já não há o que receber nele).</item>
/// <item>No recurso, o recuperado volta ao título, até o que foi abatido e ainda não voltou. Título cancelado depois do abatimento
/// não recebe a devolução.</item>
/// <item>Sem arredondamento: a glosa é a diferença exata de dois valores de duas casas; o recuperado é digitado com duas casas.</item>
/// </list>
/// Quem chama decide o mês em que o ajuste conta (fechamento do mês mora na aplicação) e grava tudo no mesmo salvamento.
/// </summary>
public static class GlosaNoTitulo
{
    public const string OrigemDaGlosa = "glosa";
    public const string OrigemDoRecurso = "recurso";

    /// <summary>Quanto da glosa a abater do título agora (pode ser zero).</summary>
    public static decimal AAbater(Guia guia, Titulo? titulo)
    {
        ArgumentNullException.ThrowIfNull(guia);
        return titulo is null ? 0m : Math.Min(guia.ValorGlosado ?? 0m, titulo.AbativelDoValor);
    }

    /// <summary>Abate a glosa do título e guarda na guia quanto abateu. Devolve o ajuste (nulo quando não havia o que abater).</summary>
    public static AjusteDeValorDoTitulo? Abater(Guia guia, Titulo? titulo, DateOnly competencia, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(guia);
        var valor = AAbater(guia, titulo);
        guia.RegistrarAbatimento(valor);
        return valor <= 0 || titulo is null
            ? null
            : titulo.AbaterDoValor(valor, guia.RetornoEm ?? DateOnly.FromDateTime(agora.Date), competencia, OrigemDaGlosa, guia.Id,
                $"Glosa da guia {guia.Numero}: {guia.MotivoDaGlosa}", autor, agora);
    }

    /// <summary>Quanto do recuperado volta ao título agora (pode ser zero).</summary>
    public static decimal ADevolver(Guia guia, Titulo? titulo, decimal recuperado)
    {
        ArgumentNullException.ThrowIfNull(guia);
        return titulo is null || titulo.Cancelado ? 0m : Math.Max(0m, Math.Min(recuperado, guia.AbatidoSemDevolucao));
    }

    /// <summary>Devolve ao título o que o recurso recuperou e guarda na guia. Devolve o ajuste (nulo quando não havia o que devolver).</summary>
    public static AjusteDeValorDoTitulo? Devolver(Guia guia, Titulo? titulo, decimal recuperado, DateOnly data, DateOnly competencia, string protocolo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(guia);
        var valor = ADevolver(guia, titulo, recuperado);
        if (valor <= 0 || titulo is null)
        {
            return null;
        }

        guia.RegistrarDevolucao(valor);
        return titulo.DevolverAoValor(valor, data, competencia, OrigemDoRecurso, guia.Id, $"Recurso acatado da guia {guia.Numero} (protocolo {protocolo})", autor, agora);
    }
}
