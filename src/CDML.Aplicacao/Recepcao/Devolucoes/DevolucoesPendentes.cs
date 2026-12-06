using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>O que falta devolver a um paciente depois de uma troca ou de um ajuste que deixou a conta paga mais barata.</summary>
public sealed record DevolucaoPendente(Guid TituloId, string Paciente, string Referente, decimal Valor)
{
    /// <summary>O comprovante do balcão em que a devolução se registra; nulo quando a conta não foi recebida no balcão.</summary>
    public Guid? RecebimentoId { get; init; }

    public DateOnly? DiaDoRecebimento { get; init; }
}

public interface IDevolucoesPendentes
{
    /// <summary>Recepcao.ReceberNoBalcao ou Financeiro.Ver. As pendências "a devolver", da conta mais antiga para a mais nova.</summary>
    Task<IReadOnlyList<DevolucaoPendente>> ListarAsync(CancellationToken ct = default);
}

/// <summary>
/// v114 (dono, 05/12/2026): a pendência "a devolver" num lugar só. Nada se devolve sozinho: a troca marca na conta, a devolução
/// lançada no caixa baixa (e a devolução desfeita volta a marcar). Tudo sem salvar: entra no ato de quem chama.
/// </summary>
public sealed class ServicoDasDevolucoesPendentes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IDevolucoesPendentes
{
    private const string AcaoDaBaixaPelaSaida = "titulo.a-devolver.saida";

    public async Task<IReadOnlyList<DevolucaoPendente>> ListarAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver)) ExigirLeitura(PermissoesDaRecepcao.ReceberNoBalcao);
        var contas = await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.ADevolver != null && t.CanceladoEm == null).OrderBy(t => t.CriadoEm), ct).ConfigureAwait(false);
        var lista = new List<DevolucaoPendente>(contas.Count);
        foreach (var t in contas)
        {
            // O recebimento estornado por fora do balcão tira o que havia para devolver: nunca mais do que está recebido.
            var valor = Math.Min(t.ADevolver ?? 0m, t.Parcelas.Sum(p => p.ValorBaixado));
            if (valor <= 0) continue;
            var contraparte = t.ContraparteId;
            var paciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == contraparte).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "Paciente";
            var tituloId = t.Id;
            var recibo = await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.TituloId == tituloId && r.EstornadoEm == null)
                .OrderByDescending(r => r.RecebidoEm).Select(r => new { r.Id, r.Data }), ct).ConfigureAwait(false);
            lista.Add(new DevolucaoPendente(t.Id, paciente, t.Descricao, valor) { RecebimentoId = recibo?.Id, DiaDoRecebimento = recibo?.Data });
        }

        return lista;
    }

    /// <summary>O que falta devolver por atendimento (a consulta e o extra somados): o selo "Devolver R$ X" da linha do dia.</summary>
    public static async Task<Dictionary<Guid, decimal>> PorAtendimentoAsync(IDadosDoFinanceiro dados, IReadOnlyList<Guid> agendamentos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var chaves = agendamentos.SelectMany(id => new[] { (Chave: ServicoDoBalcao.ChaveDoAtendimento(id), Id: id), (Chave: ServicoDoBalcao.ChaveDoExtra(id), Id: id) })
            .ToDictionary(x => x.Chave, x => x.Id);
        var lista = chaves.Keys.ToList();
        var contas = await dados.ListarAsync(dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem != null && lista.Contains(t.ChaveDeOrigem) && t.ADevolver != null && t.CanceladoEm == null), ct)
            .ConfigureAwait(false);
        return contas.GroupBy(t => chaves[t.ChaveDeOrigem!])
            .Select(g => (g.Key, Valor: g.Sum(t => Math.Min(t.ADevolver ?? 0m, t.Parcelas.Sum(p => p.ValorBaixado))))).Where(x => x.Valor > 0).ToDictionary(x => x.Key, x => x.Valor);
    }

    /// <summary>A conta passou a valer <paramref name="valorCerto"/>: marca o que foi recebido a mais e ainda não saiu do caixa.</summary>
    public static async Task MarcarSemSalvarAsync(IDadosDoFinanceiro dados, Titulo titulo, Guid agendamentoId, decimal valorCerto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(titulo);
        var aMais = titulo.Parcelas.Sum(p => p.ValorBaixado) - valorCerto;
        if (aMais > 0) aMais -= await DevolvidoPorSaidaAsync(dados, titulo, agendamentoId, ct).ConfigureAwait(false);
        titulo.MarcarADevolver(Math.Max(0m, aMais));
    }

    /// <summary>
    /// O que já voltou DESTA conta por "Lançar saída" ligada ao atendimento (a devolução pelo recibo já desce a conta): o que a saída
    /// baixou da pendência dela. A parte de uma saída que não baixou pendência nenhuma (lançada antes da troca) vale só para a conta
    /// da consulta, para não ser descontada duas vezes.
    /// </summary>
    internal static async Task<decimal> DevolvidoPorSaidaAsync(IDadosDoFinanceiro dados, Titulo titulo, Guid agendamentoId, CancellationToken ct)
    {
        var ids = (await dados.ListarAsync(dados.Ler<RegistroDeAuditoria>().Where(r => r.Acao == RepasseDaTroca.AcaoDaDevolucaoLigada && r.EntidadeId == agendamentoId)
                .Select(r => r.Motivo), ct).ConfigureAwait(false))
            .Select(m => m?.Split('|') is [var id, _] && Guid.TryParseExact(id, "N", out var saida) ? saida : Guid.Empty).Where(id => id != Guid.Empty).ToList();
        if (ids.Count == 0) return 0m;
        var saidas = await dados.ListarAsync(dados.Ler<Movimento>().Where(m => ids.Contains(m.Id) && m.Tipo == TipoDeMovimento.SaidaDoBalcao && m.EstornadoPorId == null)
            .Select(m => new { m.Id, m.Valor }), ct).ConfigureAwait(false);
        var vivas = saidas.Select(s => s.Id).ToList();
        var marcas = (await dados.ListarAsync(dados.Ler<RegistroDeAuditoria>().Where(r => r.Acao == AcaoDaBaixaPelaSaida && r.EntidadeId != null && vivas.Contains(r.EntidadeId.Value))
                .Select(r => r.Motivo), ct).ConfigureAwait(false))
            .Select(Marca).Where(m => m is not null).Select(m => m!.Value).ToList();
        var desta = marcas.Where(m => m.Titulo == titulo.Id).Sum(m => m.Valor);
        var semDono = titulo.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(agendamentoId)
            ? Math.Max(0m, saidas.Sum(s => Math.Abs(s.Valor)) - marcas.Sum(m => m.Valor)) : 0m;
        return desta + semDono;
    }

    private static (Guid Titulo, decimal Valor)? Marca(string? texto) =>
        texto?.Split('|') is [var id, var v] && Guid.TryParseExact(id, "N", out var titulo)
        && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var valor) ? (titulo, valor) : null;

    /// <summary>Estornado o comprovante, a parcela reaberta desce ao valor certo: o que havia a mais deixa de ser devido e de ser "a devolver".</summary>
    public static async Task BaixarPeloEstornoSemSalvarAsync(IDadosDoFinanceiro dados, Titulo titulo, RecebimentoNoBalcao r, DateOnly hoje, Autor autor, DateTimeOffset agora,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(titulo);
        ArgumentNullException.ThrowIfNull(r);
        if (titulo.ADevolver is not { } pendente) return;
        var corte = Math.Min(Math.Min(pendente, r.Total), titulo.AbativelDoValor);
        if (corte <= 0) return;
        // Mês fechado não se reescreve: o ajuste entra no mês de hoje (a mesma regra da devolução de parte).
        var mes = titulo.Competencia;
        var fechado = await dados.ExisteAsync(dados.Ler<FechamentoDeMes>().Where(x => x.Ano == mes.Year && x.Mes == mes.Month && x.ReabertoEm == null), ct).ConfigureAwait(false);
        foreach (var ajuste in titulo.ReduzirParaOValor(titulo.Parcelas.Sum(p => p.Valor) - corte, hoje, fechado ? Titulo.PrimeiroDia(hoje) : mes, ServicoDoBalcao.OrigemDaDevolucaoParcial,
                     r.AgendamentoId, r.MotivoDoEstorno!, autor, agora))
        {
            dados.Adicionar(ajuste);
        }

        titulo.MarcarADevolver(pendente - corte);
    }

    /// <summary>A saída ligada ao atendimento baixa as pendências dele (a da consulta antes da do extra).</summary>
    public static async Task BaixarPelaSaidaSemSalvarAsync(IDadosDoFinanceiro dados, Guid agendamentoId, Guid saidaId, decimal valor, Autor autor, DateTimeOffset agora,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        foreach (var chave in new[] { ServicoDoBalcao.ChaveDoAtendimento(agendamentoId), ServicoDoBalcao.ChaveDoExtra(agendamentoId) })
        {
            if (valor <= 0) break;
            var t = await dados.PrimeiroAsync(dados.Consultar<Titulo>().Where(x => x.ChaveDeOrigem == chave && x.CanceladoEm == null && x.ADevolver != null), ct).ConfigureAwait(false);
            if (t?.ADevolver is not { } pendente) continue;
            var baixa = Math.Min(pendente, valor);
            t.MarcarADevolver(pendente - baixa);
            valor -= baixa;
            dados.Adicionar(RegistroDeAuditoria.Novo(AcaoDaBaixaPelaSaida, nameof(Movimento), saidaId, $"Pendência a devolver baixada pela saída: {Dinheiro.Formatar(baixa)}",
                $"{t.Id:N}|{baixa.ToString(CultureInfo.InvariantCulture)}", autor, agora));
        }
    }

    /// <summary>A saída desfeita volta a marcar o que ela tinha baixado.</summary>
    public static async Task VoltarDaSaidaSemSalvarAsync(IDadosDoFinanceiro dados, Guid saidaId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var marcas = await dados.ListarAsync(dados.Ler<RegistroDeAuditoria>().Where(r => r.Acao == AcaoDaBaixaPelaSaida && r.EntidadeId == saidaId).Select(r => r.Motivo), ct)
            .ConfigureAwait(false);
        foreach (var marca in marcas)
        {
            if (marca?.Split('|') is not [var id, var v] || !Guid.TryParseExact(id, "N", out var tituloId)
                || !decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var valor)) continue;
            var t = await dados.PrimeiroAsync(dados.Consultar<Titulo>().Where(x => x.Id == tituloId && x.CanceladoEm == null), ct).ConfigureAwait(false);
            t?.MarcarADevolver((t.ADevolver ?? 0m) + valor);
        }
    }
}
