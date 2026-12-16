using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// v118 (A1): o repasse na correção do médico. Repasse fechado é fechado: o que o médico errado recebeu por este atendimento sai
/// como ajuste no próximo repasse dele; o certo recebe pelo cálculo de sempre (o repasse aberto lê o médico do agendamento).
/// A trilha liga cada ajuste ao atendimento: corrigir de volta devolve o ajuste, sem pagar nem tirar duas vezes.
/// </summary>
public static class RepasseDaCorrecao
{
    public const string Acao = "repasse.ajuste.correcao";

    public static async Task<string?> AcertarAsync(IDadosDoFinanceiro dados, Agendamento a, CorrecaoDoAtendimento c, string nomeDe, string nomePara, bool gravar,
        DateOnly hoje, Autor autor, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(c);
        var ajustes = await AjustesAsync(dados, a.Id, ct).ConfigureAwait(false);
        var (id, de) = (a.Id, c.ProfissionalDe);
        var fechado = (await dados.ListarAsync(
            from item in dados.Ler<ItemDaProducaoNoFechamento>()
            join f in dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
            where item.AgendamentoId == id && f.ProfissionalId == de && item.EstornadoEm == null && f.EstornadoEm == null
            select item.Valor, ct).ConfigureAwait(false)).Sum();
        var sai = fechado + ajustes.Where(x => x.ProfissionalId == de).Sum(x => x.Valor);
        var volta = -ajustes.Where(x => x.ProfissionalId == c.ProfissionalPara).Sum(x => x.Valor);
        var frases = new List<string>();
        foreach (var (profissional, nome, valor) in new[] { (de, nomeDe, -sai), (c.ProfissionalPara, nomePara, volta) })
        {
            if (valor == 0) continue;
            var (ano, mes) = await RepasseDaTroca.CompetenciaAbertaAsync(dados, profissional, hoje, ct).ConfigureAwait(false);
            frases.Add($"Repasse de {nome} já fechado: {(valor > 0 ? "+" : "−")}{Dinheiro.Formatar(Math.Abs(valor))} como ajuste em {mes:00}/{ano}.");
            if (!gravar) continue;
            var ajuste = await RepasseDaTroca.AjustarAsync(dados, profissional, valor, $"{Origem(a)}: de {nomeDe} para {nomePara}", hoje, autor, agora, ct)
                .ConfigureAwait(false);
            dados.Adicionar(RegistroDeAuditoria.Novo(Acao, nameof(Agendamento), a.Id,
                $"Repasse de {nome}: ajuste de {Dinheiro.Formatar(valor)} em {mes:00}/{ano}", ajuste.Id.ToString("N"), autor, agora));
        }

        return frases.Count == 0 ? null : string.Join(" ", frases);
    }

    /// <summary>
    /// Os atendimentos cujo repasse fechado deste profissional já voltou por correção: o estorno do recebimento não os abate de novo.
    /// </summary>
    public static async Task<HashSet<Guid>> JaRetiradosAsync(IDadosDoFinanceiro dados, Guid profissionalId, IReadOnlyCollection<Guid> atendimentos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var retirados = new HashSet<Guid>();
        if (atendimentos.Count == 0) return retirados;
        var marcados = await dados.ListarAsync(dados.Ler<RegistroDeAuditoria>().Where(x => x.Acao == Acao && x.EntidadeId != null && atendimentos.Contains(x.EntidadeId.Value))
            .Select(x => x.EntidadeId!.Value), ct).ConfigureAwait(false);
        foreach (var id in marcados.Distinct())
        {
            if ((await AjustesAsync(dados, id, ct).ConfigureAwait(false)).Where(x => x.ProfissionalId == profissionalId).Sum(x => x.Valor) < 0) retirados.Add(id);
        }

        return retirados;
    }

    /// <summary>
    /// v120: os fechamentos (que não este) que já descontaram, por correção do médico, um atendimento pago neste. Só conta o
    /// desconto que sobra: ida e volta que se anulam não seguram a reabertura.
    /// </summary>
    public static async Task<List<Guid>> FechamentosQueAbateramAsync(IDadosDoFinanceiro dados, FechamentoDeRepasse fechamento, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(fechamento);
        var abateram = new List<Guid>();
        foreach (var atendimento in Atendimentos(fechamento))
        {
            var (ajustes, emFechamento) = await DoProfissionalAsync(dados, atendimento, fechamento, ct).ConfigureAwait(false);
            var fechados = ajustes.Where(x => emFechamento.ContainsKey(x.ChaveDeOrigem)).ToList();
            if (fechados.Sum(x => x.Valor) != 0)
            {
                abateram.AddRange(fechados.Select(x => emFechamento[x.ChaveDeOrigem]));
            }
        }

        return abateram;
    }

    /// <summary>
    /// v120: ao reabrir o fechamento, o desconto da correção que ainda não entrou em fechamento nenhum deixa de valer (o item volta a
    /// não estar pago). Se parte do atendimento continua paga em outro fechamento e ele é de outro médico, o desconto é refeito só
    /// sobre essa parte. Sem salvar (no mesmo salvamento da reabertura).
    /// </summary>
    public static async Task AcertarNaReaberturaAsync(IDadosDoFinanceiro dados, FechamentoDeRepasse fechamento, DateOnly hoje, Autor autor, DateTimeOffset agora, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(fechamento);
        var (de, este) = (fechamento.ProfissionalId, fechamento.Id);
        foreach (var atendimento in Atendimentos(fechamento))
        {
            var (ajustes, emFechamento) = await DoProfissionalAsync(dados, atendimento, fechamento, ct).ConfigureAwait(false);
            var soltos = ajustes.Where(x => !emFechamento.ContainsKey(x.ChaveDeOrigem)).Select(x => x.Id).ToList();
            if (soltos.Count == 0) continue;
            foreach (var ajuste in await dados.ListarAsync(dados.Consultar<AjusteDeRepasse>().Where(x => soltos.Contains(x.Id)), ct).ConfigureAwait(false))
            {
                ajuste.Cancelar("O fechamento que pagou o atendimento foi reaberto", autor, agora);
                dados.Adicionar(RegistroDeAuditoria.Novo("repasse.ajuste.cancelado", nameof(AjusteDeRepasse), ajuste.Id,
                    $"Ajuste de {Dinheiro.Formatar(ajuste.Valor)} cancelado", ajuste.MotivoDoCancelamento, autor, agora));
            }

            var a = await dados.PrimeiroAsync(dados.Ler<Agendamento>().Where(x => x.Id == atendimento), ct).ConfigureAwait(false);
            if (a is null || a.ProfissionalId == de) continue;
            var resta = (await dados.ListarAsync(
                from item in dados.Ler<ItemDaProducaoNoFechamento>()
                join f in dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
                where item.AgendamentoId == atendimento && f.ProfissionalId == de && f.Id != este && item.EstornadoEm == null && f.EstornadoEm == null
                    && (item.Origem == OrigemDaProducao.Particular || item.Origem == OrigemDaProducao.SessaoDePacote || item.Origem == OrigemDaProducao.EstornoDoParticular)
                select item.Valor, ct).ConfigureAwait(false)).Sum();
            if (resta <= 0) continue;
            var novo = await RepasseDaTroca.AjustarAsync(dados, de, -resta, $"{Origem(a)}: atendimento de outro profissional", hoje, autor, agora, ct).ConfigureAwait(false);
            dados.Adicionar(RegistroDeAuditoria.Novo(Acao, nameof(Agendamento), a.Id, $"Repasse: ajuste de {Dinheiro.Formatar(-resta)} refeito na reabertura", novo.Id.ToString("N"), autor, agora));
        }
    }

    private static List<Guid> Atendimentos(FechamentoDeRepasse f) => f.Producao.Select(i => i.AgendamentoId).OfType<Guid>().Distinct().ToList();

    /// <summary>Os ajustes de correção do profissional deste fechamento, e em que outro fechamento que vale cada um já entrou.</summary>
    private static async Task<(List<AjusteDeRepasse> Ajustes, Dictionary<string, Guid> EmFechamento)> DoProfissionalAsync(IDadosDoFinanceiro dados, Guid agendamentoId,
        FechamentoDeRepasse fechamento, CancellationToken ct)
    {
        var ajustes = (await AjustesAsync(dados, agendamentoId, ct).ConfigureAwait(false)).Where(x => x.ProfissionalId == fechamento.ProfissionalId).ToList();
        if (ajustes.Count == 0) return (ajustes, []);
        var (chaves, este) = (ajustes.Select(x => x.ChaveDeOrigem).ToList(), fechamento.Id);
        var emFechamento = (await dados.ListarAsync(
            from item in dados.Ler<ItemDaProducaoNoFechamento>()
            join f in dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
            where chaves.Contains(item.ChaveDeOrigem) && item.EstornadoEm == null && f.EstornadoEm == null && f.Id != este
            select new { item.ChaveDeOrigem, f.Id }, ct).ConfigureAwait(false)).ToDictionary(x => x.ChaveDeOrigem, x => x.Id, StringComparer.Ordinal);
        return (ajustes, emFechamento);
    }

    private static string Origem(Agendamento a) => $"Correção do atendimento de {a.Data:dd/MM/yyyy}";

    private static async Task<List<AjusteDeRepasse>> AjustesAsync(IDadosDoFinanceiro dados, Guid agendamentoId, CancellationToken ct)
    {
        var ids = (await dados.ListarAsync(dados.Ler<RegistroDeAuditoria>().Where(x => x.Acao == Acao && x.EntidadeId == agendamentoId).Select(x => x.Motivo), ct)
            .ConfigureAwait(false)).Select(m => Guid.TryParseExact(m, "N", out var g) ? g : Guid.Empty).ToList();
        return ids.Count == 0 ? []
            : await dados.ListarAsync(dados.Ler<AjusteDeRepasse>().Where(x => ids.Contains(x.Id) && x.CanceladoEm == null), ct).ConfigureAwait(false);
    }
}
