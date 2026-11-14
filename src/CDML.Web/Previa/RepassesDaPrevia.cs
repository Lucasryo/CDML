using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>
/// Repasses da prévia (Telas__Previa=true): dados inventados em memória, só para ver e testar a tela. O mês anterior ao de
/// hoje tem três profissionais (dois a fechar, um fechado); os outros meses estão vazios. Nada daqui é regra de produção:
/// as contas já vêm feitas e as recusas repetem as frases do serviço real.
/// </summary>
public sealed class RepassesDaPrevia : IRepasses
{
    private readonly object _trava = new();
    private readonly DateOnly _hoje;
    private readonly DateTimeOffset _agora;
    private readonly (int Ano, int Mes) _competencia;
    private readonly List<Pessoa> _pessoas;
    private readonly List<RegraDeRepasseNaLista> _regras;
    private readonly Dictionary<Guid, RepasseFechado> _fechados = [];
    private readonly Dictionary<Guid, List<RepasseEstornado>> _estornados = [];
    private readonly OpcoesDeRegraDeRepasse _opcoes;

    public RepassesDaPrevia(IRelogio relogio, CadastrosDoFaturamentoDaPrevia cadastros)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(cadastros);
        _hoje = relogio.Hoje;
        _agora = relogio.Agora;
        var anterior = _hoje.AddMonths(-1);
        _competencia = (anterior.Year, anterior.Month);
        var desde = new DateOnly(_hoje.Year, 1, 1).AddMonths(-5);
        Guid Id(string numero) { lock (cadastros.Trava) return cadastros.Profissionais.First(p => p.NumeroNoConselho == numero).ProfissionalId; }
        var (helena, rafael, bruna) = (Id("000101"), Id("000202"), Id("000303"));

        _pessoas =
        [
            new(rafael, "Dr. Rafael Moura", "Cardiologia", $"Regras vigentes: 60% do recebido; Eletrocardiograma: 40% do recebido.",
            [
                new("Consulta em consultório", "Convênio Fictício A · 38 guias", BaseDoRepasse.Recebido, 5412.80m, "60%", 3247.68m, 38),
                new("Consulta em consultório", "Convênio Fictício B · 22 guias", BaseDoRepasse.Recebido, 3300.00m, "60%", 1980.00m, 22),
                new("Eletrocardiograma", "Convênio Fictício A · 23 guias", BaseDoRepasse.Recebido, 2185.00m, "40%", 874.00m, 23),
            ],
            [
                new(MotivoDeFicarDeFora.AguardandoPagamento, 14, 2940.50m, "R$ 2.940,50 em 14 guias ainda não foram pagos pelo convênio. Entram no repasse do mês em que o convênio pagar."),
            ]),
            new(helena, "Dra. Helena Prado", "Clínica médica", $"Regra vigente desde {desde:dd/MM/yyyy}: 50% do faturado.",
            [
                new("Consulta em consultório", "Convênio Fictício A · 41 guias", BaseDoRepasse.Faturado, 6150.00m, "50%", 3075.00m, 41),
                new("Consulta em consultório", "Operadora Exemplo · 18 guias", BaseDoRepasse.Faturado, 2880.00m, "50%", 1440.00m, 18),
            ],
            []),
            new(bruna, "Bruna Teixeira", "Psicologia clínica", $"Regra vigente desde {desde:dd/MM/yyyy}: R$ 70,00 por procedimento faturado.",
            [
                new("Sessão de psicoterapia", "Convênio Fictício B · 32 guias", BaseDoRepasse.Faturado, 3840.00m, "R$ 70,00 por procedimento", 2240.00m, 32),
            ],
            []),
        ];
        _fechados[bruna] = new RepasseFechado(Guid.NewGuid(), _agora.AddDays(-6), BancoDaPrevia.Usuaria, Guid.NewGuid(), _hoje.AddDays(8));
        _regras =
        [
            new(Guid.NewGuid(), rafael, "Dr. Rafael Moura", "Todos os atendimentos", "60% do recebido", TipoDeRepasse.Percentual, 60m, BaseDoRepasse.Recebido, desde, null, true, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), rafael, "Dr. Rafael Moura", "Eletrocardiograma", "40% do recebido", TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido, desde, null, true, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), helena, "Dra. Helena Prado", "Todos os atendimentos", "50% do faturado", TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Faturado, desde, null, true, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), helena, "Dra. Helena Prado", "Todos os atendimentos", "45% do faturado", TipoDeRepasse.Percentual, 45m, BaseDoRepasse.Faturado, desde.AddYears(-1), desde.AddDays(-1), false, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), bruna, "Bruna Teixeira", "Todos os atendimentos", "R$ 70,00 por procedimento faturado", TipoDeRepasse.ValorFixo, 70m, BaseDoRepasse.Faturado, desde, null, true, BancoDaPrevia.Usuaria),
        ];
        _opcoes = new OpcoesDeRegraDeRepasse(
            [new(rafael, "Dr. Rafael Moura", "Cardiologia"), new(helena, "Dra. Helena Prado", "Clínica médica"), new(bruna, "Bruna Teixeira", "Psicologia clínica")],
            [new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "Convênio Fictício A"), new(Guid.Parse("00000000-0000-0000-0000-0000000000a2"), "Convênio Fictício B"),
                new(Guid.Parse("00000000-0000-0000-0000-0000000000a3"), "Operadora Exemplo")],
            [new("10101012", "Consulta em consultório"), new("40101010", "Eletrocardiograma"), new("50000470", "Sessão de psicoterapia")]);
    }

    public async Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if ((ano, mes) != _competencia) return new ResumoDosRepasses(ano, mes, 0, 0, 0, 0, null, 0, 0, 0, 0, []);
        lock (_trava)
        {
            var linhas = _pessoas.Select(p => new ProfissionalNoRepasse(p.Id, p.Nome, p.Especialidade, p.Total, _fechados.ContainsKey(p.Id) ? SituacaoDoRepasse.Fechado : SituacaoDoRepasse.AFechar, 0)).ToList();
            var abertos = linhas.Where(l => l.Situacao == SituacaoDoRepasse.AFechar).ToList();
            var fechados = _pessoas.Where(p => _fechados.ContainsKey(p.Id)).ToList();
            var fora = _pessoas.Where(p => !_fechados.ContainsKey(p.Id)).SelectMany(p => p.DeFora).ToList();
            return new ResumoDosRepasses(ano, mes, linhas.Sum(l => l.Valor), abertos.Sum(l => l.Valor), abertos.Count, fechados.Sum(p => p.Total),
                fechados.Count == 0 ? null : fechados.Min(p => _fechados[p.Id].Vencimento), fora.Sum(f => f.Valor), fora.Sum(f => f.Guias), 0, 0, linhas);
        }
    }

    public async Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (_trava)
        {
            if ((ano, mes) != _competencia || _pessoas.FirstOrDefault(p => p.Id == profissionalId) is not { } p) return null;
            IReadOnlyList<RepasseEstornado> estornados = _estornados.TryGetValue(p.Id, out var lista) ? lista.ToList() : [];
            return _fechados.TryGetValue(p.Id, out var fechado)
                ? new PreviaDoRepasse(p.Id, p.Nome, p.Especialidade, ano, mes, SituacaoDoRepasse.Fechado, p.Regra, p.Origens, [], p.Total, null, [], [], fechado) { Estornados = estornados }
                : new PreviaDoRepasse(p.Id, p.Nome, p.Especialidade, ano, mes, SituacaoDoRepasse.AFechar, p.Regra, p.Origens, p.DeFora, p.Total, null, [], [], null) { Estornados = estornados };
        }
    }

    public async Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNoFechamento(pedido) is { } faltando) return faltando;
        if (pedido.Vencimento < _hoje) return CadastrosDoFaturamentoDaPrevia.Erro("Vencimento", "O vencimento da conta a pagar não pode ser antes de hoje.");
        lock (_trava)
        {
            if ((pedido.Ano, pedido.Mes) != _competencia || _pessoas.FirstOrDefault(p => p.Id == pedido.ProfissionalId) is not { } pessoa)
                return ResultadoDaAcao.Recusado("Não há valor de repasse a fechar nesta competência.");
            if (_fechados.ContainsKey(pessoa.Id)) return ResultadoDaAcao.Recusado($"O repasse de {pessoa.Nome} já foi fechado. A conta a pagar está em Contas a pagar.");
            _fechados[pessoa.Id] = new RepasseFechado(Guid.NewGuid(), _agora, BancoDaPrevia.Usuaria, Guid.NewGuid(), pedido.Vencimento);
            return ResultadoDaAcao.Feito(FormularioDeRepasse.Fechado);
        }
    }

    public async Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNoEstorno(motivo) is { } faltando) return faltando;
        lock (_trava)
        {
            var achado = _fechados.FirstOrDefault(f => f.Value.FechamentoId == fechamentoId);
            if (achado.Value is not { } fechado) return ResultadoDaAcao.Recusado("Este fechamento já foi estornado. Recarregue a tela.");
            var pessoa = _pessoas.First(p => p.Id == achado.Key);
            _fechados.Remove(achado.Key);
            if (!_estornados.TryGetValue(pessoa.Id, out var lista)) _estornados[pessoa.Id] = lista = [];
            lista.Insert(0, new RepasseEstornado(fechado.FechamentoId, pessoa.Total, fechado.FechadoEm, fechado.FechadoPor, _agora, BancoDaPrevia.Usuaria, motivo!.Trim()));
            return ResultadoDaAcao.Feito(FormularioDeRepasse.Estornado);
        }
    }

    public async Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (_trava) return _regras.Where(r => incluirEncerradas || r.VigenteAte is null || r.VigenteAte >= _hoje).ToList();
    }

    public async Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        return _opcoes;
    }

    public async Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(regra);
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNaRegra(regra) is { } faltando) return faltando;
        var nova = FormularioDeRepasse.Nova(regra);
        var procedimento = _opcoes.Procedimentos.FirstOrDefault(p => p.Codigo == nova.CodigoDoProcedimento)?.Descricao;
        RegraDeRepasse criada;
        try
        {
            // As recusas de valor são as do domínio (as mesmas frases da produção).
            criada = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(nova.ProfissionalId, nova.ConvenioId, nova.CodigoDoProcedimento, procedimento, nova.Tipo, nova.Valor, nova.Base, nova.VigenteDe),
                new Autor(null, BancoDaPrevia.Usuaria), _agora);
        }
        catch (RegraVioladaException e)
        {
            return CadastrosDoFaturamentoDaPrevia.Erro(char.ToUpperInvariant((e.Campo ?? "valor")[0]) + (e.Campo ?? "valor")[1..], e.Message);
        }

        var convenio = _opcoes.Convenios.FirstOrDefault(c => c.Id == nova.ConvenioId)?.Rotulo;
        var alcance = (procedimento, convenio) switch
        {
            (null, null) => "Todos os atendimentos",
            (not null, null) => procedimento,
            (null, not null) => convenio,
            _ => $"{procedimento} · {convenio}",
        };
        var nome = _opcoes.Profissionais.First(p => p.Id == nova.ProfissionalId).Rotulo;
        lock (_trava)
        {
            if (_regras.FirstOrDefault(r => r.ProfissionalId == nova.ProfissionalId && r.Alcance == alcance && (r.VigenteAte is null || r.VigenteAte >= nova.VigenteDe)) is { } atual)
                return CadastrosDoFaturamentoDaPrevia.Erro("VigenteDe",
                    $"{nome} já tem regra para este alcance desde {atual.VigenteDe:dd/MM/yyyy} ({atual.Regra}): encerre-a com data antes de {nova.VigenteDe:dd/MM/yyyy}, ou comece a nova depois dela.");
            _regras.Insert(0, new RegraDeRepasseNaLista(criada.Id, nova.ProfissionalId, nome, alcance, criada.EmFrase(), nova.Tipo, nova.Valor, nova.Base, nova.VigenteDe, null, criada.VigenteEm(_hoje), BancoDaPrevia.Usuaria));
        }

        return ResultadoDaAcao.Feito(FormularioDeRepasse.RegraIncluida);
    }

    public async Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNoEncerramento(ultimoDia) is { } faltando) return faltando;
        lock (_trava)
        {
            var i = _regras.FindIndex(r => r.RegraId == regraId);
            if (i < 0) return ResultadoDaAcao.Recusado("Regra não encontrada: recarregue a lista.");
            var r = _regras[i];
            if (r.VigenteAte is not null) return CadastrosDoFaturamentoDaPrevia.Erro("VigenteAte", $"Esta regra já foi encerrada em {r.VigenteAte:dd/MM/yyyy}.");
            if (ultimoDia < r.VigenteDe.AddDays(-1))
                return CadastrosDoFaturamentoDaPrevia.Erro("VigenteAte", $"A regra vale desde {r.VigenteDe:dd/MM/yyyy}: o último dia vem depois disso (ou a véspera, se ela nunca devia ter valido).");
            _regras[i] = r with { VigenteAte = ultimoDia, Vigente = ultimoDia >= _hoje && r.VigenteDe <= _hoje };
            return ResultadoDaAcao.Feito(FormularioDeRepasse.RegraEncerrada);
        }
    }

    /// <summary>Um profissional da prévia, com o repasse do mês já calculado (números inventados e coerentes entre si).</summary>
    private sealed record Pessoa(Guid Id, string Nome, string Especialidade, string Regra, IReadOnlyList<OrigemDoRepasse> Origens, IReadOnlyList<ForaDoRepasse> DeFora)
    {
        public decimal Total => Origens.Sum(o => o.Valor);
    }
}
