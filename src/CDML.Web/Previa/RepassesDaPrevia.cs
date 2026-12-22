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
    private readonly Dictionary<Guid, ResultadoDoLoteDeRepasse> _lotes = [];
    private static readonly Guid TipoDeExameDaPrevia = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private readonly OpcoesDeRegraDeRepasse _opcoes;
    private readonly RepassesDoDiaDaPrevia? _doDia;

    /// <param name="doDia">O repasse do dia da prévia: o estorno de um fechamento do dia passa por aqui, e o mês mostra o "Fechado por dia".</param>
    public RepassesDaPrevia(IRelogio relogio, CadastrosDoFaturamentoDaPrevia cadastros, RepassesDoDiaDaPrevia? doDia = null)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(cadastros);
        _doDia = doDia;
        _hoje = relogio.Hoje;
        _agora = relogio.Agora;
        var anterior = _hoje.AddMonths(-1);
        _competencia = (anterior.Year, anterior.Month);
        var desde = new DateOnly(_hoje.Year, 1, 1).AddMonths(-5);
        Guid Id(string numero) { lock (cadastros.Trava) return cadastros.Profissionais.First(p => p.NumeroNoConselho == numero).ProfissionalId; }
        var (helena, rafael, bruna) = (Id("000101"), Id("000202"), Id("000303"));

        _pessoas =
        [
            new(rafael, "Dr. Rafael Moura", "Urologia", "Regras vigentes: 50% do líquido do particular; 60% do recebido nos convênios; Eletrocardiograma: 40% do recebido nos convênios.",
            [
                new("Consulta em consultório", "Convênio Fictício A · 38 guias", BaseDoRepasse.Recebido, 5412.80m, "60%", 3247.68m, 38),
                new("Consulta em consultório", "Convênio Fictício B · 22 guias", BaseDoRepasse.Recebido, 3300.00m, "60%", 1980.00m, 22),
                new("Eletrocardiograma", "Convênio Fictício A · 23 guias", BaseDoRepasse.Recebido, 2185.00m, "40%", 874.00m, 23),
            ],
            [
                new(MotivoDeFicarDeFora.AguardandoPagamento, 14, 2940.50m, "R$ 2.940,50 em 14 guias ainda não foram pagos pelo convênio. Entram no repasse do mês em que o convênio pagar."),
            ]),
            new(helena, "Dra. Helena Prado", "Clínica geral", "Regras vigentes: 50% do líquido do particular; 50% do faturado nos convênios.",
            [
                new("Consulta em consultório", "Convênio Fictício A · 41 guias", BaseDoRepasse.Faturado, 6150.00m, "50%", 3075.00m, 41),
                new("Consulta em consultório", "Operadora Exemplo · 18 guias", BaseDoRepasse.Faturado, 2880.00m, "50%", 1440.00m, 18),
            ],
            []),
            new(bruna, "Bruna Teixeira", "Psicologia", "Regras vigentes: 50% do líquido do particular; R$ 70,00 por procedimento faturado nos convênios.",
            [
                new("Sessão de psicoterapia", "Convênio Fictício B · 32 guias", BaseDoRepasse.Faturado, 3840.00m, "R$ 70,00 por procedimento", 2240.00m, 32),
            ],
            []),
        ];
        // Clínica popular: a maior parte do repasse vem do particular (balcão e sessões de pacote). Linhas fictícias e fixas.
        var inicioDaCompetencia = new DateOnly(_competencia.Ano, _competencia.Mes, 1);
        for (var i = 0; i < _pessoas.Count; i++) _pessoas[i] = _pessoas[i] with { Producao = ProducaoFicticia(_pessoas[i], i, inicioDaCompetencia) };
        _fechados[bruna] = new RepasseFechado(Guid.NewGuid(), _agora.AddDays(-6), BancoDaPrevia.Usuaria, Guid.NewGuid(), _hoje.AddDays(8));
        _regras =
        [
            new(Guid.NewGuid(), rafael, "Dr. Rafael Moura", "Todos os atendimentos", "60% do recebido nos convênios", TipoDeRepasse.Percentual, 60m, BaseDoRepasse.Recebido, desde, null, true, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), rafael, "Dr. Rafael Moura", "Eletrocardiograma", "40% do recebido nos convênios", TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido, desde, null, true, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), helena, "Dra. Helena Prado", "Todos os atendimentos", "50% do faturado nos convênios", TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Faturado, desde, null, true, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), helena, "Dra. Helena Prado", "Todos os atendimentos", "45% do faturado nos convênios", TipoDeRepasse.Percentual, 45m, BaseDoRepasse.Faturado, desde.AddYears(-1), desde.AddDays(-1), false, BancoDaPrevia.Usuaria),
            new(Guid.NewGuid(), bruna, "Bruna Teixeira", "Todos os atendimentos", "R$ 70,00 por procedimento faturado nos convênios", TipoDeRepasse.ValorFixo, 70m, BaseDoRepasse.Faturado, desde, null, true, BancoDaPrevia.Usuaria),
        ];
        // A regra do particular de cada um: a mesma frase que as linhas do balcão e das sessões mostram.
        _regras.AddRange(new[] { (rafael, "Dr. Rafael Moura"), (helena, "Dra. Helena Prado"), (bruna, "Bruna Teixeira") }.Select(p =>
            new RegraDeRepasseNaLista(Guid.NewGuid(), p.Item1, p.Item2, "Todos os atendimentos", "50% do líquido do particular", TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Recebido, desde, null, true, BancoDaPrevia.Usuaria)));
        _opcoes = new OpcoesDeRegraDeRepasse(
            [new(rafael, "Dr. Rafael Moura", "Urologia"), new(helena, "Dra. Helena Prado", "Clínica geral"), new(bruna, "Bruna Teixeira", "Psicologia")],
            [new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "Convênio Fictício A"), new(Guid.Parse("00000000-0000-0000-0000-0000000000a2"), "Convênio Fictício B"),
                new(Guid.Parse("00000000-0000-0000-0000-0000000000a3"), "Operadora Exemplo"),
                new(Guid.Parse("00000000-0000-0000-0000-0000000000a4"), "Assistência Exemplo")],
            [new(EscolhaDoProcedimento.DoTipo(TipoDeExameDaPrevia), "Ultrassom Exemplo", GrupoDoProcedimento.TipoDeAtendimento, "Tipo de atendimento", NoParticular: true, NoConvenio: false),
                new("10101012", "Consulta em consultório"), new("40101010", "Eletrocardiograma"), new("50000470", "Sessão de psicoterapia")])
        {
            ConveniosDoBalcao = [Guid.Parse("00000000-0000-0000-0000-0000000000a4")],
        };
    }

    public async Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if ((ano, mes) != _competencia) return SoDosDias(ano, mes);
        lock (_trava)
        {
            var linhas = _pessoas.Select(p => new ProfissionalNoRepasse(p.Id, p.Nome, p.Especialidade, p.Total, _fechados.ContainsKey(p.Id) ? SituacaoDoRepasse.Fechado : SituacaoDoRepasse.AFechar, 0)
            {
                FechadoNoDia = _doDia?.FechadosNoMes(p.Id, ano, mes).Sum(f => f.Total) ?? 0m,
                DoParticular = p.Producao.Where(l => l.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote).Sum(l => l.Valor),
                DoConvenio = p.Origens.Sum(o => o.Valor),
                Atendimentos = p.Producao.Count(l => l.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote) + p.Origens.Sum(o => o.Guias),
            }).ToList();
            var abertos = linhas.Where(l => l.Situacao == SituacaoDoRepasse.AFechar).ToList();
            var fechados = _pessoas.Where(p => _fechados.ContainsKey(p.Id)).ToList();
            var fora = _pessoas.Where(p => !_fechados.ContainsKey(p.Id)).SelectMany(p => p.DeFora).ToList();
            // v122 (A25): como no serviço, o total do mês leva o que já foi fechado por dia.
            return new ResumoDosRepasses(ano, mes, linhas.Sum(l => l.Valor + l.FechadoNoDia), abertos.Sum(l => l.Valor), abertos.Count, fechados.Sum(p => p.Total),
                fechados.Count == 0 ? null : fechados.Min(p => _fechados[p.Id].Vencimento), fora.Sum(f => f.Valor), fora.Sum(f => f.Guias), 0, 0, linhas)
                { FechadoPorDia = linhas.Sum(l => l.FechadoNoDia), ConvenioAReceber = fora.Sum(f => f.Guias) };
        }
    }

    /// <summary>Fora da competência da prévia, o mês tem o que veio dos dias: o fechado por dia e o que ficou aberto neles.</summary>
    private ResumoDosRepasses SoDosDias(int ano, int mes)
    {
        var linhas = _pessoas.Select(p => (p, Fechado: _doDia?.FechadosNoMes(p.Id, ano, mes).Sum(f => f.Total) ?? 0m, Abertos: _doDia?.AbertosNoMes(p.Id, ano, mes) ?? []))
            .Where(x => x.Fechado > 0 || x.Abertos.Count > 0)
            .Select(x => new ProfissionalNoRepasse(x.p.Id, x.p.Nome, x.p.Especialidade, x.Abertos.Sum(l => l.Valor),
                x.Abertos.Count > 0 ? SituacaoDoRepasse.AFechar : SituacaoDoRepasse.FechadoNoDia, 0)
            {
                FechadoNoDia = x.Fechado,
                DoParticular = x.Abertos.Sum(l => l.Valor),
                Atendimentos = x.Abertos.Count,
            }).ToList();
        var total = linhas.Sum(l => l.Valor);
        return new ResumoDosRepasses(ano, mes, total + linhas.Sum(l => l.FechadoNoDia), total, linhas.Count(l => l.Valor > 0), 0, null, 0, 0, 0, 0, linhas) { FechadoPorDia = linhas.Sum(l => l.FechadoNoDia) };
    }

    public async Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (_trava)
        {
            if (_pessoas.FirstOrDefault(p => p.Id == profissionalId) is not { } p) return null;
            var doDia = _doDia?.FechadosNoMes(p.Id, ano, mes) ?? [];
            if ((ano, mes) != _competencia)
            {
                var abertos = _doDia?.AbertosNoMes(p.Id, ano, mes) ?? [];
                return doDia.Count == 0 && abertos.Count == 0 ? null : new PreviaDoRepasse(p.Id, p.Nome, p.Especialidade, ano, mes,
                    abertos.Count > 0 ? SituacaoDoRepasse.AFechar : SituacaoDoRepasse.FechadoNoDia, p.Regra, [], [], abertos.Sum(l => l.Valor),
                    FechamentoDeRepasse.ImpedimentoDeData(ano, mes, _hoje), [], null) { FechadosNoDia = doDia, Producao = abertos };
            }
            IReadOnlyList<RepasseEstornado> estornados = _estornados.TryGetValue(p.Id, out var lista) ? lista.ToList() : [];
            return _fechados.TryGetValue(p.Id, out var fechado)
                ? new PreviaDoRepasse(p.Id, p.Nome, p.Especialidade, ano, mes, SituacaoDoRepasse.Fechado, p.Regra, p.Origens, [], p.Total, null, [], fechado)
                    { Estornados = estornados, Producao = p.Producao, TotalDoConvenio = p.Origens.Sum(o => o.Valor), FechadosNoDia = doDia }
                : new PreviaDoRepasse(p.Id, p.Nome, p.Especialidade, ano, mes, SituacaoDoRepasse.AFechar, p.Regra, p.Origens, p.DeFora, p.Total, null, [], null)
                    { Estornados = estornados, Producao = p.Producao, TotalDoConvenio = p.Origens.Sum(o => o.Valor), Ajustes = p.Ajustes, FechadosNoDia = doDia };
        }
    }

    /// <summary>
    /// Issue #10 na prévia: a mesma regra (RegrasDaConferencia) sobre o detalhe. Os valores do convênio aqui são somas, não
    /// linhas: entram no total e no "sem regra", e a conta das linhas fica com os atendimentos.
    /// </summary>
    public async Task<ConferenciaDoRepasse?> ConferirAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default)
    {
        if (await DetalharAsync(profissionalId, ano, mes, ct) is not { Fechamento: null, Impedimento: null } d) return null;
        var entrada = new CDML.Aplicacao.Financeiro.Repasses.EntradaDaConferencia(d.Total, d.Producao, [],
            d.DeFora.Where(f => f.Motivo == MotivoDeFicarDeFora.SemRegra).Sum(f => f.Guias));
        return new ConferenciaDoRepasse(d.ProfissionalId, d.Nome, $"{mes:00}/{ano}", d.Total,
            d.Origens.Sum(o => o.ValorBase) + CDML.Aplicacao.Financeiro.Repasses.RegrasDaConferencia.Base(entrada),
            d.Origens.Sum(o => o.Guias) + CDML.Aplicacao.Financeiro.Repasses.RegrasDaConferencia.QuantosEntram(entrada), d.RegraEmFrase,
            CDML.Aplicacao.Financeiro.Repasses.RegrasDaConferencia.Conferir(entrada), CDML.Aplicacao.Financeiro.Repasses.RegrasDaConferencia.Vencimento(_hoje, null))
        {
            RegrasUsadas = CDML.Aplicacao.Financeiro.Repasses.RegrasDaConferencia.RegrasUsadas(entrada),
        };
    }

    public async Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ajuste);
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNoAjuste(ajuste) is { } faltando) return faltando;
        lock (_trava)
        {
            var i = _pessoas.FindIndex(p => p.Id == ajuste.ProfissionalId);
            if (i < 0 || (ajuste.Ano, ajuste.Mes) != _competencia || _fechados.ContainsKey(ajuste.ProfissionalId))
                return ResultadoDaAcao.Recusado("Ajuste só entra em competência ainda não fechada.");
            var id = Guid.NewGuid();
            var p = _pessoas[i];
            var linha = new LinhaDaProducao(OrigemDaProducao.Ajuste, $"ajuste:{id:N}", null, _hoje, "Ajuste", ajuste.Motivo!.Trim(), 1, ajuste.Valor, null, null, null, "ajuste", ajuste.Valor);
            _pessoas[i] = p with { Producao = [.. p.Producao, linha], Ajustes = [.. p.Ajustes, new AjusteNaTela(id, ajuste.Valor, ajuste.Motivo.Trim(), BancoDaPrevia.Usuaria, _agora)] };
            return ResultadoDaAcao.Feito(FormularioDeRepasse.AjusteIncluido, id);
        }
    }

    public async Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNoEstorno(motivo) is { } faltando) return faltando;
        lock (_trava)
        {
            var i = _pessoas.FindIndex(p => p.Ajustes.Any(a => a.AjusteId == ajusteId));
            if (i < 0) return ResultadoDaAcao.Recusado("Ajuste não encontrado ou já cancelado.");
            var p = _pessoas[i];
            _pessoas[i] = p with { Producao = p.Producao.Where(l => l.ChaveDeOrigem != $"ajuste:{ajusteId:N}").ToList(), Ajustes = p.Ajustes.Where(a => a.AjusteId != ajusteId).ToList() };
            return ResultadoDaAcao.Feito(FormularioDeRepasse.AjusteCancelado, ajusteId);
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

    public async Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (FechamentoDeRepasse.ImpedimentoDeData(ano, mes, _hoje) is { } cedo) return new PreviaDoLoteDeRepasse(ano, mes, cedo, [], []);
        if ((ano, mes) != _competencia) return new PreviaDoLoteDeRepasse(ano, mes, null, [], []);
        lock (_trava)
        {
            var prontos = _pessoas.Where(p => !_fechados.ContainsKey(p.Id)).Select(p => new RepasseProntoNoLote(p.Id, p.Nome, p.Total,
                p.Producao.Where(l => l.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote).Sum(l => l.Valor), p.Origens.Sum(o => o.Valor),
                p.Producao.Count(l => l.Origem is OrigemDaProducao.Particular or OrigemDaProducao.SessaoDePacote) + p.Origens.Sum(o => o.Guias))).ToList();
            var fora = _pessoas.Where(p => _fechados.ContainsKey(p.Id)).Select(p => new RepasseForaDoLote(p.Id, p.Nome, p.Total, MotivoDeFicarForaDoLote.JaFechado,
                $"Já fechado por {_fechados[p.Id].FechadoPor} em {_fechados[p.Id].FechadoEm:dd/MM/yyyy}. A conta a pagar está em Contas a pagar.")).ToList();
            return new PreviaDoLoteDeRepasse(ano, mes, null, prontos, fora);
        }
    }

    public async Task<RespostaDoLote> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNoLote(pedido) is { } faltando) return new RespostaDoLote(faltando, null);
        if (pedido.Vencimento < _hoje) return new RespostaDoLote(CadastrosDoFaturamentoDaPrevia.Erro("Vencimento", "O vencimento da conta a pagar não pode ser antes de hoje."), null);
        lock (_trava)
        {
            if (pedido.ChaveDeIdempotencia is { } chave && _lotes.TryGetValue(chave, out var repetido))
                return new RespostaDoLote(ResultadoDaAcao.Feito(FormularioDeRepasse.FraseDoLote(repetido)), repetido);
            var itens = new List<RepasseNoLote>();
            foreach (var id in pedido.Profissionais.Distinct())
            {
                if ((pedido.Ano, pedido.Mes) != _competencia || _pessoas.FirstOrDefault(p => p.Id == id) is not { } pessoa)
                {
                    itens.Add(new RepasseNoLote(id, "Profissional", DesfechoNoLote.Recusado, 0m, null, "Não há valor de repasse a fechar neste mês."));
                    continue;
                }

                if (_fechados.TryGetValue(pessoa.Id, out var ja))
                {
                    itens.Add(new RepasseNoLote(pessoa.Id, pessoa.Nome, DesfechoNoLote.JaFechado, pessoa.Total, ja.FechamentoId,
                        $"Já estava fechado por {ja.FechadoPor} em {ja.FechadoEm:dd/MM/yyyy}: este lote não mexeu nele."));
                    continue;
                }

                var fechado = new RepasseFechado(Guid.NewGuid(), _agora, BancoDaPrevia.Usuaria, Guid.NewGuid(), pedido.Vencimento);
                _fechados[pessoa.Id] = fechado;
                itens.Add(new RepasseNoLote(pessoa.Id, pessoa.Nome, DesfechoNoLote.Fechado, pessoa.Total, fechado.FechamentoId,
                    $"Fechado: conta a pagar de {CDML.Web.Design.Formato.Dinheiro(pessoa.Total)} gerada."));
            }

            var lote = new ResultadoDoLoteDeRepasse(pedido.Ano, pedido.Mes, itens);
            if (pedido.ChaveDeIdempotencia is { } nova) _lotes[nova] = lote;
            return new RespostaDoLote(ResultadoDaAcao.Feito(FormularioDeRepasse.FraseDoLote(lote)), lote);
        }
    }

    public async Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (FormularioDeRepasse.FaltandoNoEstorno(motivo) is { } faltando) return faltando;
        if (_doDia?.Estornar(fechamentoId, motivo!) is { } doDia) return doDia;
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
        var (codigo, tipoDeAtendimentoId, natureza) = EscolhaDoProcedimento.Ler(nova.CodigoDoProcedimento);
        if (tipoDeAtendimentoId is not null && (nova.ConvenioId is { } comGuia ? !_opcoes.ConveniosDoBalcao.Contains(comGuia) : nova.Origem == OrigemDaRegra.Convenio))
            return CadastrosDoFaturamentoDaPrevia.Erro("Procedimento", "Tipo de atendimento só vale para o particular e para convênio sem guia.");
        RegraDeRepasse criada;
        try
        {
            // As recusas de valor são as do domínio (as mesmas frases da produção).
            criada = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(nova.ProfissionalId, nova.ConvenioId, codigo, procedimento, nova.Tipo, nova.Valor, nova.Base, nova.VigenteDe,
                tipoDeAtendimentoId is not null && nova.ConvenioId is null ? OrigemDaRegra.Particular : nova.Origem, natureza, nova.CalculoDoParticular, tipoDeAtendimentoId),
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
        public IReadOnlyList<LinhaDaProducao> Producao { get; init; } = [];

        public IReadOnlyList<AjusteNaTela> Ajustes { get; init; } = [];

        public decimal Total => Origens.Sum(o => o.Valor) + Producao.Sum(l => l.Valor);
    }

    private static readonly string[] Pacientes = ["Beatriz Montenegro", "Caetano Rios", "Eduarda Fontes", "Fábio Lacerda", "Giovana Teles", "Heitor Bastos", "Iara Moreira", "Júlio Paranhos"];

    /// <summary>Atendimentos particulares pagos no balcão (50% de R$ 180,00) e duas sessões de pacote (50% de R$ 90,00), por profissional.</summary>
    private static List<LinhaDaProducao> ProducaoFicticia(Pessoa p, int indice, DateOnly inicio)
    {
        var linhas = new List<LinhaDaProducao>();
        for (var i = 0; i < 8 - (indice * 2); i++)
        {
            var dia = inicio.AddDays(2 + (i * 3));
            var paciente = Pacientes[(i + indice) % Pacientes.Length];
            linhas.Add(new LinhaDaProducao(OrigemDaProducao.Particular, $"previa:{p.Id:N}:{i}", Guid.NewGuid(), dia, "Consulta particular", $"{paciente} · recibo {dia:MM}{i + 101:D3}/{dia.Year}",
                1, 180m, null, TipoDeRepasse.Percentual, 50m, "50% do líquido do particular", 90m));
        }

        for (var i = 0; i < 2; i++)
        {
            var dia = inicio.AddDays(5 + (i * 7));
            linhas.Add(new LinhaDaProducao(OrigemDaProducao.SessaoDePacote, $"previa:{p.Id:N}:p{i}", Guid.NewGuid(), dia, "Sessão de pacote", $"{Pacientes[(i + 3 + indice) % Pacientes.Length]} · Fisioterapia · 10 sessões",
                1, 90m, null, TipoDeRepasse.Percentual, 50m, "50% do líquido do particular", 45m));
        }

        return linhas;
    }
}
