using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;

namespace CDML.Web.Contratos;

// Contratos das telas "Convênios e preços" e "Painel do faturamento". As leituras usam os registros do núcleo
// (ItemDeConvenio, DetalheDoConvenio, LinhaDaTabela, TotalPorSituacaoDaGuia): a tela não recalcula nada.

/// <summary>Uma escolha de lista para o formulário do convênio (cadastro do convênio, categoria de receita).</summary>
public sealed record EscolhaDeConvenio(Guid Id, string Rotulo);

/// <summary>Convênios e tabela de preços. Alterar pede Faturamento.Configurar; ler, Faturamento.Ver.</summary>
public interface IConveniosDaClinica
{
    /// <summary>Todos, inclusive encerrados (o encerrado vai para o fim da lista).</summary>
    Task<IReadOnlyList<ItemDeConvenio>> ListarAsync(CancellationToken ct = default);

    Task<DetalheDoConvenio?> ObterAsync(Guid convenioId, CancellationToken ct = default);

    /// <summary>Cadastros do tipo Convênio que ainda não têm o faturamento configurado (para "Novo convênio").</summary>
    Task<IReadOnlyList<EscolhaDeConvenio>> CadastrosSemFaturamentoAsync(CancellationToken ct = default);

    /// <summary>Categorias de receita que aceitam lançamento.</summary>
    Task<IReadOnlyList<EscolhaDeConvenio>> CategoriasDeReceitaAsync(CancellationToken ct = default);

    /// <summary>Cria (sem Id) ou altera as regras. Os erros vêm com o nome do campo do formulário.</summary>
    Task<ResultadoDaAcao> SalvarAsync(Guid? convenioId, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default);

    /// <summary>B45: cadastra o convênio (nome e CNPJ) e as regras dele de uma vez, sem sair desta tela. Erros em "NomeDoConvenio" e "Cnpj".</summary>
    Task<ResultadoDaAcao> CriarComCadastroAsync(string nome, string? cnpj, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> PausarAsync(Guid convenioId, CancellationToken ct = default);

    Task<ResultadoDaAcao> ReativarAsync(Guid convenioId, CancellationToken ct = default);

    /// <summary>Definitivo: convênio encerrado não volta.</summary>
    Task<ResultadoDaAcao> EncerrarAsync(Guid convenioId, DateOnly em, CancellationToken ct = default);

    Task<ResultadoDaAcao> ExcluirAsync(Guid convenioId, CancellationToken ct = default);

    /// <summary>Preço novo; pode começar no passado (guias já baixadas não mudam de valor: regra do serviço).</summary>
    Task<ResultadoDaAcao> NovoPrecoAsync(NovoPreco preco, CancellationToken ct = default);

    Task<ResultadoDaAcao> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default);

    Task<ResultadoDaAcao> ExcluirPrecoAsync(Guid precoId, CancellationToken ct = default);

    /// <summary>v95 "Juntar convênios": a prévia com as contagens e o que impede (nada é gravado).</summary>
    Task<PreviaDaJuncao> PreverJuncaoAsync(Guid sai, Guid fica, CancellationToken ct = default);

    /// <summary>v95 "Juntar convênios": tudo do que sai passa ao que fica, numa vez só, com trilha; o que sai é encerrado.</summary>
    Task<ResultadoDaAcao> JuntarAsync(Guid sai, Guid fica, bool ficaEhOperadoraAns, CancellationToken ct = default);
}

/// <summary>Guias de um convênio (fatia da rosca), sem as canceladas.</summary>
public sealed record GuiasDoConvenio(Guid ConvenioId, string Nome, int Guias, decimal Valor);

/// <summary>Uma contagem com valor para os chips do painel.</summary>
/// <param name="Detalhe">Frase curta embaixo do rótulo ("3 guias · 4 pendências", "1 guia · venceu em 07/11").</param>
public sealed record ChipDoFaturamento(int Guias, decimal Valor, string Detalhe);

/// <summary>Uma guia na lista "Hoje": rascunho com pendência, com a primeira pendência no texto do sistema.</summary>
public sealed record GuiaQuePedeAcao(Guid GuiaId, long Numero, string Paciente, string Convenio, TipoDeGuia Tipo, decimal Valor, string PrimeiraPendencia, int Pendencias);

/// <summary>Quantas guias e quanto, para os números do período.</summary>
public sealed record QuantasGuias(int Guias, decimal Valor);

/// <summary>
/// O painel do faturamento, montado dos serviços, para uma aba (Hoje · mês corrente · últimos 30 dias). O que é do período
/// (pela data do atendimento): o ciclo por situação (o herói "Falta baixar" é a Pronta para baixar) e a rosca por convênio;
/// pela data da baixa: <see cref="BaixadasNoPeriodo"/>. O que pede ação não depende da aba: os chips e a lista "Hoje".
/// </summary>
/// <param name="AReceberDeConvenio">O total em aberto de convênios em Contas a receber (a mesma leitura da rosca de lá);
/// nulo quando quem vê não tem acesso ao financeiro.</param>
/// <param name="ConveniosComAReceber">Quantos convênios têm valor em aberto.</param>
/// <param name="Hoje">As primeiras guias com pendência (as mais antigas), com a primeira pendência no texto do serviço;
/// o total está em <see cref="ComPendencia"/>.</param>
/// <param name="NenhumaGuia">Nenhuma guia no sistema, em período nenhum (o estado vazio de verdade).</param>
public sealed record PainelDoFaturamento(
    AbaDoPainel Aba,
    DateOnly Inicio,
    DateOnly Fim,
    IReadOnlyList<TotalPorSituacaoDaGuia> Ciclo,
    IReadOnlyList<GuiasDoConvenio> PorConvenio,
    QuantasGuias BaixadasNoPeriodo,
    ChipDoFaturamento ComPendencia,
    ChipDoFaturamento PrazoVencido,
    decimal? AReceberDeConvenio,
    int ConveniosComAReceber,
    IReadOnlyList<GuiaQuePedeAcao> Hoje,
    bool NenhumaGuia = false)
{
    public TotalPorSituacaoDaGuia? Da(SituacaoDaGuia situacao) => Ciclo.FirstOrDefault(c => c.Situacao == situacao);

    /// <summary>Nenhuma guia atendida no período (o sistema pode ter guias em outros períodos).</summary>
    public bool SemGuiaNoPeriodo => Ciclo.All(c => c.Quantidade == 0);
}

public interface IPainelDoFaturamento
{
    Task<PainelDoFaturamento> LerAsync(AbaDoPainel aba, CancellationToken ct = default);
}

/// <summary>
/// Profissionais da clínica (o executante que vai na guia). Alterar pede Faturamento.Configurar; ler, Faturamento.Ver.
/// As recusas do serviço (conselho fora da tabela TISS, CBO sem 6 números, registro repetido) voltam com o nome do campo.
/// </summary>
public interface IProfissionaisDaClinica
{
    /// <summary>Por nome; com <paramref name="incluirInativos"/>, os desativados também.</summary>
    Task<IReadOnlyList<ItemDeProfissional>> ListarAsync(bool incluirInativos, CancellationToken ct = default);

    /// <summary>Cria (sem Id) ou altera.</summary>
    Task<ResultadoDaAcao> SalvarAsync(Guid? profissionalId, DadosDoProfissional dados, CancellationToken ct = default);

    /// <summary>Profissional que saiu se desativa (as guias dele ficam); não se apaga.</summary>
    Task<ResultadoDaAcao> DefinirAtivoAsync(Guid profissionalId, bool ativo, CancellationToken ct = default);
}

/// <summary>
/// Carteirinhas do paciente por convênio, na ficha do paciente em Cadastros. Alterar pede Faturamento.Lancar; ler,
/// Faturamento.Ver. Uma ativa por convênio: incluir ou reativar uma carteirinha desativa a outra ativa do mesmo convênio.
/// </summary>
public interface ICarteirinhasDoPaciente
{
    /// <summary>Todas, inclusive as desativadas (as ativas primeiro, a mais nova antes).</summary>
    Task<IReadOnlyList<ItemDeCarteirinha>> ListarAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Convênios que aceitam carteirinha nova (sem os encerrados).</summary>
    Task<IReadOnlyList<EscolhaDeConvenio>> ConveniosAsync(CancellationToken ct = default);

    Task<ResultadoDaAcao> IncluirAsync(DadosDaCarteirinha dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> AlterarAsync(Guid carteirinhaId, string numero, DateOnly? validade, CancellationToken ct = default);

    /// <summary>Reativar desativa a outra ativa do mesmo convênio do paciente.</summary>
    Task<ResultadoDaAcao> DefinirAtivaAsync(Guid pacienteId, Guid carteirinhaId, bool ativa, CancellationToken ct = default);
}
