using CDML.Aplicacao.Financeiro.Particular;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v114 (decisão do Chefe, 05/12/2026): na troca de tabela, o extra da recepção e os procedimentos já marcados seguem a tabela
/// nova, pela mesma regra do dinheiro da consulta: em aberto, o valor muda; já recebido, a diferença fica a receber ou a devolver.
/// Item sem preço na tabela nova mantém o valor; item com valor combinado (fora da tabela) não muda. Nada é recusado.
/// </summary>
public sealed partial class ServicoDaTrocaDeAtendimento
{
    private const string OrigemDoExtra = "Troca de tabela (extra)";

    /// <summary>Os itens que a troca mexe, calculados sem gravar; <see cref="AplicarOsItensAsync"/> grava.</summary>
    /// <param name="NaConsulta">Quanto muda a soma dos procedimentos que está na conta da consulta.</param>
    /// <param name="NoExtra">Quanto muda a conta do extra.</param>
    private sealed record ItensDaTroca(IReadOnlyList<ItemNaTroca> Linhas, IReadOnlyList<(ProcedimentoNoAtendimento Item, PrecoDoParticular Preco)> Mudam,
        decimal NaConsulta, decimal NoExtra, Titulo? Extra);

    /// <summary>
    /// A prévia (ou o ato, com <paramref name="gravar"/>) dos itens na tabela nova, sem a conta da consulta: para a troca que não passa
    /// pelo acerto dela (coberta por pacote, ou que envolve operadora). <paramref name="tabela"/> nula: a do particular.
    /// </summary>
    internal async Task<(IReadOnlyList<ItemNaTroca> Itens, string? Frase)> AcertarOsItensAsync(Agendamento a, Guid? tabela, string nomeDaTabela, string motivo, bool gravar,
        CancellationToken ct)
    {
        var itens = await ItensNaTabelaAsync(a, tabela, nomeDaTabela, osDaConsulta: false, gravar, ct).ConfigureAwait(false);
        return (itens.Linhas, await AplicarOsItensAsync(a, itens, null, motivo, gravar, ct).ConfigureAwait(false));
    }

    private async Task<ItensDaTroca> ItensNaTabelaAsync(Agendamento a, Guid? tabela, string nomeDaTabela, bool osDaConsulta, bool gravar, CancellationToken ct)
    {
        var id = a.Id;
        var consulta = gravar ? Dados.Consultar<ProcedimentoNoAtendimento>() : Dados.Ler<ProcedimentoNoAtendimento>();
        var itens = await Dados.ListarAsync(consulta.Where(p => p.AgendamentoId == id && p.Ativo).OrderBy(p => p.MarcadoEm), ct).ConfigureAwait(false);
        var chave = ServicoDoBalcao.ChaveDoExtra(id);
        var extra = await Dados.PrimeiroAsync((gravar ? Dados.Consultar<Titulo>() : Dados.Ler<Titulo>()).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct)
            .ConfigureAwait(false);
        if (itens.Count == 0) return new ItensDaTroca([], [], 0m, 0m, extra);

        // Onde cada item foi cobrado está gravado nele (NoExtra). Só o que é anterior a isso (nulo) se deduz: o que o extra tem além
        // dos itens já ligados a ele, dos mais novos para trás.
        var sobra = (extra?.ValorTotal ?? 0m) - itens.Where(p => p.NoExtra == true || p.AcrescentadoNaRecepcao).Sum(p => p.Valor);
        var doExtra = new HashSet<Guid>();
        foreach (var p in itens.Where(p => p.NoExtra == null && !p.AcrescentadoNaRecepcao).OrderByDescending(p => p.MarcadoEm))
        {
            if (p.Valor > sobra) break;
            doExtra.Add(p.Id);
            sobra -= p.Valor;
        }

        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>(), ct).ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo), ct).ConfigureAwait(false);
        var linhas = new List<ItemNaTroca>();
        var mudam = new List<(ProcedimentoNoAtendimento, PrecoDoParticular)>();
        decimal naConsulta = 0m, noExtra = 0m;
        foreach (var p in itens)
        {
            var noExtraDoItem = p.NoExtra ?? (p.AcrescentadoNaRecepcao || doExtra.Contains(p.Id));
            if (!noExtraDoItem && !osDaConsulta) continue;
            var nome = p.Quantidade > 1 ? $"{p.Descricao} × {p.Quantidade}" : p.Descricao;
            if (p.MotivoDoValor is not null)
            {
                linhas.Add(new ItemNaTroca(nome, p.Valor, p.Valor, "valor combinado: não muda"));
                continue;
            }

            var preco = await PrecoDoItemAsync(a, p, tabela, precos, tipos, ct).ConfigureAwait(false);
            if (preco is null)
            {
                linhas.Add(new ItemNaTroca(nome, p.Valor, p.Valor, $"sem preço {NaTabela(nomeDaTabela)}: fica {Moeda(p.Valor)}"));
                continue;
            }

            var novo = RegrasDosProcedimentos.Valor(preco.Valor, p.Quantidade);
            linhas.Add(new ItemNaTroca(nome, p.Valor, novo, null));
            if (novo == p.Valor) continue;
            mudam.Add((p, preco));
            if (noExtraDoItem) noExtra += novo - p.Valor;
            else naConsulta += novo - p.Valor;
        }

        return new ItensDaTroca(linhas, mudam, naConsulta, noExtra, extra);
    }

    /// <summary>"na tabela de Assistência X" a partir de "A tabela do particular" ou do nome do convênio.</summary>
    private static string NaTabela(string nome) => nome == "A tabela do particular" ? "na tabela do particular" : $"na tabela de {nome}";

    /// <summary>O preço do item na tabela: o do serviço com o mesmo nome; senão, o do procedimento com o mesmo código.</summary>
    private async Task<PrecoDoParticular?> PrecoDoItemAsync(Agendamento a, ProcedimentoNoAtendimento p, Guid? tabela, IReadOnlyList<PrecoDoParticular> precos,
        IReadOnlyList<TipoDeAtendimentoDaAgenda> tipos, CancellationToken ct)
    {
        if (tipos.FirstOrDefault(t => t.Nome == p.Descricao) is { } t
            && await ContaDoAgendamento.PrecoPeloCatalogoAsync(Dados, precos.Where(x => x.Tipo == t.Natureza).ToList(), t.Natureza, t.CodigoDoProcedimento, a.ProfissionalId,
                a.Data, t.Id, tabela, ct).ConfigureAwait(false) is { } doServico)
        {
            return doServico;
        }

        if (p.Codigo is null) return null;
        var natureza = precos.FirstOrDefault(x => x.Id == p.PrecoDoParticularId)?.Tipo;
        return RegrasDosProcedimentos.Opcoes(precos, a.ProfissionalId, a.Data, tabela).Where(x => x.CodigoDoProcedimento == p.Codigo)
            .OrderByDescending(x => x.Tipo == natureza).FirstOrDefault();
    }

    /// <summary>Grava (com <paramref name="gravar"/>) os itens e o extra; devolve a frase do dinheiro do extra, nula quando ele não muda.</summary>
    private async Task<string?> AplicarOsItensAsync(Agendamento a, ItensDaTroca itens, Titulo? principal, string motivo, bool gravar, CancellationToken ct)
    {
        if (itens.Mudam.Count == 0) return null;
        if (gravar)
        {
            foreach (var (item, preco) in itens.Mudam) item.PassarParaATabela(preco);
            var resumo = string.Join("; ", itens.Linhas.Where(l => l.De != l.Para).Select(l => $"{l.Descricao}: de {Moeda(l.De)} para {Moeda(l.Para)}"));
            resumo = $"Procedimentos do atendimento na tabela nova: {resumo}";
            if (resumo.Length > 2000) resumo = resumo[..2000];
            // Na conta da consulta (quando há) esta trilha conta como valor combinado: o ProcedimentosACobrar não cobra a diferença de novo.
            Auditar(ProcedimentosACobrar.AcaoDosItensNaTabela, principal is null ? nameof(Agendamento) : nameof(Titulo), principal?.Id ?? a.Id, resumo, motivo);
        }

        if (itens.NoExtra == 0 || itens.Extra is not { } extra) return null;
        // O recebido não se abate: depois de uma troca mais barata a conta paga fica acima do que vale. A base é a conta menos o que
        // está a devolver e o que já voltou por saída; o que ela tem além dos itens (ajuste à mão) continua nela.
        var total = Math.Max(0m, extra.ValorTotal - (extra.ADevolver ?? 0m)
            - await ServicoDasDevolucoesPendentes.DevolvidoPorSaidaAsync(Dados, extra, a.Id, ct).ConfigureAwait(false));
        var p = await AcertarAsync(a, extra, Math.Max(0m, total + itens.NoExtra), $"{OrigemDaTabela}: {motivo}", OrigemDoExtra, gravar, ct, new Pacotes(null, null))
            .ConfigureAwait(false);
        var frase = $"Extra: de {Moeda(total)} para {Moeda(p.ValorPara ?? 0m)}";
        return p.ADevolver > 0 ? $"{frase}; já recebido {Moeda(p.Pago)}: devolver {Moeda(p.ADevolver)} ao paciente (nada é devolvido sozinho)."
            : p.Pago > 0 && p.AReceber > 0 ? $"{frase}; falta receber {Moeda(p.AReceber)}."
            : $"{frase}.";
    }
}
