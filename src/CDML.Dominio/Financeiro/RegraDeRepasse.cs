using System.Globalization;
using CDML.Dominio.Faturamento;

namespace CDML.Dominio.Financeiro;

/// <summary>Como a regra calcula: uma parte do valor, ou um valor combinado por item ou por atendimento.</summary>
public enum TipoDeRepasse
{
    Percentual = 1,

    /// <summary>Valor fixo por item: na guia, cada procedimento (vezes a quantidade); no particular, a consulta e cada procedimento.</summary>
    ValorFixo = 2,

    /// <summary>
    /// v121 (dono): valor fixo uma vez por atendimento particular, quantos itens ele tiver. Só do balcão: a guia não usa
    /// (docs/decisoes/financeiro-repasses.md, item 8).
    /// </summary>
    ValorFixoPorAtendimento = 3
}

/// <summary>Sobre o que a regra incide e, por isso, QUANDO o repasse passa a ser devido.</summary>
public enum BaseDoRepasse
{
    /// <summary>O valor da guia baixada no portal: devido assim que a guia vira recebível.</summary>
    Faturado = 1,

    /// <summary>O que o convênio pagou: devido só depois do retorno da operadora.</summary>
    Recebido = 2
}

/// <summary>De onde vem a produção que a regra alcança: tudo, só o particular (balcão) ou só o convênio (guias).</summary>
public enum OrigemDaRegra
{
    Todas = 0,
    Particular = 1,
    Convenio = 2
}

/// <summary>
/// Sobre que valor do particular a regra incide. O padrão é o LÍQUIDO: o que o paciente pagou, depois do desconto — o
/// profissional não ganha sobre dinheiro que não entrou. O bruto (o valor cobrado, antes do desconto) é escolha da gestora.
/// </summary>
public enum CalculoDoParticular
{
    Liquido = 1,
    Bruto = 2
}

/// <summary>Os dados de uma regra nova, como a gestora informa.</summary>
/// <param name="ProfissionalId">O profissional da clínica (cadastro de profissionais).</param>
/// <param name="ConvenioId">Nulo = vale para todos os convênios.</param>
/// <param name="CodigoDoProcedimento">Nulo = vale para todos os procedimentos.</param>
/// <param name="Valor">O percentual (até 100, duas casas) ou o valor fixo em reais.</param>
public sealed record DadosDaRegraDeRepasse(
    Guid ProfissionalId,
    Guid? ConvenioId,
    string? CodigoDoProcedimento,
    string? DescricaoDoProcedimento,
    TipoDeRepasse Tipo,
    decimal Valor,
    BaseDoRepasse Base,
    DateOnly VigenteDe,
    OrigemDaRegra Origem = OrigemDaRegra.Todas,
    Recepcao.TipoDeAgendamento? TipoDoAtendimento = null,
    CalculoDoParticular CalculoDoParticular = CalculoDoParticular.Liquido,
    Guid? TipoDeAtendimentoId = null);

/// <summary>
/// Regra de repasse de um profissional: quanto ele recebe pelos atendimentos, em percentual ou valor
/// fixo, sobre o faturado ou sobre o recebido, com vigência. Pode valer para tudo o que ele atende ou
/// só para um convênio, um procedimento, ou os dois. Regra não se apaga nem se altera: encerra-se com
/// data e cadastra-se a nova; o que já foi fechado guarda o valor calculado na época.
/// </summary>
public sealed class RegraDeRepasse
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private RegraDeRepasse()
    {
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public Guid? ConvenioId { get; private set; }

    /// <summary>"Juntar convênios" (v95): o que era do convênio que sai passa ao que fica. Verdadeiro se mudou.</summary>
    public bool JuntarConvenio(Guid sai, Guid fica)
    {
        if (ConvenioId != sai) return false;
        ConvenioId = fica;
        return true;
    }

    /// <summary>Só os dígitos do código (TUSS), como na guia; nulo = todos os procedimentos.</summary>
    public string? CodigoDoProcedimento { get; private set; }

    /// <summary>A descrição do procedimento na hora do cadastro, para a lista de regras se explicar.</summary>
    public string? DescricaoDoProcedimento { get; private set; }

    public TipoDeRepasse Tipo { get; private set; }

    /// <summary>O percentual (Tipo = Percentual), o valor em reais por item (ValorFixo) ou por atendimento (ValorFixoPorAtendimento).</summary>
    public decimal Valor { get; private set; }

    public BaseDoRepasse Base { get; private set; }

    /// <summary>Particular, convênio ou os dois. Regra antiga (só existia convênio) fica como Convênio.</summary>
    public OrigemDaRegra Origem { get; private set; }

    /// <summary>Só no particular: o tipo do atendimento (consulta, retorno, exame); nulo = todos.</summary>
    public Recepcao.TipoDeAgendamento? TipoDoAtendimento { get; private set; }

    /// <summary>
    /// Só no particular (rodada v86): um tipo de atendimento do cadastro da clínica (<c>TipoDeAtendimentoDaAgenda</c>: "Sessão de
    /// psicologia", "Ultrassom"…); nulo = todos. O nome fica em <see cref="DescricaoDoProcedimento"/>, para a lista se explicar.
    /// </summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    /// <summary>Só no particular: líquido (padrão, depois do desconto) ou bruto (o cobrado).</summary>
    public CalculoDoParticular CalculoDoParticular { get; private set; } = CalculoDoParticular.Liquido;

    public DateOnly VigenteDe { get; private set; }

    /// <summary>Último dia de validade; nulo enquanto vale.</summary>
    public DateOnly? VigenteAte { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public Guid? CriadaPorId { get; private set; }

    public string CriadaPorNome { get; private set; }

    public DateTimeOffset? EncerradaEm { get; private set; }

    public string? EncerradaPorNome { get; private set; }

    /// <summary>
    /// Quanto mais específica, maior: procedimento (16) > tipo de atendimento do cadastro (8) > natureza do atendimento (4) >
    /// convênio (2) > origem (1) > geral (0), somados. Assim "consulta · Convênio Alfa" vence "Convênio Alfa", que vence "todo o
    /// convênio", que vence a geral; e "Sessão de psicologia" vence "Consulta". A ordem entre as regras antigas não muda.
    /// </summary>
    public int Especificidade => (CodigoDoProcedimento is null ? 0 : 16) + (TipoDeAtendimentoId is null ? 0 : 8) + (TipoDoAtendimento is null ? 0 : 4)
        + (ConvenioId is null ? 0 : 2) + (Origem == OrigemDaRegra.Todas ? 0 : 1);

    /// <summary>v121: a regra não fala de procedimento, tipo de atendimento nem natureza: vale para tudo do profissional (ou do convênio).</summary>
    public bool EhGeral => CodigoDoProcedimento is null && TipoDeAtendimentoId is null && TipoDoAtendimento is null;

    public static RegraDeRepasse Criar(DadosDaRegraDeRepasse dados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        if (dados.ProfissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        if (!Enum.IsDefined(dados.Tipo))
        {
            throw new RegraVioladaException("Escolha se o repasse é em percentual ou em valor fixo.", "tipo");
        }

        if (!Enum.IsDefined(dados.Base))
        {
            throw new RegraVioladaException("Escolha se o repasse é sobre o faturado ou sobre o recebido.", "base");
        }

        if (dados.Valor <= 0 || !Dinheiro.TemDuasCasas(dados.Valor))
        {
            throw new RegraVioladaException(dados.Tipo switch
            {
                TipoDeRepasse.Percentual => "Informe o percentual (maior que zero, até duas casas).",
                TipoDeRepasse.ValorFixoPorAtendimento => "Informe o valor por atendimento (maior que zero, duas casas).",
                _ => "Informe o valor por item (maior que zero, duas casas).",
            }, "valor");
        }

        if (dados.Tipo == TipoDeRepasse.ValorFixoPorAtendimento && (dados.ConvenioId is not null || dados.Origem != OrigemDaRegra.Particular))
        {
            throw new RegraVioladaException("O valor por atendimento só vale para o particular: no convênio, use % ou R$ por item.", "tipo");
        }

        if (dados.Tipo == TipoDeRepasse.Percentual && dados.Valor > 100m)
        {
            throw new RegraVioladaException("O percentual de repasse vai até 100%.", "valor");
        }

        if (!Enum.IsDefined(dados.Origem) || !Enum.IsDefined(dados.CalculoDoParticular))
        {
            throw new RegraVioladaException("Escolha se a regra vale para o particular, o convênio ou os dois.", "origem");
        }

        if (dados.ConvenioId is not null && dados.Origem == OrigemDaRegra.Particular)
        {
            throw new RegraVioladaException("Regra do particular não tem convênio: tire o convênio ou escolha \"Convênio\".", "convenio");
        }

        if (dados.TipoDoAtendimento is not null && dados.Origem != OrigemDaRegra.Particular && dados.ConvenioId is null)
        {
            throw new RegraVioladaException("O tipo do atendimento (consulta, retorno, exame) só vale para regra do particular.", "tipo");
        }

        if (dados.TipoDeAtendimentoId is not null && dados.Origem != OrigemDaRegra.Particular && dados.ConvenioId is null)
        {
            throw new RegraVioladaException("O tipo de atendimento da agenda só vale para regra do particular.", "procedimento");
        }

        var codigo = Procedimento.LimparCodigo(dados.CodigoDoProcedimento);
        var descricao = string.IsNullOrWhiteSpace(dados.DescricaoDoProcedimento) ? null : dados.DescricaoDoProcedimento.Trim();
        return new RegraDeRepasse
        {
            Id = Guid.NewGuid(),
            ProfissionalId = dados.ProfissionalId,
            ConvenioId = dados.ConvenioId,
            CodigoDoProcedimento = codigo.Length == 0 ? null : codigo,
            DescricaoDoProcedimento = codigo.Length == 0 && dados.TipoDeAtendimentoId is null ? null : (descricao is { Length: > 150 } ? descricao[..150] : descricao),
            TipoDeAtendimentoId = dados.TipoDeAtendimentoId,
            Tipo = dados.Tipo,
            Valor = dados.Valor,
            Base = dados.Base,
            Origem = dados.ConvenioId is not null ? OrigemDaRegra.Convenio : dados.Origem,
            TipoDoAtendimento = dados.TipoDoAtendimento,
            CalculoDoParticular = dados.CalculoDoParticular,
            VigenteDe = dados.VigenteDe,
            CriadaEm = agora,
            CriadaPorId = autor.Id,
            CriadaPorNome = autor.Nome,
        };
    }

    public bool VigenteEm(DateOnly data) => data >= VigenteDe && (VigenteAte is null || data <= VigenteAte);

    /// <summary>A regra alcança um procedimento de uma guia deste convênio? (O profissional e a data conferem à parte.)</summary>
    public bool Alcanca(Guid convenioId, string codigoDoProcedimento) =>
        Origem != OrigemDaRegra.Particular
        && Tipo != TipoDeRepasse.ValorFixoPorAtendimento // só do balcão
        && TipoDoAtendimento is null && TipoDeAtendimentoId is null // guia não tem tipo de atendimento: essa regra é só do balcão
        && (ConvenioId is null || ConvenioId == convenioId)
        && (CodigoDoProcedimento is null || CodigoDoProcedimento == Procedimento.LimparCodigo(codigoDoProcedimento));

    /// <summary>
    /// A regra alcança um item do particular (consulta, procedimento ou sessão de pacote) deste tipo, código e tipo de atendimento do
    /// cadastro? v114: a regra cadastrada para um convênio sem ANS (a assistência, o cartão) vale para o atendimento que foi pela
    /// tabela dele (<paramref name="tabelaDoConvenioId"/>): esse atendimento é particular no dinheiro, e a regra era aceita e nunca
    /// se aplicava. A regra de outro convênio continua de fora.
    /// </summary>
    public bool AlcancaParticular(Recepcao.TipoDeAgendamento? tipo, string? codigoDoProcedimento, Guid? tipoDeAtendimentoId = null, Guid? tabelaDoConvenioId = null) =>
        (ConvenioId is null ? Origem != OrigemDaRegra.Convenio : ConvenioId == tabelaDoConvenioId)
        && (TipoDoAtendimento is null || TipoDoAtendimento == tipo)
        && (TipoDeAtendimentoId is null || TipoDeAtendimentoId == tipoDeAtendimentoId)
        && (CodigoDoProcedimento is null || CodigoDoProcedimento == Procedimento.LimparCodigo(codigoDoProcedimento));

    /// <summary>O mesmo profissional, o mesmo convênio (ou nenhum), o mesmo procedimento (ou nenhum), a mesma origem e o mesmo tipo.</summary>
    public bool TemOMesmoAlcance(Guid profissionalId, Guid? convenioId, string? codigoDoProcedimento, OrigemDaRegra origem = OrigemDaRegra.Todas, Recepcao.TipoDeAgendamento? tipo = null,
        Guid? tipoDeAtendimentoId = null)
    {
        var codigo = Procedimento.LimparCodigo(codigoDoProcedimento);
        var origemEfetiva = convenioId is not null ? OrigemDaRegra.Convenio : origem;
        return ProfissionalId == profissionalId && ConvenioId == convenioId && CodigoDoProcedimento == (codigo.Length == 0 ? null : codigo)
            && Origem == origemEfetiva && TipoDoAtendimento == tipo && TipoDeAtendimentoId == tipoDeAtendimentoId;
    }

    /// <summary>Esta regra ainda vale em algum dia a partir de <paramref name="inicio"/>? (Duas regras do mesmo alcance não valem no mesmo dia.)</summary>
    public bool ValeApartirDe(DateOnly inicio) => VigenteAte is null || VigenteAte >= inicio;

    /// <summary>
    /// Encerra a regra: <paramref name="ultimoDia"/> é o último dia em que ela vale. A véspera do início
    /// é aceita e quer dizer "nunca chegou a valer" (regra cadastrada por engano).
    /// </summary>
    public void Encerrar(DateOnly ultimoDia, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (VigenteAte is not null)
        {
            throw new RegraVioladaException($"Esta regra já foi encerrada em {VigenteAte:dd/MM/yyyy}.", "vigenteAte");
        }

        if (ultimoDia < VigenteDe.AddDays(-1))
        {
            throw new RegraVioladaException($"A regra vale desde {VigenteDe:dd/MM/yyyy}: o último dia vem depois disso (ou a véspera, se ela nunca devia ter valido).", "vigenteAte");
        }

        VigenteAte = ultimoDia;
        EncerradaEm = agora;
        EncerradaPorNome = autor.Nome;
    }

    /// <summary>
    /// O repasse de um procedimento da guia. Percentual: a parte da base, com arredondamento comercial
    /// (docs/decisoes/financeiro-arredondamento.md). Valor fixo: o valor vezes a quantidade; sobre o
    /// recebido, só é devido se o procedimento recebeu alguma coisa.
    /// </summary>
    public decimal Calcular(decimal valorBase, int quantidade) => Tipo switch
    {
        TipoDeRepasse.Percentual => Dinheiro.Arredondar(valorBase * Valor / 100m),
        _ => Base == BaseDoRepasse.Recebido && valorBase <= 0 ? 0m : Dinheiro.Arredondar(Valor * quantidade),
    };

    /// <summary>"60%", "R$ 50,00 por procedimento" (o da guia) ou "R$ 80,00 por atendimento".</summary>
    public static string ValorEmTexto(TipoDeRepasse tipo, decimal valor) => tipo switch
    {
        TipoDeRepasse.Percentual => valor.ToString("0.##", PtBr) + "%",
        TipoDeRepasse.ValorFixoPorAtendimento => Dinheiro.Formatar(valor) + " por atendimento",
        _ => Dinheiro.Formatar(valor) + " por procedimento",
    };

    /// <summary>
    /// A regra em frase, dizendo sempre de onde vem a produção: "60% do faturado nos convênios", "50% do líquido do particular",
    /// "60% do faturado nos convênios e do líquido no particular".
    /// </summary>
    public string EmFrase() => (ConvenioId is not null ? OrigemDaRegra.Convenio : Origem) switch
    {
        // v120: convênio com tipo de atendimento só existe no balcão (cartão ou assistência sem guia).
        OrigemDaRegra.Convenio when ConvenioId is not null && (TipoDoAtendimento is not null || TipoDeAtendimentoId is not null) => EmFraseNaTabelaDoConvenio(),
        OrigemDaRegra.Particular => EmFraseNoParticular(),
        OrigemDaRegra.Convenio => $"{EmFraseNoConvenio()} nos convênios",
        _ => Tipo == TipoDeRepasse.Percentual
            ? $"{EmFraseNoConvenio()} nos convênios e do {(CalculoDoParticular == CalculoDoParticular.Bruto ? "bruto" : "líquido")} no particular"
            : $"{EmFraseNoConvenio()} nos convênios e por item no particular (consulta e cada procedimento)",
    };

    private string EmFraseNoConvenio() => Tipo == TipoDeRepasse.Percentual
        ? $"{ValorEmTexto(Tipo, Valor)} do {(Base == BaseDoRepasse.Faturado ? "faturado" : "recebido")}"
        : $"{ValorEmTexto(Tipo, Valor)} {(Base == BaseDoRepasse.Faturado ? "faturado" : "recebido")}";

    /// <summary>
    /// "50% do líquido do particular", "R$ 40,00 por item (consulta e cada procedimento)" ou "R$ 80,00 por atendimento particular".
    /// v121: o valor por item dizia "por atendimento" e pagava por item; a frase agora diz o que o cálculo faz.
    /// </summary>
    public string EmFraseNoParticular() => Tipo switch
    {
        TipoDeRepasse.Percentual => $"{ValorEmTexto(Tipo, Valor)} do {(CalculoDoParticular == CalculoDoParticular.Bruto ? "bruto" : "líquido")} do particular",
        TipoDeRepasse.ValorFixoPorAtendimento => $"{Dinheiro.Formatar(Valor)} por atendimento particular",
        _ => $"{Dinheiro.Formatar(Valor)} por item (consulta e cada procedimento)",
    };

    /// <summary>
    /// v114: a regra do convênio sem ANS aplicada ao atendimento que foi pela tabela dele (particular no dinheiro): a linha do
    /// repasse diz que é a regra do convênio, não a do particular. "30% do líquido pela regra do convênio".
    /// </summary>
    public string EmFraseNaTabelaDoConvenio() => Tipo == TipoDeRepasse.Percentual
        ? $"{ValorEmTexto(Tipo, Valor)} do {(CalculoDoParticular == CalculoDoParticular.Bruto ? "bruto" : "líquido")} pela regra do convênio"
        : $"{Dinheiro.Formatar(Valor)} por item pela regra do convênio";
}


/// <summary>Por que uma guia ficou de fora do repasse. Nunca um palpite: sem regra ou sem dinheiro, não entra.</summary>
public enum MotivoDeFicarDeFora
{
    /// <summary>Algum procedimento da guia não tem regra vigente na data do atendimento.</summary>
    SemRegra = 1,

    /// <summary>A regra é sobre o recebido e o convênio ainda não pagou até o fim da competência.</summary>
    AguardandoPagamento = 2,

    /// <summary>A regra é sobre o recebido e a guia foi glosada: entra quando o recurso terminar.</summary>
    EmRecursoDeGlosa = 3
}

/// <summary>Uma linha do repasse: um procedimento de uma guia, a base, a regra aplicada e o valor.</summary>
public sealed record LinhaDeRepasse(
    Guid GuiaId,
    long NumeroDaGuia,
    int ItemDaGuiaId,
    string CodigoDoProcedimento,
    string DescricaoDoProcedimento,
    int Quantidade,
    Guid ConvenioId,
    DateOnly DataDoAtendimento,
    BaseDoRepasse Base,
    decimal ValorBase,
    Guid RegraId,
    TipoDeRepasse TipoDaRegra,
    decimal ValorDaRegra,
    decimal Valor);

/// <summary>Uma guia que não entrou, com o motivo e o valor dela (o da baixa no portal).</summary>
public sealed record GuiaForaDoRepasse(Guid GuiaId, long NumeroDaGuia, Guid ConvenioId, DateOnly DataDoAtendimento, decimal ValorDaGuia, MotivoDeFicarDeFora Motivo, string? ProcedimentoSemRegra);

/// <summary>O repasse calculado de um profissional: o que entra, linha a linha, e o que ficou de fora.</summary>
public sealed record CalculoDeRepasse(IReadOnlyList<LinhaDeRepasse> Linhas, IReadOnlyList<GuiaForaDoRepasse> DeFora)
{
    /// <summary>As linhas fora das guias: particular, sessões de pacote, abatimentos (estorno, glosa) e ajustes.</summary>
    public IReadOnlyList<LinhaDaProducao> Producao { get; init; } = [];

    /// <summary>Os atendimentos particulares que ficaram de fora, com o motivo.</summary>
    public IReadOnlyList<ParticularForaDoRepasse> ParticularDeFora { get; init; } = [];

    public decimal TotalDoConvenio => Linhas.Sum(l => l.Valor);

    public decimal TotalDoParticular => Producao.Where(l => l.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote).Sum(l => l.Valor);

    public decimal TotalDeAbatimentosEAjustes => Producao.Where(l => l.Origem is not (OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote)).Sum(l => l.Valor);

    public decimal Total => TotalDoConvenio + Producao.Sum(l => l.Valor);
}

/// <summary>
/// O cálculo do repasse sobre as guias de convênio, num lugar só (ver docs/decisoes/financeiro-repasses.md):
/// <list type="bullet">
/// <item>Cada procedimento da guia usa a regra vigente na DATA DO ATENDIMENTO e a mais específica:
/// procedimento e convênio > só procedimento > só convênio > geral do profissional.</item>
/// <item>A guia entra inteira ou fica de fora: um procedimento sem regra, ou à espera do pagamento,
/// segura a guia toda. Assim uma guia nunca aparece em dois fechamentos.</item>
/// <item>Sobre o faturado: a base é o valor do procedimento na guia baixada. Sobre o recebido: a base é
/// o que o convênio pagou; em pagamento menor que o da guia, o pago é repartido entre os procedimentos
/// na proporção do valor de cada um (centavo para baixo, sobra no primeiro, como nas parcelas).</item>
/// </list>
/// </summary>
public static class MotorDeRepasse
{
    /// <summary>A guia já virou recebível (foi baixada no portal)? Antes disso não há o que repassar.</summary>
    public static bool JaFaturada(SituacaoDaGuia situacao) =>
        situacao is SituacaoDaGuia.Baixada or SituacaoDaGuia.Paga or SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso or SituacaoDaGuia.Perda;

    /// <summary>A regra vigente na data e a mais específica para o procedimento; nula quando não há regra.</summary>
    public static RegraDeRepasse? EscolherRegra(IEnumerable<RegraDeRepasse> regras, Guid profissionalId, Guid convenioId, string codigoDoProcedimento, DateOnly dataDoAtendimento)
    {
        ArgumentNullException.ThrowIfNull(regras);
        return regras
            .Where(r => r.ProfissionalId == profissionalId && r.VigenteEm(dataDoAtendimento) && r.Alcanca(convenioId, codigoDoProcedimento))
            .OrderByDescending(r => r.Especificidade)
            .ThenByDescending(r => r.VigenteDe)
            .ThenByDescending(r => r.CriadaEm)
            .FirstOrDefault();
    }

    /// <summary>
    /// Calcula o repasse do profissional sobre as guias dele até <paramref name="fimDaCompetencia"/>.
    /// Guia não baixada, ou baixada depois dessa data, é ignorada (ainda não é desta competência).
    /// </summary>
    public static CalculoDeRepasse Calcular(Guid profissionalId, IEnumerable<Guia> guias, IReadOnlyCollection<RegraDeRepasse> regras, DateOnly fimDaCompetencia)
    {
        ArgumentNullException.ThrowIfNull(guias);
        ArgumentNullException.ThrowIfNull(regras);
        var linhas = new List<LinhaDeRepasse>();
        var deFora = new List<GuiaForaDoRepasse>();
        foreach (var guia in guias.Where(g => JaFaturada(g.Situacao) && g.BaixadaEm <= fimDaCompetencia).OrderBy(g => g.DataDoAtendimento).ThenBy(g => g.Numero))
        {
            var valorDaGuia = guia.ValorBaixado ?? guia.Valor;
            var escolhidas = guia.Itens.Select(i => (Item: i, Regra: EscolherRegra(regras, profissionalId, guia.ConvenioId, i.CodigoTuss, guia.DataDoAtendimento))).ToList();
            var semRegra = escolhidas.FindIndex(e => e.Regra is null);
            if (semRegra >= 0)
            {
                var item = escolhidas[semRegra].Item;
                deFora.Add(Fora(guia, valorDaGuia, MotivoDeFicarDeFora.SemRegra, string.IsNullOrWhiteSpace(item.Descricao) ? item.CodigoTuss : item.Descricao));
                continue;
            }

            IReadOnlyList<decimal>? recebidoPorItem = null;
            if (escolhidas.Any(e => e.Regra!.Base == BaseDoRepasse.Recebido))
            {
                if (guia.Situacao is SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso)
                {
                    deFora.Add(Fora(guia, valorDaGuia, MotivoDeFicarDeFora.EmRecursoDeGlosa, null));
                    continue;
                }

                if (guia.Situacao == SituacaoDaGuia.Baixada || guia.RetornoEm is null || guia.RetornoEm > fimDaCompetencia)
                {
                    deFora.Add(Fora(guia, valorDaGuia, MotivoDeFicarDeFora.AguardandoPagamento, null));
                    continue;
                }

                recebidoPorItem = RepartirRecebido(guia.ValorPago ?? 0m, guia.Itens.Select(i => i.Valor).ToList());
            }

            for (var i = 0; i < escolhidas.Count; i++)
            {
                var (item, regra) = escolhidas[i];
                var valorBase = regra!.Base == BaseDoRepasse.Faturado ? item.Valor : recebidoPorItem![i];
                linhas.Add(new LinhaDeRepasse(guia.Id, guia.Numero, item.Id, item.CodigoTuss, item.Descricao, item.Quantidade, guia.ConvenioId, guia.DataDoAtendimento,
                    regra.Base, valorBase, regra.Id, regra.Tipo, regra.Valor, regra.Calcular(valorBase, item.Quantidade)));
            }
        }

        return new CalculoDeRepasse(linhas, deFora);
    }

    /// <summary>
    /// Reparte o que o convênio pagou entre os procedimentos da guia, na proporção do valor de cada um:
    /// cada parte arredondada para baixo no centavo, a sobra no primeiro. A soma é sempre o valor pago.
    /// </summary>
    public static IReadOnlyList<decimal> RepartirRecebido(decimal valorPago, IReadOnlyList<decimal> valoresDosItens)
    {
        ArgumentNullException.ThrowIfNull(valoresDosItens);
        if (valoresDosItens.Count == 0)
        {
            return [];
        }

        var total = valoresDosItens.Sum();
        if (total <= 0 || valorPago <= 0)
        {
            return valoresDosItens.Select(_ => 0m).ToArray();
        }

        if (valorPago >= total)
        {
            return valoresDosItens.ToArray();
        }

        var partes = valoresDosItens.Select(v => Math.Floor(valorPago * v / total * 100m) / 100m).ToArray();
        partes[0] += valorPago - partes.Sum();
        return partes;
    }

    private static GuiaForaDoRepasse Fora(Guia guia, decimal valor, MotivoDeFicarDeFora motivo, string? procedimento) =>
        new(guia.Id, guia.Numero, guia.ConvenioId, guia.DataDoAtendimento, valor, motivo, procedimento);
}
