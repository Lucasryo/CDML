using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Conferir antes de fechar (issue #10): a leitura que a tela mostra no primeiro passo do fechamento guiado (do mês, do dia e do
/// lote) e a mesma conferência de novo no fechamento (<see cref="RecusarNaConferenciaAsync"/>). A regra mora em
/// <see cref="RegrasDaConferencia"/>; aqui só se lê o que ela precisa: a prévia, a média e o que já está em outro fechamento.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    /// <summary>Quantos fechamentos anteriores entram na média do profissional.</summary>
    private const int FechamentosDaMedia = 6;

    public Task<ConferenciaDoRepasse?> ConferirFechamentoAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) =>
        ConferirFechamentoAsync(profissionalId, ano, mes, null, ct);

    public Task<ConferenciaDoRepasse?> ConferirFechamentoDoDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default) =>
        ConferirFechamentoDoDiaAsync(profissionalId, dia, null, ct);

    /// <param name="alcances">No lote: os alcances de todas as regras, lidos uma vez antes do laço (nulo: lê os do profissional).</param>
    private async Task<ConferenciaDoRepasse?> ConferirFechamentoAsync(Guid profissionalId, int ano, int mes, IReadOnlyDictionary<Guid, string>? alcances,
        CancellationToken ct)
    {
        var previa = await CalcularPreviaAsync(profissionalId, ano, mes, ct).ConfigureAwait(false);
        if (previa is null)
        {
            return null;
        }

        var (media, quantos) = await MediaDoPercentualAsync(profissionalId, ano, mes, null, ct).ConfigureAwait(false);
        var entrada = new EntradaDaConferencia(previa.Total, previa.Producao, previa.Guias, SemRegra(previa.DeFora.Concat(previa.ParticularDeFora)))
        {
            JaFechado = previa.Fechamento is { } f ? $"Este mês já foi fechado por {f.FechadoPor} em {DiaEmBrasilia.De(f.FechadoEm):dd/MM/yyyy}." : null,
            Impedimento = previa.Impedimento is { } frase
                ? (frase, FechamentoDeRepasse.ImpedimentoDeData(ano, mes, Hoje) is not null ? AssuntoDaConferencia.Periodo : previa.Total > 0 ? AssuntoDaConferencia.CadastroDePagamento : AssuntoDaConferencia.SemValor)
                : null,
            MediaDoPercentual = media,
            FechamentosNaMedia = quantos,
            JaEmOutroFechamento = previa.Fechamento is null ? await JaEmOutroFechamentoAsync(previa.Producao, previa.Guias, ct).ConfigureAwait(false) : 0,
            ContaEntraEm = await ContaEntraEmAsync(ano, mes, ct).ConfigureAwait(false),
            Alcances = alcances ?? await AlcancesAsync(profissionalId, ct).ConfigureAwait(false),
        };
        return Conferencia(previa.ProfissionalId, previa.Nome, GuardiaoDoPeriodo.NomeDoMes(ano, mes).ToLower(PtBr), previa.RegraEmFrase, entrada, null);
    }

    /// <param name="alcances">No lote: os alcances de todas as regras, lidos uma vez antes do laço (nulo: lê os do profissional).</param>
    private async Task<ConferenciaDoRepasse?> ConferirFechamentoDoDiaAsync(Guid profissionalId, DateOnly dia, IReadOnlyDictionary<Guid, string>? alcances,
        CancellationToken ct)
    {
        var previa = await CalcularPreviaDoDiaAsync(profissionalId, dia, ct).ConfigureAwait(false);
        if (previa is null)
        {
            return null;
        }

        var (media, quantos) = await MediaDoPercentualAsync(profissionalId, dia.Year, dia.Month, dia, ct).ConfigureAwait(false);
        var entrada = new EntradaDaConferencia(previa.Total, previa.AFechar, [], SemRegra(previa.DeFora))
        {
            Impedimento = previa.Impedimento is { } frase
                ? (frase, FechamentoDeRepasse.ImpedimentoDoDia(dia, Hoje) is not null ? AssuntoDaConferencia.Periodo : previa.Total > 0 ? AssuntoDaConferencia.CadastroDePagamento : AssuntoDaConferencia.SemValor)
                : null,
            MediaDoPercentual = media,
            FechamentosNaMedia = quantos,
            JaEmOutroFechamento = await JaEmOutroFechamentoAsync(previa.AFechar, [], ct).ConfigureAwait(false),
            ContaEntraEm = await ContaEntraEmAsync(dia.Year, dia.Month, ct).ConfigureAwait(false),
            Alcances = alcances ?? await AlcancesAsync(profissionalId, ct).ConfigureAwait(false),
        };
        return Conferencia(previa.ProfissionalId, previa.Nome, $"{dia:dd/MM/yyyy}", previa.RegraEmFrase, entrada, dia);
    }

    private ConferenciaDoRepasse Conferencia(Guid id, string nome, string periodo, string regras, EntradaDaConferencia entrada, DateOnly? dia) =>
        new(id, nome, periodo, entrada.Total, RegrasDaConferencia.Base(entrada), RegrasDaConferencia.QuantosEntram(entrada), regras,
            RegrasDaConferencia.Conferir(entrada), RegrasDaConferencia.Vencimento(Hoje, dia))
        {
            RegrasUsadas = RegrasDaConferencia.RegrasUsadas(entrada),
        };

    /// <summary>
    /// A quem vale cada regra do profissional ("Todo o particular", "Particular · Retorno"), para a lista das regras usadas. Nulo:
    /// as regras de todos, para o lote ler uma vez antes do laço (a chave é a regra, então serve a qualquer profissional).
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, string>> AlcancesAsync(Guid? profissionalId, CancellationToken ct)
    {
        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => profissionalId == null || r.ProfissionalId == profissionalId), ct).ConfigureAwait(false);
        return regras.ToDictionary(r => r.Id, r => Alcance(r, convenios));
    }

    /// <summary>
    /// No fechamento (individual e lote, do mês e do dia): o que a conferência bloqueia é recusado aqui de novo, com a mesma frase.
    /// O período, o já fechado e o cadastro desativado já têm a recusa própria antes; aqui entram as das linhas.
    /// </summary>
    private async Task RecusarNaConferenciaAsync(CalculoDeRepasse calculo, CancellationToken ct)
    {
        var entrada = new EntradaDaConferencia(calculo.Total, calculo.Producao, calculo.Linhas, 0)
        {
            JaEmOutroFechamento = await JaEmOutroFechamentoAsync(calculo.Producao, calculo.Linhas, ct).ConfigureAwait(false),
        };
        if (RegrasDaConferencia.Bloqueio(entrada) is { } bloqueio)
        {
            throw new RegraVioladaException(bloqueio.Frase, "conferencia");
        }
    }

    /// <summary>Atendimentos que ficam de fora por falta de regra (guias e particular).</summary>
    private static int SemRegra(IEnumerable<ForaDoRepasse> deFora) =>
        deFora.Where(f => f.MotivoDoParticular == MotivoDoParticularDeFora.SemRegra || (f.MotivoDoParticular is null && !f.DoParticular && f.Motivo == MotivoDeFicarDeFora.SemRegra)).Sum(f => f.Guias);

    /// <summary>
    /// A média do percentual (repasse ÷ o que entrou) dos últimos fechamentos vigentes do profissional, sem o período conferido.
    /// Só os atendimentos e as guias contam; ajuste e abatimento ficam fora da conta.
    /// </summary>
    private async Task<(decimal? Media, int Quantos)> MediaDoPercentualAsync(Guid profissionalId, int ano, int mes, DateOnly? dia, CancellationToken ct)
    {
        var anteriores = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>()
            .Where(f => f.ProfissionalId == profissionalId && f.EstornadoEm == null && !(f.Ano == ano && f.Mes == mes && f.Dia == dia))
            .OrderByDescending(f => f.FechadoEm).Take(FechamentosDaMedia), ct).ConfigureAwait(false);
        var percentuais = anteriores.Select(f =>
            {
                var atendimentos = f.Producao.Where(i => i.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote).ToList();
                var baseDele = atendimentos.Sum(i => i.ValorBase) + f.Itens.Sum(i => i.ValorBase);
                return baseDele > 0 ? (atendimentos.Sum(i => i.Valor) + f.Itens.Sum(i => i.Valor)) / baseDele * 100m : (decimal?)null;
            })
            .Where(p => p is not null).Select(p => p!.Value).ToList();
        return percentuais.Count == 0 ? (null, 0) : (percentuais.Average(), percentuais.Count);
    }

    /// <summary>Quantas das linhas que vão entrar já estão em outro fechamento vigente (a chave do atendimento ou a guia).</summary>
    private async Task<int> JaEmOutroFechamentoAsync(IReadOnlyList<LinhaDaProducao> producao, IReadOnlyList<LinhaDeRepasse> guias, CancellationToken ct)
    {
        var chaves = RegrasDaConferencia.Atendimentos(producao).Select(l => l.ChaveDeOrigem).Distinct().ToList();
        var guiaIds = guias.Select(g => g.GuiaId).Distinct().ToList();
        var noParticular = chaves.Count == 0
            ? 0
            : (await Dados.ListarAsync(
                from item in Dados.Ler<ItemDaProducaoNoFechamento>()
                join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
                where chaves.Contains(item.ChaveDeOrigem) && item.EstornadoEm == null && f.EstornadoEm == null
                select item.ChaveDeOrigem, ct).ConfigureAwait(false)).Distinct().Count();
        var nasGuias = guiaIds.Count == 0
            ? 0
            : (await Dados.ListarAsync(Dados.Ler<ItemDoFechamentoDeRepasse>().Where(i => guiaIds.Contains(i.GuiaId) && i.EstornadoEm == null).Select(i => i.GuiaId), ct)
                .ConfigureAwait(false)).Distinct().Count();
        return noParticular + nasGuias;
    }

    /// <summary>O mês em que a conta entra quando o do repasse já foi fechado no financeiro; nulo quando é o próprio mês.</summary>
    private async Task<string?> ContaEntraEmAsync(int ano, int mes, CancellationToken ct)
    {
        try
        {
            await ConferirPeriodoAsync(new DateOnly(ano, mes, 1), "mes", ct).ConfigureAwait(false);
            return null;
        }
        catch (PeriodoFechadoException)
        {
            return GuardiaoDoPeriodo.NomeDoMes(Hoje.Year, Hoje.Month).ToLower(PtBr);
        }
    }
}
