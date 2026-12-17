namespace CDML.Aplicacao.Financeiro;

// ═════════════ Conferir antes de fechar o repasse (issue #10) ═════════════

/// <summary>O peso de um item da conferência: o bloqueio impede fechar; o aviso deixa fechar, depois de lido.</summary>
public enum NivelDaConferencia
{
    Ok = 1,
    Aviso = 2,
    Bloqueio = 3,
}

/// <summary>Do que um item da conferência fala: a tela usa para pôr o atalho certo (cadastrar a regra, ver a conta).</summary>
public enum AssuntoDaConferencia
{
    /// <summary>Atendimentos sem regra de repasse: ficam de fora até a regra ser cadastrada.</summary>
    SemRegra = 1,

    /// <summary>Atendimento que entra com repasse zero, ou com valor que entrou zero (base zero).</summary>
    Zerado = 2,

    /// <summary>Repasse maior que o valor que entrou (a base).</summary>
    AcimaDaBase = 3,

    /// <summary>O percentual deste fechamento está muito acima da média do profissional.</summary>
    ForaDaMedia = 4,

    /// <summary>O mesmo atendimento ou guia já em outro fechamento, ou o mesmo paciente e procedimento repetido na mesma data.</summary>
    Duplicidade = 5,

    /// <summary>O período: o mês ainda não terminou, o dia não chegou, a competência do financeiro fechada, já fechado.</summary>
    Periodo = 6,

    /// <summary>O cadastro para pagamento (quem recebe) desativado.</summary>
    CadastroDePagamento = 7,

    /// <summary>Nada a fechar.</summary>
    SemValor = 8,
}

/// <summary>Um item da conferência, já em frase simples.</summary>
public sealed record ItemDaConferencia(NivelDaConferencia Nivel, AssuntoDaConferencia Assunto, string Frase);

/// <summary>
/// A conferência de UM fechamento (do mês ou do dia), antes de fechar: o resumo (totais, quantos atendimentos entram, regras) e a
/// lista do que pede atenção. O fechamento confere de novo no servidor: o bloqueio vira recusa, com a mesma frase.
/// </summary>
/// <param name="Periodo">"dezembro de 2026" ou "16/12/2026".</param>
/// <param name="Base">O que entrou (particular, sessões e guias) sobre o que o repasse foi calculado.</param>
/// <param name="Atendimentos">Atendimentos (particular, sessões e guias) que entram no fechamento.</param>
/// <param name="VencimentoSugerido">O vencimento já preenchido na confirmação (a regra está em <see cref="RegrasDaConferencia.Vencimento"/>).</param>
public sealed record ConferenciaDoRepasse(
    Guid ProfissionalId,
    string Nome,
    string Periodo,
    decimal Total,
    decimal Base,
    int Atendimentos,
    string Regras,
    IReadOnlyList<ItemDaConferencia> Itens,
    DateOnly VencimentoSugerido)
{
    public bool PodeFechar => Itens.All(i => i.Nivel != NivelDaConferencia.Bloqueio);

    public NivelDaConferencia Nivel => Itens.Count == 0 ? NivelDaConferencia.Ok : Itens.Max(i => i.Nivel);

    /// <summary>"Tudo certo para fechar", "Atenção" ou "Não dá para fechar ainda".</summary>
    public string Titulo => Repasses.RegrasDaConferencia.Titulo(Nivel);

    public IEnumerable<ItemDaConferencia> Bloqueios => Itens.Where(i => i.Nivel == NivelDaConferencia.Bloqueio);

    public IEnumerable<ItemDaConferencia> Avisos => Itens.Where(i => i.Nivel == NivelDaConferencia.Aviso);

    /// <summary>v121: só as regras que os atendimentos deste fechamento usaram (a tela mostra em lista curta, não em parágrafo).</summary>
    public IReadOnlyList<RegraUsadaNaConferencia> RegrasUsadas { get; init; } = [];
}

/// <summary>Uma regra usada no fechamento: a quem vale, o valor em texto curto, quantos atendimentos e quanto deu de repasse.</summary>
public sealed record RegraUsadaNaConferencia(string Alcance, string Valor, int Atendimentos, decimal Repasse);
