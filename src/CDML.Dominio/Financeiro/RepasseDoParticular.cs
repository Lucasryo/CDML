using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Financeiro;

/// <summary>De onde veio uma linha do repasse que não é procedimento de guia.</summary>
public enum OrigemDaProducao
{
    /// <summary>Atendimento particular finalizado e pago no balcão (consulta ou procedimento do atendimento).</summary>
    Particular = 1,

    /// <summary>Sessão de pacote realizada: o dinheiro entrou na venda do pacote.</summary>
    SessaoDePacote = 2,

    /// <summary>Recebimento do particular estornado depois de o repasse dele ter sido fechado: abate no mês seguinte.</summary>
    EstornoDoParticular = 3,

    /// <summary>Glosa numa guia cujo repasse (sobre o faturado) já tinha sido fechado: abate no mês seguinte.</summary>
    Glosa = 4,

    /// <summary>Ajuste feito pela gestora, com motivo (para mais ou para menos).</summary>
    Ajuste = 5
}

/// <summary>Um item do que o paciente particular pagou: a consulta (o próprio agendamento) ou um procedimento marcado no atendimento.</summary>
/// <param name="Chave">"consulta" ou o id do procedimento no atendimento: com o recebimento, identifica a linha para sempre.</param>
/// <param name="Valor">O valor de tabela do item (quantidade já multiplicada): serve de peso para repartir o que foi pago.</param>
/// <param name="TipoDeAtendimentoId">O tipo de atendimento do cadastro da clínica (o do agendamento), para a regra por tipo (rodada v86).</param>
public sealed record ItemDaProducaoParticular(string Chave, TipoDeAgendamento? Tipo, string? Codigo, string Descricao, int Quantidade, decimal Valor,
    Guid? TipoDeAtendimentoId = null);

/// <summary>Um atendimento particular atendido e pago: o recebimento do balcão, com os itens que ele pagou.</summary>
/// <param name="ValorCobrado">O cobrado, antes do desconto (o bruto).</param>
/// <param name="Complemento">
/// v100: outro recebimento vivo do mesmo atendimento veio antes (a diferença cobrada depois da troca do atendimento). A regra de
/// valor fixo conta uma vez por atendimento, no primeiro recibo, pelo tipo final; a percentual soma o que cada recibo trouxe.
/// </param>
public sealed record ProducaoParticular(
    Guid AgendamentoId,
    Guid RecebimentoId,
    string Recibo,
    string Paciente,
    DateOnly DataDoAtendimento,
    DateOnly DataDoRecebimento,
    decimal ValorCobrado,
    decimal Desconto,
    IReadOnlyList<ItemDaProducaoParticular> Itens,
    bool Complemento = false,
    Guid? TabelaDoConvenioId = null)
{
    /// <summary>O que entrou: o cobrado menos o desconto.</summary>
    public decimal Liquido => ValorCobrado - Desconto;

    /// <summary>v120: os itens deste recibo que já estão em repasse fechado (chave do item → base fechada).</summary>
    public IReadOnlyDictionary<string, decimal> ItensJaRepassados { get; init; } = new Dictionary<string, decimal>();

    /// <summary>v121: o recibo do extra (procedimento acrescentado depois de a consulta ter sido paga).</summary>
    public bool DoExtra { get; init; }

    /// <summary>
    /// v121: o recibo que paga a regra de valor por atendimento: o primeiro da consulta, ainda sem nada repassado. O complemento,
    /// o extra e o recibo já repassado em parte não pagam de novo (o atendimento já contou).
    /// </summary>
    public bool PagaPorAtendimento => !Complemento && !DoExtra && ItensJaRepassados.Count == 0;
}

/// <summary>Uma sessão de pacote realizada com o dinheiro do pacote já recebido (vem da porta dos pacotes).</summary>
public sealed record SessaoDePacoteNaProducao(Guid ConsumoId, Guid AgendamentoId, string Paciente, DateOnly Data, string Pacote, string? Codigo, TipoDeAgendamento? Tipo, decimal ValorDaSessao,
    Guid? TipoDeAtendimentoId = null, Guid? TabelaDoConvenioId = null);

/// <summary>
/// Uma linha do repasse fora das guias: de onde veio (a chave identifica a origem para sempre), a base, a regra e o valor.
/// Valor negativo é abatimento (estorno, glosa, ajuste para menos).
/// </summary>
public sealed record LinhaDaProducao(
    OrigemDaProducao Origem,
    string ChaveDeOrigem,
    Guid? AgendamentoId,
    DateOnly Data,
    string Descricao,
    string Detalhe,
    int Quantidade,
    decimal ValorBase,
    Guid? RegraId,
    TipoDeRepasse? TipoDaRegra,
    decimal? ValorDaRegra,
    string Regra,
    decimal Valor)
{
    /// <summary>
    /// v121: o que foi feito, para achar o mesmo item repetido: o tipo de atendimento do agendamento (o cadastro da clínica), senão
    /// o código do procedimento, senão a descrição. A descrição da consulta é só a natureza ("Exame"), igual para todo exame.
    /// </summary>
    public string? OQueFoiFeito { get; init; }

    /// <summary>v121: a natureza do agendamento (consulta, retorno, exame), na linha da consulta e da sessão; nula no procedimento.</summary>
    public TipoDeAgendamento? Natureza { get; init; }

    /// <summary>v121: a regra usada não fala de tipo de atendimento, natureza nem procedimento (a geral do profissional).</summary>
    public bool PelaRegraGeral { get; init; }
}

/// <summary>Por que um atendimento particular ficou de fora: nunca um palpite.</summary>
public enum MotivoDoParticularDeFora
{
    /// <summary>Algum item não tem regra do particular vigente na data do atendimento.</summary>
    SemRegra = 1,

    /// <summary>Atendido, mas o dinheiro ainda não entrou: entra no mês em que o paciente pagar.</summary>
    AguardandoPagamento = 2,

    /// <summary>Pago antes, mas ainda não atendido: entra no mês do atendimento.</summary>
    AguardandoAtendimento = 3,

    /// <summary>
    /// O atendimento (ou parte dele) está no repasse fechado de outro profissional (médico corrigido depois): só passa para este
    /// quando aquele fechamento for reaberto. Nunca entra em dois.
    /// </summary>
    EmRepasseDeOutro = 4
}

/// <summary>Um atendimento particular que não entrou, com o valor e o motivo.</summary>
public sealed record ParticularForaDoRepasse(Guid AgendamentoId, string Paciente, DateOnly Data, decimal Valor, MotivoDoParticularDeFora Motivo, string? ItemSemRegra)
{
    /// <summary>Só no <see cref="MotivoDoParticularDeFora.EmRepasseDeOutro"/>: de quem é o repasse fechado que leva o atendimento.</summary>
    public string? OutroProfissional { get; init; }

    /// <summary>O dia em que aquele repasse foi fechado.</summary>
    public DateOnly? OutroFechadoEm { get; init; }
}

/// <summary>
/// O cálculo do repasse do particular, num lugar só (docs/decisoes/financeiro-repasse-completo.md):
/// <list type="bullet">
/// <item>O repasse do particular nasce quando o dinheiro ENTRA no balcão e o atendimento aconteceu — nunca na marcação.
/// Entra na competência da mais tardia das duas datas (quem paga antes entra no mês do atendimento).</item>
/// <item>Cada item usa a regra do particular vigente na data do atendimento, a mais específica: procedimento > tipo do
/// atendimento > "todo o particular" > geral do profissional.</item>
/// <item>A base do item é a parte dele no que foi pago, na proporção do valor de tabela de cada item (centavo para baixo, a
/// sobra no primeiro). Líquido (padrão) reparte o pago depois do desconto; bruto, o cobrado.</item>
/// <item>Cada item acha a sua regra (v120): o que tem regra entra; o que não tem fica de fora, dito pelo nome, sem segurar os
/// outros. Quando ganhar regra, entra num fechamento seguinte, sem passar do dinheiro que ainda falta repassar daquele recibo.</item>
/// </list>
/// </summary>
public static class MotorDoRepasseParticular
{
    /// <summary>A regra do particular vigente na data e a mais específica para o item; nula quando não há.</summary>
    /// <param name="tabelaDoConvenioId">
    /// v114: o convênio sem ANS cuja tabela o atendimento usou (nulo: a do particular). A regra cadastrada para ele vem ANTES das
    /// regras do particular (é a regra daquela tabela); sem ela, valem as do particular, como sempre.
    /// </param>
    public static RegraDeRepasse? EscolherRegra(IEnumerable<RegraDeRepasse> regras, Guid profissionalId, TipoDeAgendamento? tipo, string? codigo, DateOnly data,
        Guid? tipoDeAtendimentoId = null, Guid? tabelaDoConvenioId = null)
    {
        ArgumentNullException.ThrowIfNull(regras);
        return regras
            .Where(r => r.ProfissionalId == profissionalId && r.VigenteEm(data) && r.AlcancaParticular(tipo, codigo, tipoDeAtendimentoId, tabelaDoConvenioId))
            .OrderByDescending(r => r.ConvenioId is not null)
            .ThenByDescending(r => r.Especificidade)
            .ThenByDescending(r => r.VigenteDe)
            .ThenByDescending(r => r.CriadaEm)
            .FirstOrDefault();
    }

    /// <summary>A competência em que o atendimento pago entra: a mais tardia entre o atendimento e o pagamento.</summary>
    public static DateOnly DataDeEntrada(ProducaoParticular p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return p.DataDoRecebimento > p.DataDoAtendimento ? p.DataDoRecebimento : p.DataDoAtendimento;
    }

    /// <summary>Calcula as linhas do particular e das sessões de pacote do profissional até o fim da competência.</summary>
    public static (IReadOnlyList<LinhaDaProducao> Linhas, IReadOnlyList<ParticularForaDoRepasse> DeFora) Calcular(
        Guid profissionalId,
        IEnumerable<ProducaoParticular> producao,
        IEnumerable<SessaoDePacoteNaProducao> sessoes,
        IReadOnlyCollection<RegraDeRepasse> regras,
        DateOnly fimDaCompetencia)
    {
        ArgumentNullException.ThrowIfNull(producao);
        ArgumentNullException.ThrowIfNull(sessoes);
        ArgumentNullException.ThrowIfNull(regras);
        var linhas = new List<LinhaDaProducao>();
        var deFora = new List<ParticularForaDoRepasse>();
        foreach (var p in producao.Where(p => DataDeEntrada(p) <= fimDaCompetencia).OrderBy(p => p.DataDoAtendimento).ThenBy(p => p.Recibo, StringComparer.Ordinal))
        {
            var itens = p.Itens.Count > 0 ? p.Itens : [new ItemDaProducaoParticular("atendimento", null, null, "Atendimento", 1, p.ValorCobrado)];
            var pesos = itens.Select(i => i.Valor).ToList();
            var liquido = Repartir(p.Liquido, pesos);
            var bruto = Repartir(p.ValorCobrado, pesos);
            var jaRepassados = p.ItensJaRepassados;
            var consumido = jaRepassados.Values.Sum();
            var semRegra = new List<(string Descricao, decimal Valor)>();
            var porAtendimentoPagas = new HashSet<Guid>();
            for (var i = 0; i < itens.Count; i++)
            {
                var item = itens[i];
                if (jaRepassados.ContainsKey(item.Chave)) continue;
                var regra = EscolherRegra(regras, profissionalId, item.Tipo, item.Codigo, p.DataDoAtendimento, item.TipoDeAtendimentoId, p.TabelaDoConvenioId);
                var noBruto = regra?.CalculoDoParticular == CalculoDoParticular.Bruto;
                var valorBase = noBruto ? bruto[i] : liquido[i];
                if (jaRepassados.Count > 0)
                {
                    // Recibo repassado em parte: o que faltava nunca passa do dinheiro que sobrou dele (os itens podem ter mudado depois).
                    valorBase = Math.Min(valorBase, Math.Max(0m, (noBruto ? p.ValorCobrado : p.Liquido) - consumido));
                    if (valorBase <= 0) continue;
                }

                if (regra is null)
                {
                    semRegra.Add((item.Descricao, valorBase));
                    continue;
                }

                consumido += valorBase;
                // v121: o valor por atendimento conta uma vez (por regra) no recibo que paga o atendimento; os outros itens levam zero.
                var porAtendimentoJaContado = regra.Tipo == TipoDeRepasse.ValorFixoPorAtendimento && (!p.PagaPorAtendimento || valorBase <= 0 || !porAtendimentoPagas.Add(regra.Id));
                var valor = regra.Tipo switch
                {
                    TipoDeRepasse.Percentual => Dinheiro.Arredondar(valorBase * regra.Valor / 100m),
                    TipoDeRepasse.ValorFixoPorAtendimento => porAtendimentoJaContado ? 0m : Dinheiro.Arredondar(regra.Valor),
                    _ => valorBase <= 0 || p.Complemento ? 0m : Dinheiro.Arredondar(regra.Valor * item.Quantidade),
                };
                var frase = porAtendimentoJaContado ? "valor por atendimento já contado neste atendimento"
                    : p.Complemento && regra.Tipo == TipoDeRepasse.ValorFixo ? "valor fixo já contado no primeiro recibo do atendimento"
                    : regra.ConvenioId is null ? regra.EmFraseNoParticular() : regra.EmFraseNaTabelaDoConvenio();
                linhas.Add(new LinhaDaProducao(OrigemDaProducao.Particular, $"particular:{p.RecebimentoId:N}:{item.Chave}", p.AgendamentoId, p.DataDoAtendimento,
                    item.Descricao, $"{p.Paciente} · recibo {p.Recibo}", item.Quantidade, valorBase, regra.Id, regra.Tipo, regra.Valor, frase, valor)
                {
                    OQueFoiFeito = item.TipoDeAtendimentoId?.ToString("N") ?? item.Codigo ?? item.Descricao,
                    Natureza = item.Tipo,
                    PelaRegraGeral = regra.EhGeral,
                });
            }

            if (semRegra.Count > 0)
            {
                deFora.Add(new ParticularForaDoRepasse(p.AgendamentoId, p.Paciente, p.DataDoAtendimento, semRegra.Sum(x => x.Valor), MotivoDoParticularDeFora.SemRegra,
                    string.Join(", ", semRegra.Select(x => x.Descricao).Distinct())));
            }
        }

        foreach (var s in sessoes.Where(s => s.Data <= fimDaCompetencia).OrderBy(s => s.Data))
        {
            var regra = EscolherRegra(regras, profissionalId, s.Tipo, s.Codigo, s.Data, s.TipoDeAtendimentoId, s.TabelaDoConvenioId);
            if (regra is null)
            {
                deFora.Add(new ParticularForaDoRepasse(s.AgendamentoId, s.Paciente, s.Data, s.ValorDaSessao, MotivoDoParticularDeFora.SemRegra, s.Pacote));
                continue;
            }

            var valor = regra.Tipo == TipoDeRepasse.Percentual
                ? Dinheiro.Arredondar(s.ValorDaSessao * regra.Valor / 100m)
                : s.ValorDaSessao <= 0 ? 0m : Dinheiro.Arredondar(regra.Valor);
            linhas.Add(new LinhaDaProducao(OrigemDaProducao.SessaoDePacote, $"pacote:{s.ConsumoId:N}", s.AgendamentoId, s.Data, $"Sessão · {s.Pacote}", s.Paciente, 1,
                s.ValorDaSessao, regra.Id, regra.Tipo, regra.Valor, regra.ConvenioId is null ? regra.EmFraseNoParticular() : regra.EmFraseNaTabelaDoConvenio(), valor)
            {
                OQueFoiFeito = s.TipoDeAtendimentoId?.ToString("N") ?? s.Codigo ?? s.Pacote,
                Natureza = s.Tipo,
                PelaRegraGeral = regra.EhGeral,
            });
        }

        return (linhas, deFora);
    }

    /// <summary>
    /// O repasse do dia (item 18 de financeiro-repasses.md): o MESMO cálculo de <see cref="Calcular"/>, só com o que entrou NAQUELE dia
    /// (particular cuja <see cref="DataDeEntrada"/> é o dia e sessão de pacote realizada no dia). Nenhuma regra paralela.
    /// </summary>
    public static (IReadOnlyList<LinhaDaProducao> Linhas, IReadOnlyList<ParticularForaDoRepasse> DeFora) CalcularDoDia(
        Guid profissionalId,
        IEnumerable<ProducaoParticular> producao,
        IEnumerable<SessaoDePacoteNaProducao> sessoes,
        IReadOnlyCollection<RegraDeRepasse> regras,
        DateOnly dia)
    {
        ArgumentNullException.ThrowIfNull(producao);
        ArgumentNullException.ThrowIfNull(sessoes);
        return Calcular(profissionalId, producao.Where(p => DataDeEntrada(p) == dia), sessoes.Where(s => s.Data == dia), regras, dia);
    }

    /// <summary>O estorno de uma linha já fechada: a mesma linha com o valor negativo, para abater no próximo fechamento.</summary>
    public static LinhaDaProducao Abater(LinhaDaProducao fechada, OrigemDaProducao motivo, DateOnly data, string detalhe)
    {
        ArgumentNullException.ThrowIfNull(fechada);
        return fechada with
        {
            Origem = motivo,
            ChaveDeOrigem = $"abate:{fechada.ChaveDeOrigem}",
            Data = data,
            Detalhe = detalhe,
            ValorBase = -fechada.ValorBase,
            Valor = -fechada.Valor,
        };
    }

    /// <summary>
    /// A glosa de uma guia cujo repasse sobre o faturado já foi fechado: abate a mesma proporção do repasse que a glosa tirou da
    /// guia (repasse × glosado ÷ valor da guia), arredondado no centavo. Nula quando não há o que abater.
    /// </summary>
    public static LinhaDaProducao? AbaterGlosa(Guid guiaId, long numeroDaGuia, decimal repasseFechado, decimal valorDaGuia, decimal valorGlosado, DateOnly data)
    {
        if (repasseFechado <= 0 || valorDaGuia <= 0 || valorGlosado <= 0)
        {
            return null;
        }

        var proporcao = Math.Min(valorGlosado, valorDaGuia) / valorDaGuia;
        var abate = Dinheiro.Arredondar(repasseFechado * proporcao);
        return abate <= 0
            ? null
            : new LinhaDaProducao(OrigemDaProducao.Glosa, $"glosa:{guiaId:N}", null, data, $"Glosa na guia {numeroDaGuia}", $"{Dinheiro.Formatar(valorGlosado)} glosados de {Dinheiro.Formatar(valorDaGuia)}",
                1, -Math.Min(valorGlosado, valorDaGuia), null, null, null, "mesma proporção do repasse fechado", -abate);
    }

    /// <summary>
    /// Reparte um total entre itens na proporção dos pesos: cada parte arredondada para baixo no centavo, a sobra no primeiro.
    /// A soma é sempre o total. Sem peso (tudo zero), reparte por igual.
    /// </summary>
    public static IReadOnlyList<decimal> Repartir(decimal total, IReadOnlyList<decimal> pesos)
    {
        ArgumentNullException.ThrowIfNull(pesos);
        if (pesos.Count == 0)
        {
            return [];
        }

        var soma = pesos.Sum();
        var partes = soma <= 0
            ? pesos.Select(_ => Math.Floor(total / pesos.Count * 100m) / 100m).ToArray()
            : pesos.Select(p => Math.Floor(total * p / soma * 100m) / 100m).ToArray();
        partes[0] += total - partes.Sum();
        return partes;
    }
}

/// <summary>
/// Um ajuste no repasse de um profissional numa competência: para mais ou para menos, sempre com motivo. Entra no fechamento
/// como uma linha. Não se apaga: antes do fechamento, cancela-se com motivo; depois, só pelo estorno do fechamento.
/// </summary>
public sealed class AjusteDeRepasse
{
    private AjusteDeRepasse()
    {
        Motivo = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public int Ano { get; private set; }

    public int Mes { get; private set; }

    /// <summary>Positivo soma ao repasse; negativo abate.</summary>
    public decimal Valor { get; private set; }

    public string Motivo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public Guid? CriadoPorId { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public bool Vigente => CanceladoEm is null;

    public string ChaveDeOrigem => $"ajuste:{Id:N}";

    /// <summary>
    /// v121: o ajuste do dia (o "Corrigir valor" de uma linha do repasse do dia). Entra no fechamento daquele dia; se o dia não for
    /// fechado, entra no do mês, uma vez só (a chave do ajuste é única nos fechamentos). Nulo: o ajuste do mês, como antes.
    /// </summary>
    public DateOnly? Dia { get; private set; }

    /// <summary>v121: a linha corrigida (a chave de origem dela, como "particular:…:consulta"); nula no ajuste do mês.</summary>
    public string? ChaveDaLinha { get; private set; }

    /// <summary>
    /// v121: a correção de uma linha do repasse do dia. A diferença entre o certo e o que a linha dá hoje vira um ajuste com motivo:
    /// a linha original fica como está (nada se apaga) e a trilha diz quem corrigiu, de quanto para quanto e por quê.
    /// </summary>
    public static AjusteDeRepasse CorrigirLinhaDoDia(Guid profissionalId, DateOnly dia, string chaveDaLinha, decimal atual, decimal certo, string? motivo, Autor autor,
        DateTimeOffset agora)
    {
        if (string.IsNullOrWhiteSpace(chaveDaLinha) || chaveDaLinha.Length > 120)
        {
            throw new RegraVioladaException("Esta linha não foi achada: recarregue a tela.", "linha");
        }

        if (certo < 0 || !Dinheiro.TemDuasCasas(certo))
        {
            throw new RegraVioladaException("Informe o valor certo (zero ou mais, duas casas).", "valor");
        }

        if (certo == atual)
        {
            throw new RegraVioladaException($"A linha já dá {Dinheiro.Formatar(atual)}: não há o que corrigir.", "valor");
        }

        var ajuste = Criar(profissionalId, dia.Year, dia.Month, certo - atual, motivo, autor, agora);
        ajuste.Dia = dia;
        ajuste.ChaveDaLinha = chaveDaLinha;
        return ajuste;
    }

    /// <summary>v121: só se corrige o que o motor calculou (particular e sessão); estorno e glosa já são correção, e ajuste se desfaz.</summary>
    public static bool Corrigivel(OrigemDaProducao origem) => origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote;

    public static AjusteDeRepasse Criar(Guid profissionalId, int ano, int mes, decimal valor, string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        FechamentoDeRepasse.FimDaCompetencia(ano, mes);
        if (profissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        if (valor == 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o valor do ajuste (diferente de zero, duas casas; negativo abate).", "valor");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo do ajuste: ele sai no demonstrativo do profissional.", "motivo");
        }

        if (motivo.Trim().Length > 300)
        {
            throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo");
        }

        return new AjusteDeRepasse
        {
            Id = Guid.NewGuid(),
            ProfissionalId = profissionalId,
            Ano = ano,
            Mes = mes,
            Valor = valor,
            Motivo = motivo.Trim(),
            CriadoEm = agora,
            CriadoPorId = autor.Id,
            CriadoPorNome = autor.Nome,
        };
    }

    public void Cancelar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Vigente)
        {
            throw new RegraVioladaException("Este ajuste já foi cancelado.", "ajuste");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga por que o ajuste sai: fica na trilha.", "motivo");
        }

        CanceladoEm = agora;
        CanceladoPorNome = autor.Nome;
        MotivoDoCancelamento = motivo.Trim().Length > 300 ? motivo.Trim()[..300] : motivo.Trim();
    }

    public LinhaDaProducao ComoLinha() => new(OrigemDaProducao.Ajuste, ChaveDeOrigem, null, Dia ?? FechamentoDeRepasse.FimDaCompetencia(Ano, Mes),
        Dia is null ? "Ajuste" : "Correção do valor", $"{Motivo} · {CriadoPorNome}", 1, Valor, null, null, null, Dia is null ? "ajuste com motivo" : "correção com motivo", Valor);
}

/// <summary>
/// Uma linha gravada do fechamento que não é procedimento de guia (particular, pacote, abatimento, ajuste), como foi calculada
/// no dia. A chave de origem é única entre os fechamentos que valem: nada se repassa, nem se abate, duas vezes.
/// </summary>
public sealed class ItemDaProducaoNoFechamento
{
    private ItemDaProducaoNoFechamento()
    {
        ChaveDeOrigem = string.Empty;
        Descricao = string.Empty;
        Detalhe = string.Empty;
        Regra = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid FechamentoId { get; private set; }

    public OrigemDaProducao Origem { get; private set; }

    public string ChaveDeOrigem { get; private set; }

    public Guid? AgendamentoId { get; private set; }

    public DateOnly Data { get; private set; }

    public string Descricao { get; private set; }

    public string Detalhe { get; private set; }

    public int Quantidade { get; private set; }

    public decimal ValorBase { get; private set; }

    public Guid? RegraId { get; private set; }

    public TipoDeRepasse? TipoDaRegra { get; private set; }

    public decimal? ValorDaRegra { get; private set; }

    public string Regra { get; private set; }

    public decimal Valor { get; private set; }

    public DateTimeOffset? EstornadoEm { get; private set; }

    internal void MarcarEstorno(DateTimeOffset agora) => EstornadoEm = agora;

    private static string Cortar(string texto, int maximo) => texto.Length > maximo ? texto[..maximo] : texto;

    internal static ItemDaProducaoNoFechamento De(Guid fechamentoId, LinhaDaProducao l) => new()
    {
        Id = Guid.NewGuid(),
        FechamentoId = fechamentoId,
        Origem = l.Origem,
        ChaveDeOrigem = Cortar(l.ChaveDeOrigem, 120),
        AgendamentoId = l.AgendamentoId,
        Data = l.Data,
        Descricao = Cortar(l.Descricao, 150),
        Detalhe = Cortar(l.Detalhe, 300),
        Quantidade = l.Quantidade,
        ValorBase = l.ValorBase,
        RegraId = l.RegraId,
        TipoDaRegra = l.TipoDaRegra,
        ValorDaRegra = l.ValorDaRegra,
        Regra = Cortar(l.Regra, 120),
        Valor = l.Valor,
    };

    public LinhaDaProducao ComoLinha() => new(Origem, ChaveDeOrigem, AgendamentoId, Data, Descricao, Detalhe, Quantidade, ValorBase, RegraId, TipoDaRegra, ValorDaRegra, Regra, Valor);
}
