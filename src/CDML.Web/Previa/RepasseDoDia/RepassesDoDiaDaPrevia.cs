using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>
/// O repasse do dia na prévia (Telas__Previa=true): dados inventados em memória, com os mesmos profissionais fictícios de
/// <see cref="RepassesDaPrevia"/>. Hoje: dois a fechar e um já fechado de manhã, com uma consulta que chegou depois (o segundo
/// fechamento do dia leva só ela). Ontem: um fechado e um que ficou para trás. Os outros dias estão vazios. Nada daqui é regra de
/// produção: as contas já vêm feitas e as recusas repetem as frases do serviço real. O estorno chega pelo IRepasses da prévia.
/// </summary>
public sealed class RepassesDoDiaDaPrevia : IRepassesDoDia
{
    /// <summary>Limite de aprovação inventado da prévia: mostra as duas frases, a da conta liberada e a da que aguarda.</summary>
    private const decimal LimiteDeAprovacao = 200m;

    private readonly object _trava = new();
    private readonly IRelogio _relogio;
    private readonly List<Pessoa> _pessoas;
    private readonly List<Item> _itens = [];
    private readonly List<FechamentoDoDia> _fechamentos = [];
    private readonly Dictionary<Guid, Guid> _donoDoFechamento = [];
    private readonly List<(Guid Profissional, RepasseEstornado Estorno, DateOnly Dia)> _estornados = [];
    private readonly Dictionary<Guid, ResultadoDoLoteDeRepasse> _lotes = [];
    private readonly List<(Item Item, CorrecaoDoDia Correcao)> _correcoes = [];

    public RepassesDoDiaDaPrevia(IRelogio relogio, CadastrosDoFaturamentoDaPrevia cadastros)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(cadastros);
        _relogio = relogio;
        Guid Id(string numero) { lock (cadastros.Trava) return cadastros.Profissionais.First(p => p.NumeroNoConselho == numero).ProfissionalId; }
        var (rafael, helena, bruna) = (new Pessoa(Id("000202"), "Dr. Rafael Moura", "Urologia"), new Pessoa(Id("000101"), "Dra. Helena Prado", "Clínica geral"),
            new Pessoa(Id("000303"), "Bruna Teixeira", "Psicologia"));
        _pessoas = [rafael, helena, bruna];

        var hoje = relogio.Hoje;
        var ontem = hoje.AddDays(-1);
        Consultas(rafael, hoje, 3, 0);
        Consultas(helena, hoje, 2, 3);
        _itens.Add(new Item(helena.Id, hoje, Linha(helena, hoje, 9, OrigemDaProducao.SessaoDePacote, "Sessão de pacote", $"{Pacientes[5]} · Fisioterapia · 10 sessões", 90m, 45m)));
        // Bruna: fechado cedo (duas consultas) e uma consulta que chegou depois, a fechar num segundo fechamento do mesmo dia.
        Consultas(bruna, hoje, 3, 6);
        var cedo = relogio.Agora - TimeSpan.FromMinutes(Math.Min(90, Formato.NaClinica(relogio.Agora).TimeOfDay.TotalMinutes / 2));
        Fechar(bruna.Id, hoje, _itens.Where(i => i.Profissional == bruna.Id).Take(2).ToList(), cedo, BancoDaPrevia.Usuaria, hoje);
        Consultas(rafael, ontem, 4, 1);
        Fechar(rafael.Id, ontem, _itens.Where(i => i.Profissional == rafael.Id && i.Dia == ontem).ToList(), relogio.Agora.AddHours(-16), BancoDaPrevia.Usuaria, ontem);
        Consultas(helena, ontem, 2, 4);
    }

    public async Task<ResumoDoDia> ResumirDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (_trava)
        {
            var linhas = _pessoas.Where(p => _itens.Any(i => i.Profissional == p.Id && i.Dia == dia)).Select(p =>
            {
                var aFechar = AFechar(p.Id, dia);
                var fechamentos = Vigentes(p.Id, dia);
                return new ProfissionalNoDia(p.Id, p.Nome, p.Especialidade, aFechar.Sum(i => i.Linha.Valor), fechamentos.Sum(f => f.Total), aFechar.Count, fechamentos.Count);
            }).ToList();
            return new ResumoDoDia(dia, linhas.Sum(l => l.AFechar), linhas.Sum(l => l.Fechado), linhas.Count(l => l.AFechar > 0),
                FechamentoDeRepasse.ImpedimentoDoDia(dia, _relogio.Hoje), linhas);
        }
    }

    public async Task<PreviaDoDia?> DetalharDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (_trava)
        {
            if (_pessoas.FirstOrDefault(p => p.Id == profissionalId) is not { } p) return null;
            var aFechar = AFechar(p.Id, dia).Select(i => i.Linha).ToList();
            var impedimento = FechamentoDeRepasse.ImpedimentoDoDia(dia, _relogio.Hoje) ?? (aFechar.Count == 0 ? "Não há valor de repasse a fechar neste dia." : null);
            return new PreviaDoDia(p.Id, p.Nome, p.Especialidade, dia, "Regra do particular: 50% do líquido.", aFechar, aFechar.Sum(l => l.Valor), [], impedimento, [],
                Vigentes(p.Id, dia).OrderByDescending(f => f.FechadoEm).ToList(),
                _estornados.Where(e => e.Profissional == p.Id && e.Dia == dia).Select(e => e.Estorno).ToList())
            {
                Correcoes = _correcoes.Where(c => c.Item.Profissional == p.Id && c.Item.Dia == dia && c.Item.Fechamento is null).Select(c => c.Correcao).ToList(),
            };
        }
    }

    /// <summary>v121: a correção na prévia usa a mesma regra do domínio (<see cref="AjusteDeRepasse.CorrigirLinhaDoDia"/>); a linha fica, a correção entra ao lado.</summary>
    public async Task<ResultadoDaAcao> CorrigirLinhaAsync(PedidoDeCorrecaoDoDia pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        await Espera.Curta(ct);
        if (FormularioDoRepasseDoDia.FaltandoNaCorrecao(pedido) is { } faltando) return faltando;
        if (FechamentoDeRepasse.ImpedimentoDoDia(pedido.Dia, _relogio.Hoje) is { } cedo) return CadastrosDoFaturamentoDaPrevia.Erro("Dia", cedo);
        lock (_trava)
        {
            var aFechar = AFechar(pedido.ProfissionalId, pedido.Dia);
            if (aFechar.FirstOrDefault(i => i.Linha.ChaveDeOrigem == pedido.ChaveDaLinha && AjusteDeRepasse.Corrigivel(i.Linha.Origem)) is not { } item)
                return CadastrosDoFaturamentoDaPrevia.Erro("Linha", "Esta linha não está mais a fechar neste dia: recarregue a tela.");
            var atual = item.Linha.Valor + _correcoes.Where(c => c.Item.Fechamento is null && c.Correcao.ChaveDaLinha == pedido.ChaveDaLinha).Sum(c => c.Correcao.Valor);
            if (atual != pedido.ValorVisto) return CadastrosDoFaturamentoDaPrevia.Erro("Linha", FormularioDoRepasseDoDia.LinhaMudou);
            AjusteDeRepasse ajuste;
            try
            {
                ajuste = AjusteDeRepasse.CorrigirLinhaDoDia(pedido.ProfissionalId, pedido.Dia, pedido.ChaveDaLinha, atual, pedido.ValorCerto!.Value, pedido.Motivo,
                    new Autor(null, BancoDaPrevia.Usuaria), _relogio.Agora);
            }
            catch (RegraVioladaException ex)
            {
                return CadastrosDoFaturamentoDaPrevia.Erro(ex.Campo is { Length: > 0 } c ? char.ToUpperInvariant(c[0]) + c[1..] : "Valor", ex.Message);
            }

            var novo = new Item(pedido.ProfissionalId, pedido.Dia, ajuste.ComoLinha());
            _itens.Add(novo);
            _correcoes.Add((novo, new CorrecaoDoDia(ajuste.Id, pedido.ChaveDaLinha, ajuste.ChaveDeOrigem, ajuste.Valor, ajuste.Motivo, ajuste.CriadoPorNome, ajuste.CriadoEm)));
            return ResultadoDaAcao.Feito(FormularioDoRepasseDoDia.Corrigido, ajuste.Id);
        }
    }

    public async Task<ResultadoDaAcao> DesfazerCorrecaoAsync(Guid ajusteId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (FormularioDoRepasseDoDia.FaltandoNoDesfazer(motivo) is { } faltando) return faltando;
        lock (_trava)
        {
            if (_correcoes.FirstOrDefault(c => c.Correcao.AjusteId == ajusteId) is not { Item: not null } achada)
                return ResultadoDaAcao.Recusado("Correção não encontrada: recarregue a tela.");
            if (achada.Item.Fechamento is not null)
                return CadastrosDoFaturamentoDaPrevia.Erro("Ajuste", "Esta correção já está num fechamento: para tirá-la, reabra o fechamento.");
            _correcoes.Remove(achada);
            _itens.Remove(achada.Item);
            return ResultadoDaAcao.Feito(FormularioDoRepasseDoDia.Desfeito);
        }
    }

    public async Task<ResultadoDaAcao> FecharDiaAsync(PedidoDeFechamentoDoDia pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        await Espera.Curta(ct);
        if (FormularioDoRepasseDoDia.FaltandoNoFechamento(pedido) is { } faltando) return faltando;
        var hoje = _relogio.Hoje;
        if (pedido.Vencimento < hoje) return CadastrosDoFaturamentoDaPrevia.Erro("Vencimento", "O vencimento da conta a pagar não pode ser antes de hoje.");
        if (FechamentoDeRepasse.ImpedimentoDoDia(pedido.Dia, hoje) is { } cedo) return CadastrosDoFaturamentoDaPrevia.Erro("Dia", cedo);
        lock (_trava)
        {
            if (_pessoas.All(p => p.Id != pedido.ProfissionalId)) return ResultadoDaAcao.Recusado("Profissional não encontrado. Recarregue o dia.");
            var itens = AFechar(pedido.ProfissionalId, pedido.Dia);
            if (itens.Count == 0) return CadastrosDoFaturamentoDaPrevia.Erro("Dia", "Não há valor de repasse a fechar neste dia.");
            var f = Fechar(pedido.ProfissionalId, pedido.Dia, itens, _relogio.Agora, BancoDaPrevia.Usuaria, pedido.Vencimento!.Value);
            return ResultadoDaAcao.Feito(FormularioDoRepasseDoDia.Fechado, f.FechamentoId);
        }
    }

    public async Task<PreviaDoLoteDeRepasse> PreverLoteDoDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (FechamentoDeRepasse.ImpedimentoDoDia(dia, _relogio.Hoje) is { } cedo) return new PreviaDoLoteDeRepasse(dia.Year, dia.Month, cedo, [], []) { Dia = dia };
        lock (_trava)
        {
            var comDia = _pessoas.Where(p => _itens.Any(i => i.Profissional == p.Id && i.Dia == dia)).ToList();
            var prontos = comDia.Select(p => (p, AFechar(p.Id, dia))).Where(x => x.Item2.Count > 0)
                .Select(x => new RepasseProntoNoLote(x.p.Id, x.p.Nome, x.Item2.Sum(i => i.Linha.Valor), x.Item2.Sum(i => i.Linha.Valor), 0m, x.Item2.Count)).ToList();
            var fora = comDia.Where(p => AFechar(p.Id, dia).Count == 0 && Vigentes(p.Id, dia).Count > 0).Select(p =>
            {
                var ultimo = Vigentes(p.Id, dia).MaxBy(f => f.FechadoEm)!;
                return new RepasseForaDoLote(p.Id, p.Nome, Vigentes(p.Id, dia).Sum(f => f.Total), MotivoDeFicarForaDoLote.JaFechado,
                    $"Já fechado por {ultimo.FechadoPor} em {Formato.DataHora(ultimo.FechadoEm)}. A conta a pagar está em Contas a pagar.");
            }).ToList();
            return new PreviaDoLoteDeRepasse(dia.Year, dia.Month, null, prontos, fora) { Dia = dia };
        }
    }

    public async Task<RespostaDoLote> FecharDiaEmLoteAsync(PedidoDeFechamentoDoDiaEmLote pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        await Espera.Curta(ct);
        if (FormularioDoRepasseDoDia.FaltandoNoLote(pedido) is { } faltando) return new RespostaDoLote(faltando, null);
        var hoje = _relogio.Hoje;
        if (pedido.Vencimento < hoje) return new RespostaDoLote(CadastrosDoFaturamentoDaPrevia.Erro("Vencimento", "O vencimento da conta a pagar não pode ser antes de hoje."), null);
        if (FechamentoDeRepasse.ImpedimentoDoDia(pedido.Dia, hoje) is { } cedo) return new RespostaDoLote(CadastrosDoFaturamentoDaPrevia.Erro("Dia", cedo), null);
        lock (_trava)
        {
            if (pedido.ChaveDeIdempotencia is { } chave && _lotes.TryGetValue(chave, out var repetido))
                return new RespostaDoLote(ResultadoDaAcao.Feito(FormularioDeRepasse.FraseDoLote(repetido)), repetido);
            var itens = new List<RepasseNoLote>();
            foreach (var id in pedido.Profissionais.Distinct())
            {
                var pessoa = _pessoas.FirstOrDefault(p => p.Id == id);
                List<Item> aFechar = pessoa is null ? [] : AFechar(id, pedido.Dia);
                var valor = aFechar.Sum(i => i.Linha.Valor);
                if (pessoa is null || (aFechar.Count == 0 && Vigentes(id, pedido.Dia).Count == 0))
                    itens.Add(new RepasseNoLote(id, pessoa?.Nome ?? "Profissional", DesfechoNoLote.Recusado, 0m, null, "Não há valor de repasse a fechar neste dia."));
                else if (aFechar.Count == 0)
                    itens.Add(new RepasseNoLote(id, pessoa.Nome, DesfechoNoLote.JaFechado, Vigentes(id, pedido.Dia).Sum(f => f.Total), null, "Já estava fechado: este lote não mexeu nele."));
                else if (pedido.ValoresDaPrevia is { } vistos && vistos.TryGetValue(id, out var visto) && visto != valor)
                    itens.Add(new RepasseNoLote(id, pessoa.Nome, DesfechoNoLote.Recusado, valor, null, PedidoDeFechamentoEmLote.FraseValorMudou));
                else
                {
                    var f = Fechar(id, pedido.Dia, aFechar, _relogio.Agora, BancoDaPrevia.Usuaria, pedido.Vencimento!.Value);
                    itens.Add(new RepasseNoLote(id, pessoa.Nome, DesfechoNoLote.Fechado, valor, f.FechamentoId,
                        $"Fechado: conta a pagar de {Formato.Dinheiro(valor)} gerada{(f.AguardaAprovacao ? " e aguarda aprovação" : string.Empty)}."));
                }
            }

            var lote = new ResultadoDoLoteDeRepasse(pedido.Dia.Year, pedido.Dia.Month, itens) { Dia = pedido.Dia };
            if (pedido.ChaveDeIdempotencia is { } nova) _lotes[nova] = lote;
            return new RespostaDoLote(ResultadoDaAcao.Feito(FormularioDeRepasse.FraseDoLote(lote)), lote);
        }
    }

    /// <summary>
    /// O estorno de um fechamento do dia (chamado pelo IRepasses da prévia): o fechamento sai, o que ele levou volta a fechar e o
    /// estornado fica à vista, com quem e por quê. Nulo quando o fechamento não é do dia (o do mês segue no IRepasses).
    /// </summary>
    internal ResultadoDaAcao? Estornar(Guid fechamentoId, string motivo)
    {
        lock (_trava)
        {
            if (_estornados.FirstOrDefault(e => e.Estorno.FechamentoId == fechamentoId) is { Estorno: { } ja })
                return CadastrosDoFaturamentoDaPrevia.Erro("Fechamento", $"Este dia já foi reaberto por {ja.EstornadoPor} em {Formato.Data(DateOnly.FromDateTime(Formato.NaClinica(ja.EstornadoEm).DateTime))}.");
            if (_fechamentos.FirstOrDefault(f => f.FechamentoId == fechamentoId) is not { } f) return null;
            _fechamentos.Remove(f);
            foreach (var i in _itens.Where(i => i.Fechamento == fechamentoId)) i.Fechamento = null;
            _estornados.Insert(0, (_donoDoFechamento[fechamentoId], new RepasseEstornado(fechamentoId, f.Total, f.FechadoEm, f.FechadoPor, _relogio.Agora, BancoDaPrevia.Usuaria, motivo.Trim()), f.Dia));
            return ResultadoDaAcao.Feito(FormularioDeRepasse.Estornado);
        }
    }

    /// <summary>Os fechamentos do dia vigentes do profissional no mês (o "Fechado por dia" da visão Mês).</summary>
    internal IReadOnlyList<FechamentoDoDia> FechadosNoMes(Guid profissionalId, int ano, int mes)
    {
        lock (_trava) return _fechamentos.Where(f => _donoDoFechamento[f.FechamentoId] == profissionalId && f.Dia.Year == ano && f.Dia.Month == mes).OrderByDescending(f => f.FechadoEm).ToList();
    }

    /// <summary>O que ainda está aberto nos dias do mês: o motor de verdade conta no "A fechar" do mês.</summary>
    internal IReadOnlyList<LinhaDaProducao> AbertosNoMes(Guid profissionalId, int ano, int mes)
    {
        lock (_trava) return _itens.Where(i => i.Profissional == profissionalId && i.Dia.Year == ano && i.Dia.Month == mes && i.Fechamento is null).Select(i => i.Linha).OrderBy(l => l.Data).ToList();
    }

    private List<Item> AFechar(Guid profissionalId, DateOnly dia) => _itens.Where(i => i.Profissional == profissionalId && i.Dia == dia && i.Fechamento is null).ToList();

    private List<FechamentoDoDia> Vigentes(Guid profissionalId, DateOnly dia) => _fechamentos.Where(f => f.Dia == dia && _donoDoFechamento[f.FechamentoId] == profissionalId).ToList();

    private FechamentoDoDia Fechar(Guid profissionalId, DateOnly dia, IReadOnlyList<Item> itens, DateTimeOffset quando, string quem, DateOnly vencimento)
    {
        var total = itens.Sum(i => i.Linha.Valor);
        var f = new FechamentoDoDia(Guid.NewGuid(), dia, total, quando, quem, Guid.NewGuid(), vencimento, itens.Select(i => i.Linha).ToList())
        {
            AguardaAprovacao = total > LimiteDeAprovacao,
            Conta = $"Repasse do dia {dia:dd/MM/yyyy} · {_pessoas.First(p => p.Id == profissionalId).Nome}",
        };
        foreach (var i in itens) i.Fechamento = f.FechamentoId;
        _fechamentos.Add(f);
        _donoDoFechamento[f.FechamentoId] = profissionalId;
        return f;
    }

    private void Consultas(Pessoa p, DateOnly dia, int quantas, int primeiroPaciente)
    {
        for (var i = 0; i < quantas; i++)
            _itens.Add(new Item(p.Id, dia, Linha(p, dia, i, OrigemDaProducao.Particular, "Consulta particular",
                $"{Pacientes[(primeiroPaciente + i) % Pacientes.Length]} · recibo {dia:dd}{i + 201:D3}/{dia.Year}", 180m, 90m)));
    }

    private static LinhaDaProducao Linha(Pessoa p, DateOnly dia, int i, OrigemDaProducao origem, string descricao, string detalhe, decimal baseDoRepasse, decimal valor) =>
        new(origem, $"previa-dia:{p.Id:N}:{dia:yyyyMMdd}:{i}", Guid.NewGuid(), dia, descricao, detalhe, 1, baseDoRepasse, null, TipoDeRepasse.Percentual, 50m, "50% do líquido do particular", valor);

    private static readonly string[] Pacientes = ["Lívia Andrade", "Otávio Siqueira", "Renata Cunha", "Samuel Prates", "Tereza Galvão", "Vicente Amaral", "Yara Nogueira", "Murilo Pacheco"];

    private sealed record Pessoa(Guid Id, string Nome, string Especialidade);

    /// <summary>Um atendimento do dia (particular ou sessão de pacote) e o fechamento que o levou; nulo, ainda a fechar.</summary>
    private sealed class Item(Guid profissional, DateOnly dia, LinhaDaProducao linha)
    {
        public Guid Profissional { get; } = profissional;
        public DateOnly Dia { get; } = dia;
        public LinhaDaProducao Linha { get; } = linha;
        public Guid? Fechamento { get; set; }
    }
}
