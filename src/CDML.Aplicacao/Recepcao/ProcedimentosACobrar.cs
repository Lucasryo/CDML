using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v105 (defeito na produção, 02/12/2026): a finalização lançava "extra" pela diferença entre a tabela e a conta do atendimento.
/// Com a conta ajustada pela gerência (250 baixado para 150, retorno) e paga, nascia um extra de R$ 100 sem procedimento nenhum.
/// A regra agora mora aqui, uma só para a finalização e para o balcão:
/// <list type="bullet">
/// <item>o que se cobra a mais é só a soma dos procedimentos ATIVOS marcados no atendimento que ainda não estão cobrados; nunca
/// a diferença de tabela;</item>
/// <item>o valor combinado da conta manda: o procedimento marcado antes da conta nascer ou antes do último ajuste dela (ajuste da
/// gerência, troca de tipo, valor fora da tabela no balcão, troca de tabela) já está no valor combinado;</item>
/// <item>o que já foi cobrado (ajuste "Procedimentos do atendimento" na conta, a conta do extra) não se cobra de novo;</item>
/// <item>sem procedimento a cobrar, nada nasce.</item>
/// </list>
/// </summary>
public static class ProcedimentosACobrar
{
    /// <summary>A origem do ajuste que soma procedimentos à conta do atendimento (o registro do que já foi cobrado).</summary>
    public const string Origem = "Procedimentos do atendimento";

    /// <summary>O resumo da trilha de quando a conta crescia sem o ajuste (antes da v105): vale como o último valor combinado.</summary>
    internal const string ResumoAntigo = "Procedimentos do atendimento somados";

    /// <summary>v114: a trilha da troca de tabela que reprecificou os procedimentos; vale como o último valor combinado da conta.</summary>
    internal const string AcaoDosItensNaTabela = "recepcao.procedimentos-na-tabela";

    /// <summary>O que falta cobrar e de quais procedimentos.</summary>
    public sealed record Falta(decimal Valor, IReadOnlyList<string> Itens, IReadOnlyList<Guid> Ids)
    {
        public string Frase => string.Join(", ", Itens);
    }

    /// <summary>O que dos procedimentos ativos ainda não está cobrado na conta do atendimento nem na do extra; nulo quando nada.</summary>
    public static async Task<Falta?> CalcularAsync(IDadosDoFinanceiro dados, Guid agendamentoId, Titulo principal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(principal);
        var procedimentos = await dados.ListarAsync(dados.Ler<ProcedimentoNoAtendimento>().Where(p => p.AgendamentoId == agendamentoId && p.Ativo)
            .OrderBy(p => p.MarcadoEm).Select(p => new { p.Id, p.Descricao, p.Valor, p.MarcadoEm, p.NoExtra }), ct).ConfigureAwait(false);
        if (procedimentos.Count == 0) return null;

        var chaveDoExtra = ServicoDoBalcao.ChaveDoExtra(agendamentoId);
        var extra = await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chaveDoExtra && t.CanceladoEm == null), ct).ConfigureAwait(false);
        var ajustes = await dados.ListarAsync(dados.Ler<AjusteDeValorDoTitulo>().Where(x => x.TituloId == principal.Id || (extra != null && x.TituloId == extra.Id))
            .Select(x => new { x.TituloId, x.Origem, x.Valor, x.FeitoEm }), ct).ConfigureAwait(false);
        var antigos = await dados.ListarAsync(dados.Ler<RegistroDeAuditoria>()
            .Where(r => r.EntidadeId == principal.Id && (r.Acao == AcaoDosItensNaTabela || (r.Acao == "titulo.valor" && r.Resumo.StartsWith(ResumoAntigo))))
            .Select(r => r.Momento), ct).ConfigureAwait(false);

        // O último valor combinado da conta: a criação, o último ajuste que não é de procedimento, ou a soma antiga (sem ajuste).
        var combinado = ajustes.Where(x => x.TituloId == principal.Id && x.Origem != Origem).Select(x => x.FeitoEm).Concat(antigos).Append(principal.CriadoEm).Max();
        var depois = procedimentos.Where(p => p.MarcadoEm >= combinado).ToList();
        if (depois.Count == 0) return null;
        // O já cobrado depois do último valor combinado: o que somou na conta e no extra. O extra nascido ANTES do combinado cobrou
        // procedimentos de antes (que não estão em "depois"): conta só o que cresceu nele depois.
        var cobrado = ajustes.Where(x => x.TituloId == principal.Id && x.Origem == Origem && x.FeitoEm >= combinado).Sum(x => x.Valor)
            + (extra is null ? 0m : extra.CriadoEm >= combinado ? extra.ValorTotal : ajustes.Where(x => x.TituloId == extra.Id && x.Origem == Origem && x.FeitoEm >= combinado).Sum(x => x.Valor));
        var falta = depois.Sum(p => p.Valor) - cobrado;
        if (falta <= 0) return null;
        // Quais entram nesta cobrança, para o vínculo no item: os ainda sem destino, dos mais novos para trás, até o que falta.
        var (ids, resta) = (new List<Guid>(), falta);
        foreach (var p in depois.Where(p => p.NoExtra == null).Reverse())
        {
            if (p.Valor > resta) break;
            ids.Add(p.Id);
            resta -= p.Valor;
        }

        return new Falta(falta, depois.Select(p => p.Descricao).ToList(), ids);
    }

    /// <summary>
    /// v114: grava no item em que conta ele foi cobrado (a do extra ou a da consulta), para a troca de tabela não deduzir pelo valor.
    /// <paramref name="ids"/> nulo: todos os ainda sem destino (a conta nasce com eles). Quem chama salva.
    /// </summary>
    public static async Task MarcarOndeAsync(IDadosDoFinanceiro dados, Guid agendamentoId, IReadOnlyList<Guid>? ids, bool noExtra, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var itens = await dados.ListarAsync(dados.Consultar<ProcedimentoNoAtendimento>().Where(p => p.AgendamentoId == agendamentoId && p.Ativo && p.NoExtra == null), ct)
            .ConfigureAwait(false);
        foreach (var p in itens.Where(p => ids is null || ids.Contains(p.Id))) p.CobradoNoExtra(noExtra);
    }

    /// <summary>O motivo da limpeza única dos extras sem procedimento (o defeito de 02/12/2026).</summary>
    public const string MotivoDoExtraSemProcedimento = "Extra lançado por erro na finalização (sem procedimento)";

    /// <summary>
    /// v105 (dono, 02/12/2026: "corrija e já coloque nessa versão"): a limpeza dos extras lançados pela diferença de tabela. Cancela,
    /// com o motivo e a trilha, a conta do extra ainda viva SEM procedimento ativo no atendimento e sem nada recebido; nunca toca no
    /// extra com pagamento, no que tem procedimento nem no de mês fechado. Idempotente: o cancelado (por ela ou à mão) não volta à lista.
    /// </summary>
    /// <returns>Quantas cancelou.</returns>
    public static async Task<int> CancelarExtrasSemProcedimentoAsync(IDadosDoFinanceiro dados, Autor autor, DateTimeOffset agora, ContaDoAgendamento.Trilha auditar,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(auditar);
        var extras = await dados.ListarAsync(dados.Consultar<Titulo>()
            .Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && t.ChaveDeOrigem.StartsWith("atendimento:") && t.ChaveDeOrigem.EndsWith(":extra")), ct)
            .ConfigureAwait(false);
        var canceladas = 0;
        foreach (var t in extras)
        {
            var partes = t.ChaveDeOrigem!.Split(':');
            if (partes.Length != 3 || !Guid.TryParseExact(partes[1], "N", out var agendamentoId)) continue;
            if (t.Parcelas.Any(p => p.ValorBaixado != 0)) continue;
            if (await dados.ExisteAsync(dados.Ler<ProcedimentoNoAtendimento>().Where(p => p.AgendamentoId == agendamentoId && p.Ativo), ct).ConfigureAwait(false)) continue;
            // Mês fechado não muda (o cancelamento à mão confere o período): o extra antigo de mês fechado fica para o financeiro.
            var c = t.Competencia;
            if (await dados.ExisteAsync(dados.Ler<FechamentoDeMes>().Where(f => f.Ano == c.Year && f.Mes == c.Month && f.ReabertoEm == null), ct).ConfigureAwait(false)) continue;

            t.Cancelar(MotivoDoExtraSemProcedimento, autor, agora);
            t.LiberarChaveDeOrigem();
            auditar("titulo.cancelado", nameof(Titulo), t.Id,
                $"Conta do extra cancelada na limpeza (nenhum procedimento no atendimento): {t.Descricao}, {Dinheiro.Formatar(t.ValorTotal)}", MotivoDoExtraSemProcedimento);
            canceladas++;
        }

        if (canceladas > 0) await dados.SalvarAsync(ct).ConfigureAwait(false);
        return canceladas;
    }
}
