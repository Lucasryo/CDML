using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>
/// Cancelar o pacote com a devolução do valor (dono, 25/11/2026). A conta mora em <see cref="ContaDoCancelamento"/>; aqui: quem pode,
/// o estorno dos pagamentos (o mesmo estorno de Contas a receber, conta a conta), a conta a receber que desce ao retido mais o usado
/// ainda devido, os horários desmarcados e a trilha, tudo num salvamento.
/// </summary>
public sealed partial class ServicoDePacotes
{
    public const string OrigemDoAjuste = "Cancelamento do pacote";
    public const string ObservacaoDoRetido = "Retido no cancelamento do pacote";

    private sealed record Montagem(PacoteDoPaciente Pacote, Titulo Titulo, List<Movimento> Baixas, ContaDoCancelamento Conta, List<Agendamento> ADesmarcar, string Paciente);

    public Task<Resultado<CancelamentoPrevisto>> PreverCancelamentoAsync(Guid pacoteId, CancellationToken ct = default) =>
        ExecutarAsync(PodeVerOCancelamento(), async () =>
        {
            var m = await MontarAsync(pacoteId, rastrear: false, ct).ConfigureAwait(false);
            var pagamentos = await PagamentosAsync(m.Baixas, ct).ConfigureAwait(false);
            var desmarcar = new List<SessaoADesmarcar>();
            foreach (var a in m.ADesmarcar)
            {
                desmarcar.Add(new SessaoADesmarcar(a.Id, a.Data, a.Inicio, await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, a.ProfissionalId, ct).ConfigureAwait(false)));
            }

            var p = m.Pacote;
            return new CancelamentoPrevisto(p.Id, m.Paciente, p.Nome, p.Sessoes, m.Conta.Usadas, p.Preco, m.Conta.PorSessao, m.Conta.Pago, m.Conta.Usado,
                m.Conta.ADevolver, m.Conta.AindaDevido, pagamentos, desmarcar, p.CancelamentoPedido ? p.CancelamentoPedidoPorNome : null,
                p.CancelamentoPedido ? p.MotivoDoPedidoDeCancelamento : null);
        }, ct);

    public Task<Resultado> CancelarComDevolucaoAsync(CancelamentoDoPacote cancelamento, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Estornar, async () =>
        {
            ArgumentNullException.ThrowIfNull(cancelamento);
            var m = await MontarAsync(cancelamento.PacoteId, rastrear: true, ct).ConfigureAwait(false);
            var agora = Agora; // um instante só para o ato (o pacote, os estornos e os ajustes)
            var (p, titulo, conta) = (m.Pacote, m.Titulo, m.Conta);
            var devolver = cancelamento.Devolver ?? conta.ADevolver;
            p.CancelarComDevolucao(cancelamento.Motivo, conta, devolver, cancelamento.MotivoDoAjuste, Autor, agora);
            await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);
            var motivoDoEstorno = $"Pacote cancelado: {p.MotivoDoCancelamento}";

            // 1. O dinheiro volta pelo estorno, do pagamento mais recente para o mais antigo; o que sobra do último entra de novo na
            //    mesma conta e forma (o retido), para a conta nunca devolver mais do que a devolução.
            var falta = devolver;
            foreach (var b in m.Baixas.OrderByDescending(b => b.Data).ThenByDescending(b => b.RegistradoEm))
            {
                if (falta <= 0) break;
                var (_, sessao) = await PrepararMovimentoAsync(b.ContaFinanceiraId, Hoje, ct).ConfigureAwait(false);
                Dados.Adicionar(titulo.EstornarBaixa(b, motivoDoEstorno, Hoje, sessao, Autor, agora));
                if (b.ValorPrincipal > falta)
                {
                    var retido = b.ValorPrincipal - falta;
                    Dados.Adicionar(titulo.Baixar(new DadosDaBaixa(b.ParcelaId!.Value, b.ContaFinanceiraId, Hoje, retido, 0m, 0m, 0m, b.FormaDePagamentoId, null, sessao, null,
                        ObservacaoDoRetido), null, Autor, agora));
                    falta = 0;
                }
                else
                {
                    falta -= b.ValorPrincipal;
                }
            }

            // 2. A conta a receber desce ao que ficou: o retido (o pago menos a devolução) mais o usado ainda não pago. Zerada, cancela.
            var alvo = conta.Pago - devolver + conta.AindaDevido;
            if (alvo == 0m)
            {
                titulo.Cancelar(motivoDoEstorno, Autor, agora);
            }
            else
            {
                var competencia = await CompetenciaDoAjusteAsync(titulo, ct).ConfigureAwait(false);
                foreach (var ajuste in titulo.ReduzirParaOValor(alvo, Hoje, competencia, OrigemDoAjuste, p.Id, motivoDoEstorno, Autor, agora))
                {
                    Dados.Adicionar(ajuste);
                }
            }

            // 3. Os horários que o pacote cobriria saem da agenda (o pop-out avisou antes).
            foreach (var a in m.ADesmarcar)
            {
                a.Cancelar(motivoDoEstorno, Autor, agora);
                Auditar("agenda.cancelado", nameof(Agendamento), a.Id, $"Horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} desmarcado com o pacote cancelado", motivoDoEstorno);
            }

            Auditar("pacote.cancelado", nameof(PacoteDoPaciente), p.Id,
                $"Pacote cancelado: {p.Nome}. Pago {Moeda(conta.Pago)}, usado {Moeda(conta.Usado)} ({conta.Usadas} de {conta.Sessoes} sessões), devolvido {Moeda(devolver)} pelo estorno"
                + (p.MotivoDoAjusteDaDevolucao is { } aj ? $" (a conta dava {Moeda(conta.ADevolver)}; ajuste: {aj})" : string.Empty)
                + (conta.AindaDevido > 0 ? $"; continua devido {Moeda(conta.AindaDevido)}" : string.Empty)
                + (m.ADesmarcar.Count > 0 ? $"; {Plural.Contagem(m.ADesmarcar.Count, "horário desmarcado", "horários desmarcados")}" : string.Empty),
                p.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> PedirCancelamentoAsync(Guid pacoteId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, async () =>
        {
            var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoPaciente>().Where(x => x.Id == pacoteId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Pacote não encontrado.");
            p.PedirCancelamento(motivo, Autor, Agora);
            Auditar("pacote.cancelamento-pedido", nameof(PacoteDoPaciente), p.Id, $"Cancelamento do pacote {p.Nome} pedido por {Autor.Nome}", p.MotivoDoPedidoDeCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<PacoteComPedidoDeCancelamento>> PedidosDeCancelamentoAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver) && !Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoFinanceiro.Ver));
        }

        var pedidos = await Dados.ListarAsync(
            from p in Dados.Ler<PacoteDoPaciente>().Where(p => p.CancelamentoPedidoEm != null && p.CanceladoEm == null)
            join c in Dados.Ler<Contraparte>() on p.PacienteId equals c.Id
            orderby p.CancelamentoPedidoEm
            select new { p.Id, p.PacienteId, c.Nome, Pacote = p.Nome, p.CancelamentoPedidoEm, p.CancelamentoPedidoPorNome, p.MotivoDoPedidoDeCancelamento }, ct).ConfigureAwait(false);
        return pedidos.Select(x => new PacoteComPedidoDeCancelamento(x.Id, x.PacienteId, x.Nome, x.Pacote, x.CancelamentoPedidoEm!.Value, x.CancelamentoPedidoPorNome!,
            x.MotivoDoPedidoDeCancelamento!)).ToList();
    }

    public async Task<DevolucaoDoPacote?> ComprovanteDaDevolucaoAsync(Guid pacoteId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver) && !Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoFinanceiro.Ver));
        }

        var p = await Dados.PrimeiroAsync(Dados.Ler<PacoteDoPaciente>().Where(x => x.Id == pacoteId), ct).ConfigureAwait(false);
        if (p is not { ValorDevolvido: { } devolvido, CanceladoEm: { } em }) return null;
        var paciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == p.PacienteId), ct).ConfigureAwait(false);
        var usadas = await Dados.ContarAsync(Dados.Ler<ConsumoDePacote>().Where(c => c.PacoteId == p.Id && c.DevolvidoEm == null), ct).ConfigureAwait(false);

        // O que saiu de cada conta no ato: os estornos com o motivo do cancelamento menos o retido que entrou de novo.
        var motivoDoEstorno = $"Pacote cancelado: {p.MotivoDoCancelamento}";
        var doAto = await Dados.ListarAsync(Dados.Ler<Movimento>().Where(x => x.TituloId == p.TituloId
            && ((x.EstornoDeId != null && x.MotivoDoEstorno == motivoDoEstorno) || (x.EstornoDeId == null && x.Observacao == ObservacaoDoRetido))), ct).ConfigureAwait(false);
        var contas = doAto.Select(x => x.ContaFinanceiraId).Distinct().ToList();
        var nomes = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => contas.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var formas = await NomesDasFormasAsync(doAto.Select(x => x.FormaDePagamentoId), ct).ConfigureAwait(false);
        var saidas = doAto.GroupBy(x => (x.ContaFinanceiraId, x.FormaDePagamentoId))
            .Select(g => new PagamentoDoPacote(g.Max(x => x.Data), -g.Sum(x => x.ValorPrincipal), nomes.FirstOrDefault(n => n.Id == g.Key.ContaFinanceiraId)?.Nome ?? "Conta",
                g.Key.FormaDePagamentoId is { } f ? formas.GetValueOrDefault(f) : null))
            .Where(s => s.Valor > 0).ToList();
        var pagoNoAto = devolvido + await RetidoAsync(p, ct).ConfigureAwait(false);
        var conta = new ContaDoCancelamento(p.Preco, p.Sessoes, usadas, pagoNoAto);
        return new DevolucaoDoPacote(p.Id, paciente?.Nome ?? "Paciente", CpfMascarado(paciente?.Documento), p.Nome, p.Sessoes, usadas, p.Preco, pagoNoAto, conta.Usado, devolvido,
            p.MotivoDoAjusteDaDevolucao, p.MotivoDoCancelamento!, em, p.CanceladoPorNome!, saidas);
    }

    // ───────────── Apoio ─────────────

    /// <summary>A conta do cancelamento é de quem estorna: a recepção só pede, sem ver valores.</summary>
    private static string PodeVerOCancelamento() => PermissoesDoFinanceiro.Estornar;

    private async Task<Montagem> MontarAsync(Guid pacoteId, bool rastrear, CancellationToken ct)
    {
        var p = await Dados.PrimeiroAsync((rastrear ? Dados.Consultar<PacoteDoPaciente>() : Dados.Ler<PacoteDoPaciente>()).Where(x => x.Id == pacoteId), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Pacote não encontrado.");
        if (p.CanceladoEm is not null)
        {
            throw new RegraVioladaException("Este pacote já foi cancelado.", "pacote");
        }

        var titulo = await Dados.PrimeiroAsync((rastrear ? Dados.Consultar<Titulo>() : Dados.Ler<Titulo>()).Where(t => t.Id == p.TituloId), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("A conta a receber do pacote não foi encontrada.");
        var baixas = await Dados.ListarAsync((rastrear ? Dados.Consultar<Movimento>() : Dados.Ler<Movimento>())
            .Where(x => x.TituloId == titulo.Id && x.ParcelaId != null && x.EstornadoPorId == null && x.EstornoDeId == null), ct).ConfigureAwait(false);
        var usadas = await Dados.ContarAsync(Dados.Ler<ConsumoDePacote>().Where(c => c.PacoteId == p.Id && c.DevolvidoEm == null), ct).ConfigureAwait(false);
        var conta = new ContaDoCancelamento(p.Preco, p.Sessoes, usadas, baixas.Sum(b => b.ValorPrincipal));

        // Os horários por acontecer que ESTE pacote cobriria (a regra única de cobertura), sem sessão baixada.
        var hoje = Hoje;
        var abertos = await Dados.ListarAsync((rastrear ? Dados.Consultar<Agendamento>() : Dados.Ler<Agendamento>()).Where(a => a.PacienteId == p.PacienteId && a.ConvenioId == null
            && a.Data >= hoje && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)).OrderBy(a => a.Data).ThenBy(a => a.Inicio), ct)
            .ConfigureAwait(false);
        var cobertura = await PacoteQueCobre.DosAtendimentosAsync(Dados, abertos, hoje, ct).ConfigureAwait(false);
        var desmarcar = abertos.Where(a => cobertura.TryGetValue(a.Id, out var c) && c.PacoteId == p.Id && !c.SessaoJaBaixada).ToList();
        var paciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == p.PacienteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "Paciente";
        return new Montagem(p, titulo, baixas, conta, desmarcar, paciente);
    }

    private async Task<IReadOnlyList<PagamentoDoPacote>> PagamentosAsync(IReadOnlyList<Movimento> baixas, CancellationToken ct)
    {
        if (baixas.Count == 0) return [];
        var contas = baixas.Select(b => b.ContaFinanceiraId).Distinct().ToList();
        var nomes = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => contas.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var formas = await NomesDasFormasAsync(baixas.Select(b => b.FormaDePagamentoId), ct).ConfigureAwait(false);
        return baixas.OrderByDescending(b => b.Data).ThenByDescending(b => b.RegistradoEm)
            .Select(b => new PagamentoDoPacote(b.Data, b.ValorPrincipal, nomes.FirstOrDefault(n => n.Id == b.ContaFinanceiraId)?.Nome ?? "Conta",
                b.FormaDePagamentoId is { } f ? formas.GetValueOrDefault(f) : null)).ToList();
    }

    private async Task<Dictionary<Guid, string>> NomesDasFormasAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var lista = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (lista.Count == 0) return [];
        return (await Dados.ListarAsync(Dados.Ler<FormaDePagamento>().Where(f => lista.Contains(f.Id)).Select(f => new { f.Id, f.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(f => f.Id, f => f.Nome);
    }

    /// <summary>O que ficou recebido do pacote depois do cancelamento (as baixas vivas): o pago no ato é a devolução mais isto.</summary>
    private async Task<decimal> RetidoAsync(PacoteDoPaciente p, CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<Movimento>().Where(x => x.TituloId == p.TituloId && x.ParcelaId != null && x.EstornadoPorId == null && x.EstornoDeId == null)
            .Select(x => x.ValorPrincipal), ct).ConfigureAwait(false)).Sum();

    private async Task<DateOnly> CompetenciaDoAjusteAsync(Titulo titulo, CancellationToken ct)
    {
        try
        {
            await ConferirPeriodoAsync(titulo.Competencia, "competencia", ct).ConfigureAwait(false);
            return titulo.Competencia;
        }
        catch (PeriodoFechadoException)
        {
            return Titulo.PrimeiroDia(Hoje);
        }
    }

    /// <summary>O CPF no comprovante, só com os seis do meio (a mesma máscara do comprovante do balcão).</summary>
    private static string? CpfMascarado(string? cpf) => ServicoDoBalcao.CpfMascarado(cpf);
}
