using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <param name="TipoDeAtendimentoId">v91: o procedimento ou sessão do cadastro (só com o tipo Sessão); nulo: nenhum.</param>
public sealed record NovoPacoteDoCatalogo(string Nome, TipoDeAgendamento Tipo, string? CodigoDoProcedimento, int Sessoes, decimal Preco, int ValidadeEmDias,
    Guid? TipoDeAtendimentoId = null);

public sealed record PacoteNoCatalogo(Guid Id, string Nome, TipoDeAgendamento Tipo, string? CodigoDoProcedimento, int Sessoes, decimal Preco, int ValidadeEmDias, bool Ativo)
{
    /// <summary>Quanto sai cada sessão (só para mostrar; o que vale é o preço do pacote).</summary>
    public decimal PorSessao => PacoteDoCatalogo.ValorPorSessao(Preco, Sessoes);

    /// <summary>v91: o procedimento ou sessão do cadastro a que o pacote se refere (nome para mostrar); nulo: nenhum.</summary>
    public Guid? TipoDeAtendimentoId { get; init; }

    public string? Procedimento { get; init; }

    /// <summary>O preço avulso da tabela do particular para o mesmo atendimento (o geral, sem profissional); nulo sem preço.</summary>
    public decimal? PrecoAvulso { get; init; }

    /// <summary>Quanto o paciente economiza em relação às sessões avulsas; nulo sem preço avulso ou sem economia.</summary>
    public decimal? Economia => PrecoAvulso is { } avulso && avulso * Sessoes - Preco is > 0 and var e ? e : null;
}

/// <summary>A venda no balcão: à vista (1 parcela, vence hoje) ou parcelada (uma por mês a partir do primeiro vencimento).</summary>
/// <param name="ChaveDeIdempotencia">Gerada pela tela ao abrir o formulário: o duplo clique não vende duas vezes.</param>
public sealed record VendaDePacote(Guid PacienteId, Guid CatalogoId, int Parcelas = 1, DateOnly? PrimeiroVencimento = null, Guid? ChaveDeIdempotencia = null,
    RecebimentoNaVenda? Recebimento = null);

/// <summary>"Receber agora" na venda: a primeira parcela entra no mesmo ato, pelas regras do balcão.</summary>
public sealed record RecebimentoNaVenda(FormaNoBalcao Forma, bool PixConferido = false);

public sealed record SessaoDoPacote(Guid ConsumoId, DateOnly Dia, Guid AgendamentoId, bool Devolvida, string? Motivo);

/// <summary>O pacote do paciente na tela: "N de M" (<see cref="Usadas"/> de <see cref="Sessoes"/>) e a situação calculada hoje.</summary>
public sealed record PacoteDoPacienteNaTela(Guid Id, string Nome, int Usadas, int Sessoes, SituacaoDoPacote Situacao, DateOnly ValidoAte, decimal Preco,
    decimal SaldoAPagar, Guid TituloId, IReadOnlyList<SessaoDoPacote> Historico)
{
    public int Restantes => Math.Max(0, Sessoes - Usadas);

    public string Saldo => $"{Usadas} de {Sessoes}";

    /// <summary>Ativo e com poucas sessões (a configuração do balcão; padrão 2).</summary>
    public bool Acabando { get; init; }

    /// <summary>Ativo, com sessão, e vence em até 7 dias.</summary>
    public bool Vencendo { get; init; }

    /// <summary>A recepção pediu o cancelamento: "Pedido por Fulano: motivo". Nulo sem pedido aberto.</summary>
    public string? PedidoDeCancelamento { get; init; }

    /// <summary>Cancelado com devolução: o que voltou ao paciente.</summary>
    public decimal? ValorDevolvido { get; init; }
}

/// <summary>Um pagamento do pacote que o cancelamento estorna (a conta, a forma, o valor e o dia em que entrou).</summary>
public sealed record PagamentoDoPacote(DateOnly Data, decimal Valor, string Conta, string? Forma);

/// <summary>
/// Um horário marcado que o pacote cobriria (decisão do dono, 25/11/2026: o cancelamento NUNCA desmarca): fica na agenda e passa a
/// particular a receber, pelo preço da tabela (<paramref name="Preco"/>; nulo = sem preço, o balcão pede na chegada).
/// </summary>
public sealed record HorarioSemPacote(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, decimal? Preco);

/// <summary>
/// A conta do cancelamento antes de cancelar (dono, 25/11/2026): quanto foi pago, quanto foi usado, quanto volta, o que fica devido,
/// os pagamentos que o estorno alcança e os horários que ficam sem pacote (cobrados à parte).
/// </summary>
public sealed record CancelamentoPrevisto(Guid PacoteId, string Paciente, string Nome, int Sessoes, int Usadas, decimal Preco, decimal PorSessao, decimal Pago,
    decimal Usado, decimal ADevolver, decimal AindaDevido, IReadOnlyList<PagamentoDoPacote> Pagamentos, IReadOnlyList<HorarioSemPacote> FicamSemPacote,
    string? PedidoPor, string? MotivoDoPedido)
{
    public int NaoUsadas => Math.Max(0, Sessoes - Usadas);
}

/// <summary>O cancelamento informado: o motivo, e o valor a devolver quando fica abaixo da conta (com o motivo do ajuste).</summary>
public sealed record CancelamentoDoPacote(Guid PacoteId, string Motivo, decimal? Devolver = null, string? MotivoDoAjuste = null);

/// <summary>O comprovante da devolução: o que o paciente recebeu de volta, de onde saiu, e a conta.</summary>
public sealed record DevolucaoDoPacote(Guid PacoteId, string Paciente, string? CpfMascarado, string Nome, int Sessoes, int Usadas, decimal Preco, decimal Pago,
    decimal Usado, decimal Devolvido, string? MotivoDoAjuste, string Motivo, DateTimeOffset CanceladoEm, string CanceladoPor,
    IReadOnlyList<PagamentoDoPacote> Saidas)
{
    public string DevolvidoPorExtenso => Extenso.Reais(Devolvido);
}

/// <summary>Um pacote que pede atenção da recepção (o sino): "Pacote de Fulano: resta 1 sessão" ou "vence em dd/MM".</summary>
public sealed record PacoteAcabando(Guid PacienteId, string Paciente, Guid PacoteId, string Nome, int Restantes, DateOnly ValidoAte, bool Acabando, bool Vencendo)
{
    public string Frase => $"Pacote de {Paciente}: " + (Restantes == 0 ? "sem sessões" : Restantes == 1 ? "resta 1 sessão" : $"restam {Restantes} sessões")
        + (Vencendo ? $", vence em {ValidoAte:dd/MM}" : string.Empty);
}

public interface IServicoDePacotes
{
    /// <summary>v118 (A4): passa o pacote sem sessão usada, a conta e os pagamentos para o paciente certo, com motivo.</summary>
    Task<Resultado> TransferirAsync(Guid pacoteId, Guid pacienteId, string motivo, CancellationToken ct = default);

    Task<IReadOnlyList<PacoteNoCatalogo>> CatalogoAsync(bool soAtivos = true, CancellationToken ct = default);

    Task<Resultado<Guid>> IncluirNoCatalogoAsync(NovoPacoteDoCatalogo pacote, CancellationToken ct = default);

    Task<Resultado> EncerrarNoCatalogoAsync(Guid catalogoId, CancellationToken ct = default);

    /// <summary>Vende: copia o catálogo e gera a conta a receber do particular (à vista ou parcelada) no mesmo salvamento.</summary>
    Task<Resultado<Guid>> VenderAsync(VendaDePacote venda, CancellationToken ct = default);

    /// <summary>O orçamento da recepção vira pacote: o preço é o total combinado no orçamento (ainda válido), as sessões vêm do catálogo.</summary>
    Task<Resultado<Guid>> ConverterOrcamentoAsync(Guid orcamentoId, Guid catalogoId, int parcelas = 1, CancellationToken ct = default);

    Task<IReadOnlyList<PacoteDoPacienteNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Os pacotes ativos acabando (poucas sessões) ou vencendo em até 7 dias, para o sino da recepção.</summary>
    Task<IReadOnlyList<PacoteAcabando>> AcabandoAsync(CancellationToken ct = default);

    /// <summary>A sessão volta ao saldo (baixa por engano, atendimento desfeito), com motivo. O consumo fica na trilha como devolvido.</summary>
    Task<Resultado> DevolverSessaoAsync(Guid consumoId, string motivo, CancellationToken ct = default);

    /// <summary>Cancela a venda com motivo. O dinheiro não muda aqui: a conta a receber se cancela (ou estorna) em Contas a receber.</summary>
    Task<Resultado> CancelarAsync(Guid pacoteId, string motivo, CancellationToken ct = default);

    /// <summary>A conta do cancelamento, sem gravar nada (o pop-out mostra antes de confirmar).</summary>
    Task<Resultado<CancelamentoPrevisto>> PreverCancelamentoAsync(Guid pacoteId, CancellationToken ct = default);

    /// <summary>
    /// Cancela com a devolução, num salvamento só: estorna os pagamentos até o valor a devolver (o que sobra do último volta a ser
    /// recebido na mesma conta), a conta a receber desce ao que foi retido mais o usado ainda devido, os horários marcados que o
    /// pacote cobriria ficam na agenda como particular a receber (conta prevista pela tabela), e tudo vai à trilha. Só quem tem a permissão de estornar.
    /// </summary>
    Task<Resultado> CancelarComDevolucaoAsync(CancelamentoDoPacote cancelamento, CancellationToken ct = default);

    /// <summary>A recepção pede o cancelamento, com motivo (como no cancelamento da consulta paga); o financeiro faz.</summary>
    Task<Resultado> PedirCancelamentoAsync(Guid pacoteId, string motivo, CancellationToken ct = default);

    /// <summary>Os pacotes com cancelamento pedido e ainda não feito (para o financeiro).</summary>
    Task<IReadOnlyList<PacoteComPedidoDeCancelamento>> PedidosDeCancelamentoAsync(CancellationToken ct = default);

    /// <summary>O comprovante da devolução do pacote cancelado; nulo quando o pacote não foi cancelado com devolução.</summary>
    Task<DevolucaoDoPacote?> ComprovanteDaDevolucaoAsync(Guid pacoteId, CancellationToken ct = default);
}

public sealed record PacoteComPedidoDeCancelamento(Guid PacoteId, Guid PacienteId, string Paciente, string Nome, DateTimeOffset PedidoEm, string PedidoPor, string Motivo);

/// <summary>
/// Pacotes de sessões do particular (pacote é venda da clínica; cota é do convênio, outra coisa). A regra mora no domínio
/// (<see cref="PacoteDoPaciente"/>); aqui: permissão, a conta a receber da venda, a baixa por atendimento e a trilha.
/// </summary>
public sealed partial class ServicoDePacotes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IRecebimentoNaVenda? recebimentoNaVenda = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDePacotes, IConsumoDePacote
{
    public static string ChaveDaVenda(Guid chave) => $"pacote:{chave:N}";

    /// <summary>Vende e converte orçamento quem recebe no balcão ou quem lança contas no financeiro. Devolver sessão é só do financeiro.</summary>
    private string QuemVende => Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao) ? PermissoesDaRecepcao.ReceberNoBalcao : PermissoesDoFinanceiro.Lancar;

    public async Task<IReadOnlyList<PacoteNoCatalogo>> CatalogoAsync(bool soAtivos = true, CancellationToken ct = default)
    {
        var q = Dados.Ler<PacoteDoCatalogo>();
        if (soAtivos) q = q.Where(p => p.EncerradoEm == null);
        var lista = await Dados.ListarAsync(q.OrderBy(p => p.Nome), ct).ConfigureAwait(false);
        // O avulso para a economia do resumo (fluxo do pacote, 26/11/2026): a regra única do preço, sem profissional.
        var tipos = lista.Select(p => p.Tipo).Distinct().ToList();
        var precos = tipos.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => tipos.Contains(p.Tipo)), ct).ConfigureAwait(false);
        var ligados = lista.Where(p => p.TipoDeAtendimentoId is not null).Select(p => p.TipoDeAtendimentoId!.Value).Distinct().ToList();
        var nomes = ligados.Count == 0 ? new Dictionary<Guid, string>()
            : (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => ligados.Contains(t.Id)).Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false))
                .ToDictionary(t => t.Id, t => t.Nome);
        return lista.Select(p => new PacoteNoCatalogo(p.Id, p.Nome, p.Tipo, p.CodigoDoProcedimento, p.Sessoes, p.Preco, p.ValidadeEmDias, p.Ativo)
        {
            // Com o procedimento ligado, o avulso é o preço dele (v91: Infiltração avulsa × 3 contra o pacote de 3).
            PrecoAvulso = TabelaDoParticular.PrecoPara(precos, p.Tipo, p.CodigoDoProcedimento, Guid.Empty, Hoje, null, p.TipoDeAtendimentoId)?.Valor,
            TipoDeAtendimentoId = p.TipoDeAtendimentoId,
            Procedimento = p.TipoDeAtendimentoId is { } id ? nomes.GetValueOrDefault(id) : null,
        }).ToList();
    }

    public Task<Resultado<Guid>> IncluirNoCatalogoAsync(NovoPacoteDoCatalogo pacote, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoParticular.ConfigurarTabelaDoParticular, async () =>
        {
            ArgumentNullException.ThrowIfNull(pacote);
            if (pacote.TipoDeAtendimentoId is { } ligado && ligado != Guid.Empty)
            {
                var natureza = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == ligado).Select(t => t.Natureza), ct).ConfigureAwait(false);
                if (natureza.Count == 0 || natureza[0] != TipoDeAgendamento.Sessao)
                {
                    throw new RegraVioladaException("Escolha um procedimento ou sessão do cadastro.", "procedimento");
                }

                if (pacote.Tipo != TipoDeAgendamento.Sessao)
                {
                    throw new RegraVioladaException("Pacote de procedimento ou sessão vai no tipo Sessão.", "tipo");
                }
            }

            var p = PacoteDoCatalogo.Criar(pacote.Nome, pacote.Tipo, pacote.CodigoDoProcedimento, pacote.Sessoes, pacote.Preco, pacote.ValidadeEmDias, Autor, Agora,
                pacote.TipoDeAtendimentoId);
            Dados.Adicionar(p);
            Auditar("pacote.catalogo.incluido", nameof(PacoteDoCatalogo), p.Id, $"Pacote no catálogo: {p.Nome}, {p.Sessoes} sessões por {Moeda(p.Preco)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return p.Id;
        }, ct);

    public Task<Resultado> EncerrarNoCatalogoAsync(Guid catalogoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoParticular.ConfigurarTabelaDoParticular, async () =>
        {
            var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoCatalogo>().Where(x => x.Id == catalogoId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Pacote não encontrado no catálogo.");
            p.Encerrar(Autor, Agora);
            Auditar("pacote.catalogo.encerrado", nameof(PacoteDoCatalogo), p.Id, $"Pacote saiu do catálogo: {p.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> VenderAsync(VendaDePacote venda, CancellationToken ct = default) =>
        ExecutarAsync(QuemVende, async () =>
        {
            ArgumentNullException.ThrowIfNull(venda);
            var chave = venda.ChaveDeIdempotencia is { } g ? ChaveDaVenda(g) : null;
            if (chave is not null && await PacoteDaChaveAsync(chave, ct).ConfigureAwait(false) is { } existente)
            {
                return existente;
            }

            var catalogo = await CatalogoAtivoAsync(venda.CatalogoId, ct).ConfigureAwait(false);
            return await VenderInternoAsync(venda.PacienteId, catalogo, catalogo.Preco, venda.Parcelas, venda.PrimeiroVencimento, null, chave, ct, recebimento: venda.Recebimento).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> ConverterOrcamentoAsync(Guid orcamentoId, Guid catalogoId, int parcelas = 1, CancellationToken ct = default) =>
        ExecutarAsync(QuemVende, async () =>
        {
            var orcamento = await Dados.PrimeiroAsync(Dados.Consultar<OrcamentoDoParticular>().Where(o => o.Id == orcamentoId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Orçamento não encontrado.");
            var catalogo = await CatalogoAtivoAsync(catalogoId, ct).ConfigureAwait(false);
            var pacienteId = orcamento.PacienteId ?? throw new RegraVioladaException("Cadastre o paciente antes de converter o orçamento em pacote.", "paciente");
            var id = await VenderInternoAsync(pacienteId, catalogo, orcamento.Total, parcelas, null, orcamento.Id, $"orcamento:{orcamento.Id:N}", ct, salvar: false).ConfigureAwait(false);
            orcamento.ConverterEmPacote(id, Hoje, Agora);
            Auditar("orcamento.convertido.pacote", nameof(OrcamentoDoParticular), orcamento.Id, $"Orçamento nº {orcamento.Numero} virou o pacote {catalogo.Nome}");
            await SalvarDizendoAsync(CDML.Aplicacao.Recepcao.ServicoDaRecepcaoV8A.FraseOrcamentoMudou, ct).ConfigureAwait(false);
            return id;
        }, ct);

    public async Task<IReadOnlyList<PacoteDoPacienteNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao) && !Usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoFinanceiro.Ver));
        }

        var pacotes = await Dados.ListarAsync(Dados.Ler<PacoteDoPaciente>().Where(p => p.PacienteId == pacienteId).OrderByDescending(p => p.VendidoEm), ct).ConfigureAwait(false);
        if (pacotes.Count == 0) return [];
        var ids = pacotes.Select(p => p.Id).ToList();
        var consumos = await Dados.ListarAsync(Dados.Ler<ConsumoDePacote>().Where(c => ids.Contains(c.PacoteId)).OrderBy(c => c.ConsumidoEm), ct).ConfigureAwait(false);
        var titulos = pacotes.Select(p => p.TituloId).ToList();
        var saldos = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id)), ct).ConfigureAwait(false))
            .ToDictionary(t => t.Id, t => t.CanceladoEm == null ? t.Parcelas.Sum(p => p.Saldo) : 0m); // v118 (Q11): conta cancelada não deve nada
        var limiar = await LimiarDoAvisoAsync(ct).ConfigureAwait(false);
        return pacotes.Select(p =>
        {
            var deste = consumos.Where(c => c.PacoteId == p.Id).ToList();
            var usadas = deste.Count(c => c.Vivo);
            var situacao = p.Situacao(Hoje, usadas);
            var (acabando, vencendo) = situacao == SituacaoDoPacote.Ativo ? PacoteDoPaciente.Aviso(p.Sessoes - usadas, p.ValidoAte, Hoje, limiar) : (false, false);
            return new PacoteDoPacienteNaTela(p.Id, p.Nome, usadas, p.Sessoes, situacao, p.ValidoAte, p.Preco, saldos.GetValueOrDefault(p.TituloId), p.TituloId,
                deste.Select(c => new SessaoDoPacote(c.Id, c.Dia, c.AgendamentoId, !c.Vivo, c.MotivoDaDevolucao)).ToList())
            {
                Acabando = acabando, Vencendo = vencendo, ValorDevolvido = p.ValorDevolvido,
                PedidoDeCancelamento = p.CancelamentoPedido ? $"Pedido por {p.CancelamentoPedidoPorNome}: {p.MotivoDoPedidoDeCancelamento}" : null,
            };
        }).ToList();
    }

    public async Task<IReadOnlyList<PacoteAcabando>> AcabandoAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoFinanceiro.Ver));
        }

        var hoje = Hoje;
        var vivos = await Dados.ListarAsync(Dados.Ler<PacoteDoPaciente>().Where(p => p.CanceladoEm == null && p.ValidoAte >= hoje), ct).ConfigureAwait(false);
        if (vivos.Count == 0) return [];
        var ids = vivos.Select(p => p.Id).ToList();
        var usadas = (await Dados.ListarAsync(Dados.Ler<ConsumoDePacote>().Where(c => ids.Contains(c.PacoteId) && c.DevolvidoEm == null).Select(c => c.PacoteId), ct)
            .ConfigureAwait(false)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var limiar = await LimiarDoAvisoAsync(ct).ConfigureAwait(false);
        var avisos = vivos
            .Select(p => (P: p, Usadas: usadas.GetValueOrDefault(p.Id)))
            .Where(x => x.P.Situacao(hoje, x.Usadas) == SituacaoDoPacote.Ativo)
            .Select(x => (x.P, Restantes: x.P.Sessoes - x.Usadas, Aviso: PacoteDoPaciente.Aviso(x.P.Sessoes - x.Usadas, x.P.ValidoAte, hoje, limiar)))
            .Where(x => x.Aviso.Acabando || x.Aviso.Vencendo).ToList();
        if (avisos.Count == 0) return [];
        var pacientes = avisos.Select(x => x.P.PacienteId).Distinct().ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => pacientes.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => c.Nome);
        return avisos.OrderBy(x => x.Restantes).ThenBy(x => x.P.ValidoAte)
            .Select(x => new PacoteAcabando(x.P.PacienteId, nomes.GetValueOrDefault(x.P.PacienteId, "Paciente"), x.P.Id, x.P.Nome, x.Restantes, x.P.ValidoAte, x.Aviso.Acabando, x.Aviso.Vencendo))
            .ToList();
    }

    private async Task<int> LimiarDoAvisoAsync(CancellationToken ct) =>
        (await LeiturasDaClinica.BalcaoAsync(Dados, ct).ConfigureAwait(false))?.AvisoDoPacoteComSessoes ?? PacoteDoPaciente.AvisoPadraoComSessoes;

    /// <summary>Devolver uma sessão ao pacote é só do Financeiro (decisão do dono, 19/11): a recepção não devolve.</summary>
    public Task<Resultado> DevolverSessaoAsync(Guid consumoId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var c = await Dados.PrimeiroAsync(Dados.Consultar<ConsumoDePacote>().Where(x => x.Id == consumoId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Sessão não encontrada.");
            c.Devolver(motivo, Autor, Agora);
            Auditar("pacote.sessao.devolvida", nameof(ConsumoDePacote), c.Id, $"Sessão de {c.Dia:dd/MM/yyyy} devolvida ao pacote", c.MotivoDaDevolucao);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> CancelarAsync(Guid pacoteId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.CancelarDocumentos, async () =>
        {
            var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoPaciente>().Where(x => x.Id == pacoteId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Pacote não encontrado.");
            p.Cancelar(motivo, Autor, Agora);
            Auditar("pacote.cancelado", nameof(PacoteDoPaciente), p.Id, $"Pacote cancelado: {p.Nome}", p.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>
    /// A porta do consultório. Não pede permissão própria: é parte do "finalizar", que já conferiu a de quem finaliza; a trilha
    /// guarda o nome de quem fez login.
    /// </summary>
    public async Task<Resultado<SessaoDebitada?>> ConsumirPorAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        try
        {
            var (sessao, nova) = await BaixarAsync(agendamentoId, ct).ConfigureAwait(false);
            if (!nova) return Resultado.Ok(sessao);
            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
            catch (RegistroRepetidoException)
            {
                // Duas chamadas ao mesmo tempo para o mesmo atendimento: o índice único segura; vale a que gravou.
                Dados.Descartar();
                var gravado = await Dados.PrimeiroAsync(Dados.Ler<ConsumoDePacote>().Where(c => c.AgendamentoId == agendamentoId && c.DevolvidoEm == null), ct).ConfigureAwait(false);
                return Resultado.Ok<SessaoDebitada?>(gravado is null ? null : await SessaoAsync(gravado, ct).ConfigureAwait(false));
            }

            return Resultado.Ok(sessao);
        }
        catch (NaoEncontradoException e)
        {
            Dados.Descartar();
            return Resultado.Falha<SessaoDebitada?>(e.Message, e.Campo, MotivoDaFalha.NaoEncontrado);
        }
        catch (RegraVioladaException e)
        {
            Dados.Descartar();
            return Resultado.Falha<SessaoDebitada?>(e.Message, e.Campo);
        }
    }

    public async Task<SessaoDebitada?> BaixarSessaoSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default) =>
        (await BaixarAsync(agendamentoId, ct).ConfigureAwait(false)).Sessao;

    /// <summary>A regra da baixa, sem salvar: a mesma do balcão e da recepção (<see cref="SessaoNoAtendimento"/>).</summary>
    private async Task<(SessaoDebitada? Sessao, bool Nova)> BaixarAsync(Guid agendamentoId, CancellationToken ct)
    {
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Atendimento não encontrado.");
        return await SessaoNoAtendimento.BaixarSemSalvarAsync(Dados, a, Hoje, Autor, Agora, (acao, entidade, id, resumo, motivo) => Auditar(acao, entidade, id, resumo, motivo), ct)
            .ConfigureAwait(false);
    }

    private Task<SessaoDebitada> SessaoAsync(ConsumoDePacote c, CancellationToken ct) => SessaoNoAtendimento.SessaoAsync(Dados, c, ct);

    private async Task<PacoteDoCatalogo> CatalogoAtivoAsync(Guid id, CancellationToken ct)
    {
        var c = await Dados.PrimeiroAsync(Dados.Ler<PacoteDoCatalogo>().Where(x => x.Id == id), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Pacote não encontrado no catálogo.", "pacote");
        if (!c.Ativo) throw new RegraVioladaException("Este pacote saiu do catálogo e não se vende mais.", "pacote");
        return c;
    }

    private async Task<Guid?> PacoteDaChaveAsync(string chave, CancellationToken ct)
    {
        var tituloId = await Dados.PrimeiroAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chave).Select(t => (Guid?)t.Id), ct).ConfigureAwait(false);
        return tituloId is null ? null : await Dados.PrimeiroAsync(Dados.Ler<PacoteDoPaciente>().Where(p => p.TituloId == tituloId).Select(p => (Guid?)p.Id), ct).ConfigureAwait(false);
    }

    private async Task<Guid> VenderInternoAsync(Guid pacienteId, PacoteDoCatalogo catalogo, decimal preco, int parcelas, DateOnly? primeiro, Guid? orcamentoId, string? chave,
        CancellationToken ct, bool salvar = true, RecebimentoNaVenda? recebimento = null)
    {
        if (parcelas < 1 || parcelas > 12)
        {
            throw new RegraVioladaException("Escolha de 1 a 12 parcelas.", "parcelas");
        }

        // Dono, 26/11/2026: os padrões do primeiro uso (a categoria da receita, as formas, as contas do PIX e dos cartões) no começo
        // do ato, antes de mexer em qualquer coisa, e salvos logo: a venda nunca trava por cadastro com padrão seguro.
        var emDinheiro = recebimento?.Forma == FormaNoBalcao.Dinheiro;
        if (await CDML.Aplicacao.Implantacao.PadroesDoPrimeiroUso.GarantirDoBalcaoAsync(Dados, Autor, Agora, Hoje, Auditar, gaveta: emDinheiro, ct).ConfigureAwait(false))
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }

        // Caixa simples (26/11/2026): em dinheiro, a sessão interna do dia nasce antes (receber nunca pede caixa).
        if (emDinheiro && (await CaixaDoDia.GarantirAsync(Dados, Hoje, Agora, Auditar, ct).ConfigureAwait(false)).Mudou)
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }

        var paciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Paciente não encontrado.", "paciente");
        var config = await LeiturasDaClinica.BalcaoAsync(Dados, ct).ConfigureAwait(false);
        var categoria = config?.CategoriaDaReceitaId
            ?? throw new RegraVioladaException("A categoria da receita do particular está desativada: escolha outra em Configuração › Primeira configuração › Pagamento e caixa.", "pacote");
        await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);

        var inicio = primeiro ?? Hoje;
        if (inicio < Hoje) throw new RegraVioladaException("O primeiro vencimento não pode ser antes de hoje.", "vencimento");
        var valores = Dinheiro.Dividir(preco, parcelas);
        var planejadas = valores.Select((v, i) => { var d = inicio.AddMonths(i); return new ParcelaPlanejada(v, d, calendario.ProximoDiaUtil(d)); }).ToList();
        var titulo = Titulo.Criar(NaturezaDoTitulo.Receber, paciente.Id, $"Pacote · {catalogo.Nome}", null, categoria, Hoje, planejadas, null, null,
            OrigemDoTitulo.Atendimento, Autor, Agora, chave);
        Dados.Adicionar(titulo);
        var pacote = PacoteDoPaciente.Vender(catalogo, paciente.Id, preco, titulo.Id, orcamentoId, Hoje, Autor, Agora);
        Dados.Adicionar(pacote);
        Auditar("pacote.vendido", nameof(PacoteDoPaciente), pacote.Id,
            $"Pacote vendido a {paciente.Nome}: {pacote.Nome}, {pacote.Sessoes} sessões por {Moeda(preco)} em {Plural.Contagem(parcelas, "parcela", "parcelas")}");
        if (recebimento is { } r)
        {
            // Recebe na hora (a primeira parcela), no MESMO salvamento: venda, conta e recebimento entram juntos ou nada entra.
            var porta = recebimentoNaVenda ?? throw new RegraVioladaException("O recebimento na venda não está disponível aqui: receba no balcão ou em Contas a receber.", "forma");
            await porta.ReceberPrimeiraParcelaSemSalvarAsync(titulo, r.Forma, r.PixConferido, ct).ConfigureAwait(false);
        }
        if (salvar)
        {
            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
            catch (RegistroRepetidoException) when (chave is not null)
            {
                Dados.Descartar();
                return await PacoteDaChaveAsync(chave, ct).ConfigureAwait(false) ?? throw new RegraVioladaException("Não consegui confirmar a venda: recarregue e confira.");
            }
        }

        return pacote.Id;
    }
}
