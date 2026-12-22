using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

// ═════════════ Regras de repasse ═════════════

/// <summary>Uma regra nova. Convênio e procedimento em branco valem para todos.</summary>
/// <param name="Valor">O percentual (até 100) ou o valor em reais por procedimento.</param>
/// <param name="Origem">Particular, convênio ou os dois. No particular, a base é sempre o dinheiro recebido.</param>
/// <param name="TipoDoAtendimento">Só no particular: consulta, retorno ou exame; nulo = todos.</param>
/// <param name="CalculoDoParticular">Só no particular: líquido (padrão, depois do desconto) ou bruto.</param>
public sealed record NovaRegraDeRepasse(Guid ProfissionalId, Guid? ConvenioId, string? CodigoDoProcedimento, TipoDeRepasse Tipo, decimal Valor, BaseDoRepasse Base, DateOnly VigenteDe,
    OrigemDaRegra Origem = OrigemDaRegra.Todas, CDML.Dominio.Recepcao.TipoDeAgendamento? TipoDoAtendimento = null, CalculoDoParticular CalculoDoParticular = CalculoDoParticular.Liquido);

/// <summary>Um ajuste no repasse da competência, com motivo (valor negativo abate).</summary>
public sealed record NovoAjusteDeRepasse(Guid ProfissionalId, int Ano, int Mes, decimal Valor, string? Motivo);

/// <summary>Um ajuste ainda não fechado, para a tela mostrar e permitir cancelar.</summary>
public sealed record AjusteNaTela(Guid AjusteId, decimal Valor, string Motivo, string CriadoPor, DateTimeOffset CriadoEm);

/// <summary>Uma regra na lista, já em frase: a quem alcança e quanto paga.</summary>
/// <param name="Alcance">"Todos os atendimentos", "Consulta em consultório", "Convênio Alfa", "Consulta em consultório · Convênio Alfa".</param>
/// <param name="Regra">"60% do recebido", "R$ 50,00 por procedimento faturado".</param>
/// <param name="Vigente">Vale hoje.</param>
public sealed record RegraDeRepasseNaLista(
    Guid RegraId,
    Guid ProfissionalId,
    string Profissional,
    string Alcance,
    string Regra,
    TipoDeRepasse Tipo,
    decimal Valor,
    BaseDoRepasse Base,
    DateOnly VigenteDe,
    DateOnly? VigenteAte,
    bool Vigente,
    string CriadaPor)
{
    public OrigemDaRegra Origem { get; init; } = OrigemDaRegra.Convenio;

    public CDML.Dominio.Recepcao.TipoDeAgendamento? TipoDoAtendimento { get; init; }

    public CalculoDoParticular CalculoDoParticular { get; init; } = CalculoDoParticular.Liquido;
}

/// <summary>De onde vem a opção de procedimento da regra (rodada v86): a tela agrupa e filtra por "Vale para".</summary>
public enum GrupoDoProcedimento
{
    /// <summary>Um tipo de atendimento da agenda (Consulta, Retorno, Exame e os cadastrados pela clínica): só o particular.</summary>
    TipoDeAtendimento = 1,

    /// <summary>Um item da tabela do particular (com código).</summary>
    Particular = 2,

    /// <summary>Um procedimento das tabelas dos convênios (TUSS).</summary>
    Convenio = 3,
}

/// <summary>
/// Um procedimento para escolher na regra. <paramref name="Codigo"/> é o valor que volta em <see cref="NovaRegraDeRepasse.CodigoDoProcedimento"/>:
/// o código (TUSS ou da tabela do particular), "tipo:{id}" (tipo de atendimento do cadastro) ou "natureza:Consulta" (consulta, retorno,
/// exame); <see cref="EscolhaDoProcedimento"/> lê. <paramref name="Apoio"/> já vem em frase ("Particular", "TUSS 10101012",
/// "Tipo de atendimento"). <paramref name="NoParticular"/> e <paramref name="NoConvenio"/> dizem com que "Vale para" a opção aparece.
/// </summary>
public sealed record OpcaoDeProcedimento(string Codigo, string Descricao, GrupoDoProcedimento Grupo = GrupoDoProcedimento.Convenio, string? Apoio = null,
    bool NoParticular = false, bool NoConvenio = true)
{
    /// <summary>A opção aparece com este "Vale para"? (Todas: sempre.)</summary>
    public bool ValePara(OrigemDaRegra origem) => origem switch
    {
        OrigemDaRegra.Particular => NoParticular,
        OrigemDaRegra.Convenio => NoConvenio,
        _ => true,
    };
}

/// <summary>O valor da escolha de procedimento da regra, num lugar só (a tela manda; o serviço lê).</summary>
public static class EscolhaDoProcedimento
{
    private const string PrefixoDoTipo = "tipo:";
    private const string PrefixoDaNatureza = "natureza:";

    public static string DoTipo(Guid tipoDeAtendimentoId) => $"{PrefixoDoTipo}{tipoDeAtendimentoId:N}";

    public static string DaNatureza(CDML.Dominio.Recepcao.TipoDeAgendamento natureza) => $"{PrefixoDaNatureza}{natureza}";

    /// <summary>O código (só os dígitos), o tipo de atendimento do cadastro ou a natureza; tudo nulo = todos os procedimentos.</summary>
    public static (string? Codigo, Guid? TipoDeAtendimentoId, CDML.Dominio.Recepcao.TipoDeAgendamento? Natureza) Ler(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return (null, null, null);
        var v = valor.Trim();
        if (v.StartsWith(PrefixoDoTipo, StringComparison.Ordinal))
        {
            return Guid.TryParse(v[PrefixoDoTipo.Length..], out var id) ? (null, id, null)
                : throw new RegraVioladaException("Tipo de atendimento não encontrado: escolha de novo.", "procedimento");
        }

        if (v.StartsWith(PrefixoDaNatureza, StringComparison.Ordinal))
        {
            return Enum.TryParse<CDML.Dominio.Recepcao.TipoDeAgendamento>(v[PrefixoDaNatureza.Length..], out var n) && Enum.IsDefined(n) ? (null, null, n)
                : throw new RegraVioladaException("Tipo de atendimento não encontrado: escolha de novo.", "procedimento");
        }

        var codigo = Procedimento.LimparCodigo(v);
        return (codigo.Length == 0 ? null : codigo, null, null);
    }
}

/// <summary>O que o formulário de regra oferece: profissionais ativos, convênios e procedimentos das tabelas de preço.</summary>
public sealed record OpcoesDeRegraDeRepasse(IReadOnlyList<OpcaoDeLista> Profissionais, IReadOnlyList<OpcaoDeLista> Convenios, IReadOnlyList<OpcaoDeProcedimento> Procedimentos)
{
    /// <summary>Os convênios sem guia (pagam no balcão): a regra deles aceita tipo de atendimento e é calculada sobre o que entrou.</summary>
    public IReadOnlyList<Guid> ConveniosDoBalcao { get; init; } = [];
}

// ═════════════ Repasse da competência ═════════════

public enum SituacaoDoRepasse
{
    /// <summary>Há valor calculado e ainda não fechado.</summary>
    AFechar = 1,

    /// <summary>Fechado: as linhas estão gravadas e a conta a pagar foi gerada.</summary>
    Fechado = 2,

    /// <summary>Nada a fechar: só guias que ficaram de fora (sem regra ou à espera do convênio).</summary>
    SemValor = 3,

    /// <summary>No mês: tudo o que havia foi fechado por dia (item 18); fechar o mês não gera conta nova.</summary>
    FechadoNoDia = 4
}

/// <summary>Um profissional na lista da competência.</summary>
/// <param name="Valor">O total fechado, ou o calculado até agora.</param>
/// <param name="GuiasSemRegra">Guias dele que ficaram de fora por falta de regra: pedem ação da gestora.</param>
public sealed record ProfissionalNoRepasse(Guid ProfissionalId, string Nome, string? Especialidade, decimal Valor, SituacaoDoRepasse Situacao, int GuiasSemRegra)
{
    /// <summary>Quantos dos <see cref="GuiasSemRegra"/> são de convênio (os demais são do particular): a tela diz qual é.</summary>
    public int SemRegraDoConvenio { get; init; }

    /// <summary>Quantos atendimentos do particular são de antes de a regra dele começar (não são "sem regra": falta nada a cadastrar).</summary>
    public int AntesDaRegra { get; init; }

    /// <summary>O primeiro dia em que a regra do particular dele vale, quando há atendimento de antes dela.</summary>
    public DateOnly? RegraDesde { get; init; }

    /// <summary>v122 (R2-3): o valor do que fica fora por falta de regra (guias e particular do mês), dito na linha.</summary>
    public decimal ValorSemRegra { get; init; }

    /// <summary>v122 (R2-3): o valor recebido dos atendimentos do mês de antes de a regra começar.</summary>
    public decimal ValorAntesDaRegra { get; init; }

    /// <summary>v122 (R2-3): atendidos no mês sem pagamento no balcão (entram no mês em que o paciente pagar).</summary>
    public int SemPagamento { get; init; }

    /// <summary>v123 (R3-16): o que falta receber desses atendidos, o mesmo "A receber" do RDO.</summary>
    public decimal ValorSemPagamento { get; init; }

    /// <summary>
    /// v123 (R3-14): atendimentos de convênio que ainda não entram: as guias que esperam o convênio pagar e os atendimentos do mês
    /// ainda sem guia faturada. Entram quando o convênio pagar.
    /// </summary>
    public int ConvenioAReceber { get; init; }

    /// <summary>v123 (R3-14): o valor deles (a guia, ou o preço do convênio quando ainda não há guia, como no RDO).</summary>
    public decimal ValorConvenioAReceber { get; init; }

    /// <summary>Há valor a fechar, mas o cadastro para pagamento foi desativado: é o que ainda trava, dito na linha.</summary>
    public bool CadastroDesativado { get; init; }

    /// <summary>O que veio do particular (balcão e pacotes), na prévia.</summary>
    public decimal DoParticular { get; init; }

    /// <summary>O que veio das guias de convênio, na prévia.</summary>
    public decimal DoConvenio { get; init; }

    /// <summary>Atendimentos (particular, sessões e guias) que entram na prévia.</summary>
    public int Atendimentos { get; init; }

    /// <summary>O que já foi fechado por dia neste mês (não entra de novo no mês: <see cref="Valor"/> é só o que falta).</summary>
    public decimal FechadoNoDia { get; init; }
}

/// <summary>A competência inteira: os indicadores e a lista de profissionais com repasse.</summary>
/// <param name="FechadoAPagar">Saldo ainda não pago das contas a pagar geradas pelos fechamentos desta competência.</param>
/// <param name="ProximoVencimento">O vencimento mais próximo entre essas contas em aberto.</param>
/// <param name="FicaParaOProximo">Valor das guias que esperam o convênio pagar (ou o recurso de glosa terminar) e, desde a v123 (R3-14),
/// dos atendimentos de convênio do mês ainda sem guia faturada.</param>
/// <param name="GuiasSemProfissionalCadastrado">Guias baixadas cujo executante não está no cadastro de profissionais: não entram em repasse nenhum.</param>
public sealed record ResumoDosRepasses(
    int Ano,
    int Mes,
    decimal Total,
    decimal AFechar,
    int ProfissionaisAFechar,
    decimal FechadoAPagar,
    DateOnly? ProximoVencimento,
    decimal FicaParaOProximo,
    int GuiasQueFicam,
    int GuiasSemRegra,
    int GuiasSemProfissionalCadastrado,
    IReadOnlyList<ProfissionalNoRepasse> Profissionais)
{
    /// <summary>A soma dos fechamentos do dia vigentes deste mês (item 18): já pagos ou a pagar, fora do "a fechar" do mês.</summary>
    public decimal FechadoPorDia { get; init; }

    /// <summary>
    /// v123 (R3-14): os de convênio ainda não pagos, a soma do <see cref="ProfissionalNoRepasse.ConvenioAReceber"/> das linhas: as
    /// <see cref="GuiasQueFicam"/> e os atendimentos do mês ainda sem guia faturada.
    /// </summary>
    public int ConvenioAReceber { get; init; }
}

/// <summary>Uma linha do "de onde veio": os atendimentos de um procedimento num convênio, pela mesma regra.</summary>
/// <param name="Origem">O procedimento ("Consulta em consultório").</param>
/// <param name="Detalhe">"Convênio Alfa · 23 atendimentos".</param>
/// <param name="Regra">"60%" ou "R$ 50,00 por procedimento".</param>
public sealed record OrigemDoRepasse(string Origem, string Detalhe, BaseDoRepasse Base, decimal ValorBase, string Regra, decimal Valor, int Guias);

/// <summary>O que ficou de fora, por motivo, em frase.</summary>
/// <param name="Frase">"3 guias (R$ 450,00) ainda não foram pagas pelo convênio. Entram no repasse do mês em que o convênio pagar."</param>
public sealed record ForaDoRepasse(MotivoDeFicarDeFora Motivo, int Guias, decimal Valor, string Frase)
{
    /// <summary>A frase fala de atendimentos particulares, não de guias.</summary>
    public bool DoParticular { get; init; }

    public MotivoDoParticularDeFora? MotivoDoParticular { get; init; }

    /// <summary>v123 (R3-15): o particular sem regra de antes do 1º dia da regra: a saída é mudar o "Vale desde", não cadastrar regra.</summary>
    public bool AntesDaRegra { get; init; }
}

/// <summary>O fechamento já feito: quem, quando e a conta a pagar gerada.</summary>
public sealed record RepasseFechado(Guid FechamentoId, DateTimeOffset FechadoEm, string FechadoPor, Guid TituloId, DateOnly? Vencimento)
{
    /// <summary>A conta a pagar passou do limite e espera a aprovação de quem pode aprovar.</summary>
    public bool AguardaAprovacao { get; init; }

    public bool Paga { get; init; }

    /// <summary>A descrição da conta a pagar: é por ela que "Ver a conta a pagar" a acha.</summary>
    public string? Conta { get; init; }
}

/// <summary>Um fechamento desta competência que foi estornado: continua à vista, com quem estornou e por quê.</summary>
public sealed record RepasseEstornado(Guid FechamentoId, decimal Total, DateTimeOffset FechadoEm, string FechadoPor, DateTimeOffset EstornadoEm, string EstornadoPor, string Motivo);

/// <summary>
/// O repasse de um profissional numa competência: a prévia (calculada agora) ou o fechamento (como foi gravado).
/// </summary>
/// <param name="RegraEmFrase">As regras vigentes no fim da competência, em uma frase.</param>
/// <param name="Impedimento">Por que ainda não dá para fechar (mês não terminou, nada a fechar); nulo quando dá.</param>
/// <param name="Categorias">Vazio quando o plano de contas já tem a categoria de repasses; senão, as opções para escolher.</param>
public sealed record PreviaDoRepasse(
    Guid ProfissionalId,
    string Nome,
    string? Especialidade,
    int Ano,
    int Mes,
    SituacaoDoRepasse Situacao,
    string RegraEmFrase,
    IReadOnlyList<OrigemDoRepasse> Origens,
    IReadOnlyList<ForaDoRepasse> DeFora,
    decimal Total,
    string? Impedimento,
    IReadOnlyList<OpcaoDeLista> Categorias,
    RepasseFechado? Fechamento)
{
    /// <summary>Os fechamentos estornados do profissional nesta competência, do mais recente ao mais antigo.</summary>
    public IReadOnlyList<RepasseEstornado> Estornados { get; init; } = [];

    /// <summary>Cada linha fora das guias (particular, sessões, abatimentos, ajustes): a trilha produção → regra → valor.</summary>
    public IReadOnlyList<LinhaDaProducao> Producao { get; init; } = [];

    /// <summary>Cada procedimento de guia, linha a linha (para o demonstrativo).</summary>
    public IReadOnlyList<LinhaDeRepasse> Guias { get; init; } = [];

    public decimal TotalDoConvenio { get; init; }

    public decimal TotalDoParticular => Producao.Where(l => l.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote).Sum(l => l.Valor);

    public decimal TotalDeAjustes => Producao.Where(l => l.Origem is not (OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote)).Sum(l => l.Valor);

    /// <summary>O particular que ficou de fora, por motivo, em frase.</summary>
    public IReadOnlyList<ForaDoRepasse> ParticularDeFora { get; init; } = [];

    /// <summary>Os ajustes ainda não fechados (cancelam-se com motivo).</summary>
    public IReadOnlyList<AjusteNaTela> Ajustes { get; init; } = [];

    /// <summary>Os fechamentos do dia vigentes do profissional neste mês (item 18): o que eles levaram não entra no mês.</summary>
    public IReadOnlyList<FechamentoDoDia> FechadosNoDia { get; init; } = [];

    public decimal TotalFechadoNoDia => FechadosNoDia.Sum(f => f.Total);

    /// <summary>Nome de cada convênio, para o demonstrativo.</summary>
    public IReadOnlyDictionary<Guid, string> Convenios { get; init; } = new Dictionary<Guid, string>();
}

/// <summary>O pedido de fechamento. A categoria só vai quando o plano de contas não tem a de repasses; quem recebe o sistema resolve sozinho.</summary>
public sealed record PedidoDeFechamentoDeRepasse(Guid ProfissionalId, int Ano, int Mes, DateOnly? Vencimento, Guid? CategoriaId = null);

/// <summary>
/// Repasses aos profissionais (docs/decisoes/financeiro-repasses.md): regras cadastradas, a prévia da
/// competência com de onde veio cada valor e o fechamento, que grava as linhas e gera a conta a pagar
/// no mesmo salvamento. Ver pede Financeiro.Ver; regras, Financeiro.ConfigurarRepasses; fechar,
/// Financeiro.FecharRepasses.
/// </summary>
public interface IServicoDeRepasses
{
    /// <summary>As regras, por profissional e início de vigência (as vigentes primeiro).</summary>
    Task<IReadOnlyList<RegraDeRepasseNaLista>> ListarRegrasAsync(bool incluirEncerradas = false, CancellationToken ct = default);

    Task<OpcoesDeRegraDeRepasse> OpcoesParaRegraAsync(CancellationToken ct = default);

    /// <summary>Inclui uma regra. Recusa quando já existe regra do mesmo alcance valendo no período: encerre a atual antes.</summary>
    Task<Resultado<Guid>> IncluirRegraAsync(NovaRegraDeRepasse regra, CancellationToken ct = default);

    /// <summary>Encerra a regra: <paramref name="ultimoDia"/> é o último dia em que ela vale. Regra não se apaga.</summary>
    Task<Resultado> EncerrarRegraAsync(Guid regraId, DateOnly ultimoDia, CancellationToken ct = default);

    /// <summary>v121: os valores do repasse de um profissional em tabela (tipo de atendimento × particular e convênios). Pede Financeiro.Ver.</summary>
    Task<TabelaDoRepasse> LerTabelaAsync(Guid? profissionalId, CancellationToken ct = default);

    /// <summary>
    /// v121: muda uma célula da tabela. A regra própria que valia fecha na véspera do "Vale desde" (até hoje; nulo: hoje) e a nova vale dali, no mesmo salvamento, com
    /// a trilha; vazio só encerra. O que já foi fechado não muda. Pede Financeiro.ConfigurarRepasses.
    /// </summary>
    Task<Resultado> DefinirValorAsync(PedidoDeValorDoRepasse pedido, CancellationToken ct = default);

    /// <summary>Os indicadores e os profissionais com repasse na competência.</summary>
    Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default);

    /// <summary>
    /// v117 (idas ao banco da moldura): a competência PODE ter valor a fechar? Sem nenhuma regra de repasse e sem ajuste positivo no
    /// mês, nenhum cálculo dá valor (as linhas sem regra ficam "sem valor" e o abatimento só tira): não. Uma leitura, em vez do
    /// cálculo de cada profissional que o "Precisa de você" pedia a cada abertura da moldura. Na dúvida (implementação antiga): sim.
    /// </summary>
    Task<bool> PodeTerAFecharAsync(int ano, int mes, CancellationToken ct = default) => Task.FromResult(true);

    /// <summary>O repasse de um profissional na competência; nulo quando o profissional não existe.</summary>
    Task<PreviaDoRepasse?> CalcularPreviaAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default);

    /// <summary>
    /// Conferir antes de fechar (issue #10): o resumo do fechamento do mês e cada bloqueio (impede fechar) e aviso (deixa fechar),
    /// em frase. O fechamento confere de novo. Pede Financeiro.Ver; não grava nada. Nulo quando o profissional não existe.
    /// </summary>
    Task<ConferenciaDoRepasse?> ConferirFechamentoAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default);

    /// <summary>A mesma conferência, do fechamento do dia (item 18).</summary>
    Task<ConferenciaDoRepasse?> ConferirFechamentoDoDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default);

    /// <summary>
    /// Fecha o repasse: grava as linhas e cria a conta a pagar do profissional no mesmo salvamento
    /// (inteiro ou nada). O segundo envio da mesma competência é recusado, na aplicação e no banco.
    /// </summary>
    Task<Resultado<Guid>> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default);

    /// <summary>
    /// A prévia do lote do mês (docs/decisoes/repasses-em-lote.md): quem está pronto para fechar, com o valor, e quem fica de fora,
    /// com o motivo em frase. Pede Financeiro.Ver; não grava nada.
    /// </summary>
    Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default);

    /// <summary>
    /// Fecha em lote os profissionais confirmados, cada um pelo mesmo fechamento do individual: cada um entra inteiro (linhas, conta
    /// a pagar e trilha no mesmo salvamento) ou não entra, e o resultado diz o desfecho de cada um. O mesmo pedido (mesma chave de
    /// idempotência) repetido não fecha nada duas vezes. Recusa o lote inteiro, sem gravar nada, quando falta o vencimento, a lista
    /// está vazia ou o mês não terminou. Pede Financeiro.FecharRepasses.
    /// </summary>
    Task<Resultado<ResultadoDoLoteDeRepasse>> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default);

    /// <summary>
    /// Estorna um fechamento, com motivo: ele fica marcado (quem, quando, por quê), as guias voltam a poder
    /// entrar em outro fechamento e a conta a pagar é cancelada no mesmo salvamento. Recusa se a conta já
    /// tem pagamento (estorne o pagamento antes, em Contas a pagar). Pede Financeiro.FecharRepasses.
    /// </summary>
    Task<Resultado> EstornarFechamentoAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default);

    /// <summary>Inclui um ajuste com motivo na competência ainda não fechada. Pede Financeiro.FecharRepasses.</summary>
    Task<Resultado<Guid>> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default);

    /// <summary>Cancela, com motivo, um ajuste que ainda não entrou em fechamento. Pede Financeiro.FecharRepasses.</summary>
    Task<Resultado> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default);

    // ── Repasse do dia (item 18): o particular atendido e pago no dia, pelo mesmo motor; o estorno é o mesmo EstornarFechamentoAsync ──

    /// <summary>Os profissionais com particular no dia: o que falta fechar e o que já foi fechado. Pede Financeiro.Ver.</summary>
    Task<ResumoDoDia> ResumirDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>O repasse de um profissional no dia; nulo quando o profissional não existe. Pede Financeiro.Ver.</summary>
    Task<PreviaDoDia?> CalcularPreviaDoDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default);

    /// <summary>
    /// v121: corrige o valor de uma linha a fechar do dia: a diferença vira ajuste com motivo (trilha no mesmo salvamento). Recusa o
    /// mês já fechado, o dia que não chegou e o valor que mudou desde a tela. Desfaz-se com <see cref="CancelarAjusteAsync"/>.
    /// Pede Financeiro.FecharRepasses.
    /// </summary>
    Task<Resultado<Guid>> CorrigirLinhaDoDiaAsync(PedidoDeCorrecaoDoDia pedido, CancellationToken ct = default);

    /// <summary>
    /// Fecha o que falta do dia: grava as linhas e a conta a pagar no mesmo salvamento. Pode fechar o dia de hoje e fechar de novo
    /// depois (só o que entrou depois). O mesmo atendimento nunca entra em dois fechamentos (dia ou mês). Pede Financeiro.FecharRepasses.
    /// </summary>
    Task<Resultado<Guid>> FecharDiaAsync(PedidoDeFechamentoDoDia pedido, CancellationToken ct = default);

    /// <summary>A prévia do lote do dia (quem está pronto e quem fica de fora). Pede Financeiro.Ver; não grava nada.</summary>
    Task<PreviaDoLoteDeRepasse> PreverLoteDoDiaAsync(DateOnly dia, CancellationToken ct = default);

    /// <summary>Fecha o dia em lote, cada um pelo mesmo fechamento do individual (idempotente pela chave). Pede Financeiro.FecharRepasses.</summary>
    Task<Resultado<ResultadoDoLoteDeRepasse>> FecharDiaEmLoteAsync(PedidoDeFechamentoDoDiaEmLote pedido, CancellationToken ct = default);
}
