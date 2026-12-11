using System.Collections.Concurrent;
using System.Text;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;
using M = CDML.Aplicacao.Financeiro;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O caixa do dia sobre IServicoDeCaixa: a sessão de quem está logado, na conta "caixa físico".</summary>
public sealed class CaixaSobreOMotor(IServicoDeCaixa caixa, IServicoDeCadastrosFinanceiros cadastros) : ICaixaDoDia
{
    public async Task<CaixaDoDia> LerAsync(DateOnly dia, CancellationToken ct = default)
    {
        var s = await caixa.ObterMeuCaixaAsync(ct);
        // G2/G8 (teste do gestor, 24/11; decisão do Chefe: a gaveta é UMA da clínica): sem caixa próprio, a tela mostra a gaveta
        // aberta por outra pessoa (quem e desde quando), não "não aberto" com o saldo da conta como se fosse a abertura.
        IReadOnlyList<ItemDeSessaoDeCaixa> doDia = s is null ? await caixa.ListarSessoesAsync(dia, dia, null, ct) : [];
        if (s is null && doDia.Where(x => x.FechadaEm is null).OrderByDescending(x => x.AbertaEm).FirstOrDefault() is { } aberta)
            s = await caixa.ObterSessaoAsync(aberta.SessaoId, ct);
        if (s is null && doDia.Where(x => x.FechadaEm is not null).OrderByDescending(x => x.AbertaEm).FirstOrDefault() is { } fechada)
            s = await caixa.ObterSessaoAsync(fechada.SessaoId, ct);
        if (s is null)
        {
            var conta = (await cadastros.ListarContasAsync(false, ct)).FirstOrDefault(c => c.Tipo == CDML.Dominio.Cadastros.TipoDeContaFinanceira.CaixaFisico);
            return new(dia, EstadoDoCaixa.NaoAberto, null, null, conta?.SaldoAtual ?? 0, [], [], 0, 0, 0, null, null, null);
        }
        var movimentos = s.Movimentos.Where(m => !m.Estornado).OrderBy(m => m.RegistradoEm).Select(m => new MovimentoDeCaixa(m.RegistradoEm, m.Tipo switch
        {
            TipoDeMovimento.Recebimento => TipoDeMovimentoDeCaixa.Recebimento,
            TipoDeMovimento.Pagamento => TipoDeMovimentoDeCaixa.Pagamento,
            // G24: a falta contada na abertura aparecia como "Sangria" e não somava nas saídas (de fato não é saída).
            TipoDeMovimento.DiferencaDeCaixa => TipoDeMovimentoDeCaixa.DiferencaDeCaixa,
            _ => m.Valor >= 0 ? TipoDeMovimentoDeCaixa.Suprimento : TipoDeMovimentoDeCaixa.Sangria
        }, m.Descricao, null, m.Tipo == TipoDeMovimento.Pagamento ? -Math.Abs(m.Valor) : m.Valor, s.Operador)).ToList();
        return new(dia, s.Aberto ? EstadoDoCaixa.Aberto : EstadoDoCaixa.Fechado, s.AbertoEm, s.Operador, s.ContadoNaAbertura, movimentos, [], s.Entradas, s.Saidas,
            s.SaldoEsperado, s.ContadoNoFechamento, s.Diferenca, s.Justificativa);
    }

    public async Task<IReadOnlyList<OpcaoDeCadastro>> ContasParaTransferirAsync(CancellationToken ct = default)
        => (await cadastros.ListarContasAsync(false, ct)).Where(c => c.Tipo != CDML.Dominio.Cadastros.TipoDeContaFinanceira.CaixaFisico).Select(c => new OpcaoDeCadastro(c.Id, c.Nome)).ToList();

    public async Task<ResultadoDaAcao> AbrirAsync(decimal? saldoInicial, string? justificativa, CancellationToken ct = default)
    {
        if (saldoInicial is not >= 0) return ResultadoDaAcao.Recusado("Nada foi aberto.", new Dictionary<string, string> { ["SaldoInicial"] = "Conte o dinheiro da gaveta e informe o valor (pode ser 0,00)." });
        var conta = (await cadastros.ListarContasAsync(false, ct)).FirstOrDefault(c => c.Tipo == CDML.Dominio.Cadastros.TipoDeContaFinanceira.CaixaFisico);
        if (conta is null) return ResultadoDaAcao.Recusado("Não há conta de caixa cadastrada. Cadastre o caixa da recepção em Configuração, Cadastros.");
        return Traducao.Acao(await caixa.AbrirAsync(conta.Id, saldoInicial.Value, string.IsNullOrWhiteSpace(justificativa) ? null : justificativa.Trim(), ct),
            $"Caixa aberto com {Formato.Dinheiro(saldoInicial.Value)}.", new Dictionary<string, string> { ["contado"] = "SaldoInicial", ["justificativa"] = "Justificativa" });
    }

    public async Task<ResultadoDaAcao> SuprimentoAsync(decimal? valor, string? motivo, Guid? contaDeOrigemId, Guid chaveDeIdempotencia, CancellationToken ct = default)
    {
        if (Traducao.Faltando((valor is not > 0, "Valor", "Informe o valor."), (contaDeOrigemId is null, "Conta", "Escolha de onde veio o dinheiro.")) is { } falta) return falta;
        var r = Traducao.Acao(await caixa.RegistrarSuprimentoAsync(contaDeOrigemId!.Value, valor!.Value, motivo, chaveDeIdempotencia, ct), $"Suprimento de {Formato.Dinheiro(valor.Value)} registrado.",
            new Dictionary<string, string> { ["valor"] = "Valor", ["descricao"] = "Motivo" });
        return r.Ok ? r with { Valor = valor.Value } : r;
    }

    public async Task<ResultadoDaAcao> SangriaAsync(decimal? valor, string? motivo, Guid? contaDeDestinoId, Guid chaveDeIdempotencia, CancellationToken ct = default)
    {
        if (Traducao.Faltando((valor is not > 0, "Valor", "Informe o valor."), (contaDeDestinoId is null, "Conta", "Escolha para onde o dinheiro foi.")) is { } falta) return falta;
        return Traducao.Acao(await caixa.RegistrarSangriaAsync(contaDeDestinoId!.Value, valor!.Value, motivo, chaveDeIdempotencia, ct), $"Sangria de {Formato.Dinheiro(valor.Value)} registrada.",
            new Dictionary<string, string> { ["valor"] = "Valor", ["descricao"] = "Motivo" });
    }

    public async Task<ResultadoDaAcao> FecharAsync(decimal? contado, string? justificativa, CancellationToken ct = default)
    {
        if (contado is not >= 0) return ResultadoDaAcao.Recusado("Nada foi fechado.", new Dictionary<string, string> { ["Contado"] = "Conte o dinheiro da gaveta e informe o valor." });
        var r = await caixa.FecharAsync(contado.Value, justificativa, ct);
        var feito = r.Valor is { Diferenca: { } d } && d != 0 ? $"Caixa fechado com diferença de {Formato.Dinheiro(d)}, justificada." : "Caixa fechado. O contado bateu com o esperado.";
        return Traducao.Acao(r, feito, new Dictionary<string, string> { ["contado"] = "Contado", ["justificativa"] = "Justificativa" });
    }
}

/// <summary>A conciliação sobre IServicoDeConciliacao. Guarda, por conexão, o par sugerido de cada linha e a prévia lida.</summary>
/// <summary>
/// O que a conciliação lembra ENTRE cliques (a sugestão de cada linha e a prévia da importação), fora do escopo da operação:
/// cada chamada abre um escopo novo (PorOperacao). Chaves são Guid aleatórios; nada passa de 2 horas.
/// </summary>
public sealed class MemoriaDaConciliacao(IRelogio relogio)
{
    private static readonly TimeSpan Validade = TimeSpan.FromHours(2);
    private readonly ConcurrentDictionary<Guid, (Guid Movimento, DateTimeOffset Em)> _sugeridoDaLinha = new();
    private readonly ConcurrentDictionary<Guid, ((Guid Conta, M.PreviaDaImportacao Previa, FormatoDeExtrato Formato, MapeamentoDePlanilha? Mapa) Dado, DateTimeOffset Em)> _previas = new();

    public void Sugerir(Guid linha, Guid movimento) { Limpar(); _sugeridoDaLinha[linha] = (movimento, relogio.Agora); }

    public bool Sugerido(Guid linha, out Guid movimento)
    {
        var ok = _sugeridoDaLinha.TryGetValue(linha, out var v) && relogio.Agora - v.Em < Validade;
        movimento = ok ? v.Movimento : Guid.Empty;
        return ok;
    }

    public void GuardarPrevia(Guid id, (Guid Conta, M.PreviaDaImportacao Previa, FormatoDeExtrato Formato, MapeamentoDePlanilha? Mapa) previa) { Limpar(); _previas[id] = (previa, relogio.Agora); }

    public bool TirarPrevia(Guid id, out (Guid Conta, M.PreviaDaImportacao Previa, FormatoDeExtrato Formato, MapeamentoDePlanilha? Mapa) previa)
    {
        var ok = _previas.TryRemove(id, out var v) && relogio.Agora - v.Em < Validade;
        previa = ok ? v.Dado : default;
        return ok;
    }

    private void Limpar()
    {
        var limite = relogio.Agora - Validade;
        foreach (var (k, v) in _sugeridoDaLinha) if (v.Em < limite) _sugeridoDaLinha.TryRemove(k, out _);
        foreach (var (k, v) in _previas) if (v.Em < limite) _previas.TryRemove(k, out _);
    }
}

public sealed class ConciliacaoSobreOMotor(IServicoDeConciliacao conciliacao, IServicoDeCadastrosFinanceiros cadastros, MemoriaDaConciliacao memoria) : IConciliacao
{

    public async Task<IReadOnlyList<OpcaoDeCadastro>> ContasAsync(CancellationToken ct = default)
        => (await cadastros.ListarContasAsync(false, ct)).Where(c => c.Tipo != CDML.Dominio.Cadastros.TipoDeContaFinanceira.CaixaFisico).Select(c => new OpcaoDeCadastro(c.Id, c.Nome)).ToList();

    public async Task<PainelDaConciliacao?> LerAsync(Guid contaFinanceiraId, CancellationToken ct = default)
    {
        var v = await conciliacao.ObterAsync(contaFinanceiraId, FiltroDaConciliacao.Todas, null, ct);
        if (v is null) return null;
        var pares = new List<ParDaConciliacao>();
        foreach (var l in v.Linhas.Where(l => l.Situacao != SituacaoDaLinhaDoExtrato.Ignorada))
        {
            var extrato = new LinhaDoExtratoNaTela(l.LinhaId, l.Data, l.Descricao, l.Valor);
            var regra = l.Classificacao is { } c ? $"{c.Categoria ?? c.Contraparte} (usada {Formato.Quantos(c.VezesUsada, "vez", "vezes")})" : null;
            if (l.Situacao == SituacaoDaLinhaDoExtrato.Conciliada)
            {
                var m = l.Conciliados.Count > 0 ? l.Conciliados[0] : null;
                pares.Add(new(l.LinhaId, extrato, m is null ? null : new(m.MovimentoId, m.Descricao, m.Valor, m.Contraparte ?? string.Empty), EstadoDoPar.Conciliado, regra,
                    AoDesfazer: l.Lancado is { } feito ? FraseDoDesfazer.Para(feito.Criou, feito.Descricao, l.Valor > 0) : null));
            }
            else if (l.MelhorSugestao is { } s)
            {
                memoria.Sugerir(l.LinhaId, s.Lancamento.MovimentoId);
                pares.Add(new(l.LinhaId, extrato, new(s.Lancamento.MovimentoId, s.Lancamento.Descricao, s.Lancamento.Valor, s.Motivo), EstadoDoPar.Sugerido, regra));
            }
            else
            {
                pares.Add(new(l.LinhaId, extrato, null, EstadoDoPar.SemPar, regra,
                    l.ContasAbertas?.Select(c => new ContaAbertaNaTela(c.ParcelaId, c.Contraparte is null ? c.Descricao : $"{c.Descricao} · {c.Contraparte}", c.Vencimento)).ToList()));
            }
        }
        return new(v.ContaFinanceiraId, v.Conta, v.TotalDeLinhas, v.Conciliadas, v.Sugeridas, v.SemPar, v.SaldoNoExtrato ?? 0, v.ExtratoFim, v.SaldoPeloSistema,
            v.DiferencaAExplicar ?? 0, pares);
    }

    /// <summary>Lê só o cabeçalho e as três primeiras linhas da planilha (CSV com ; ou ,), para a pessoa dizer qual coluna é o quê.</summary>
    public async Task<ColunasDaPlanilha> LerColunasAsync(Stream arquivo, string nome, CancellationToken ct = default)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var linhas = new List<string>();
        for (var i = 0; i < 4 && await leitor.ReadLineAsync(ct) is { } linha; i++) linhas.Add(linha);
        if (linhas.Count == 0) return new([], [], null);
        var separador = linhas[0].Count(c => c == ';') >= linhas[0].Count(c => c == ',') ? ';' : ',';
        return new(linhas[0].Split(separador).Select(c => c.Trim()).ToList(), linhas.Skip(1).Select(l => (IReadOnlyList<string>)l.Split(separador).Select(c => c.Trim()).ToList()).ToList(), null);
    }

    public async Task<T.PreviaDaImportacao> PreverAsync(Guid contaFinanceiraId, Stream arquivo, string nome, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento, CancellationToken ct = default)
    {
        var r = await conciliacao.LerExtratoAsync(contaFinanceiraId, arquivo, nome, formato, mapeamento, ct);
        if (!r.Sucesso || r.Valor is not { } p) throw new InvalidOperationException(r.Mensagem ?? "O arquivo não pôde ser lido como extrato.");
        var id = Guid.NewGuid();
        memoria.GuardarPrevia(id, (contaFinanceiraId, p, formato, mapeamento));
        return new(id, p.NomeDoArquivo, null, p.Inicio, p.Fim, p.Novas, p.JaImportadas, p.Recusadas, p.Linhas.Select(l => new T.LinhaDaPrevia(l.Numero, l.Data, l.Descricao,
            l.Destino == DestinoDaLinhaNaPrevia.Recusada && l.Valor == 0 ? null : l.Valor,
            l.Destino switch { DestinoDaLinhaNaPrevia.Entra => "Entra", DestinoDaLinhaNaPrevia.JaImportada => "Já importada", _ => "Recusada" }, l.Motivo)).ToList());
    }

    public async Task<ResultadoDaAcao> ImportarAsync(Guid previaId, CancellationToken ct = default)
    {
        if (!memoria.TirarPrevia(previaId, out var p)) return ResultadoDaAcao.Recusado("A prévia expirou. Escolha o arquivo de novo.");
        var r = await conciliacao.ConfirmarImportacaoAsync(p.Conta, p.Previa.ChaveDoArquivo, p.Previa.NomeDoArquivo, p.Formato, p.Mapa, ct);
        return Traducao.Acao(r, r.Valor is { } x ? $"{Formato.Quantos(x.Novas, "linha importada", "linhas importadas")}. {(x.ComSugestao == 1 ? "1 já tem" : $"{x.ComSugestao} já têm")} par sugerido." : "Extrato importado.");
    }

    public async Task<ResultadoDaAcao> ConfirmarAsync(Guid parId, bool aprenderRegra, CancellationToken ct = default)
    {
        if (!memoria.Sugerido(parId, out var movimento)) return ResultadoDaAcao.Recusado("A sugestão mudou. Atualize a tela e confira de novo.");
        return Traducao.Acao(await conciliacao.ConfirmarParAsync(parId, [movimento], ct), "Conciliado.");
    }

    public async Task<ResultadoDaAcao> ConfirmarSugeridasAsync(Guid contaFinanceiraId, CancellationToken ct = default)
    {
        var r = await conciliacao.ConfirmarSugeridasAsync(contaFinanceiraId, ct);
        return Traducao.Acao(r, $"{Formato.Quantos(r.Valor, "par confirmado", "pares confirmados")}.");
    }

    public async Task<ResultadoDaAcao> DesfazerAsync(Guid parId, CancellationToken ct = default)
        => Traducao.Acao(await conciliacao.DesfazerAsync(parId, ct), "Conciliação desfeita.");

    public async Task<ResultadoDaAcao> LancarDaLinhaAsync(Guid parId, Guid? categoriaId, string? descricao, CancellationToken ct = default)
    {
        if (categoriaId is null) return ResultadoDaAcao.Recusado("Nada foi lançado.", new Dictionary<string, string> { ["CategoriaId"] = "Escolha a categoria." });
        var r = await conciliacao.LancarAPartirDaLinhaAsync(new LancamentoDaLinha(parId, ComoLancarALinha.AVista, CategoriaId: categoriaId, Descricao: descricao), ct);
        return Traducao.Acao(r, "Lançamento criado e conciliado. A regra fica aprendida para as próximas linhas iguais.");
    }

    public async Task<ResultadoDaAcao> PagarContaComALinhaAsync(Guid parId, Guid parcelaId, CancellationToken ct = default)
        => Traducao.Acao(await conciliacao.LancarAPartirDaLinhaAsync(new LancamentoDaLinha(parId, ComoLancarALinha.BaixarParcela, ParcelaId: parcelaId), ct),
            "Conta baixada com a linha do extrato. Nenhuma conta nova foi criada.");

    public async Task<ResultadoDaAcao> DesfazerOLancamentoAsync(Guid parId, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi desfeito.", new Dictionary<string, string> { ["Motivo"] = "Escreva o motivo: ele fica na trilha." });
        return Traducao.Acao(await conciliacao.DesfazerOLancamentoAsync(parId, motivo.Trim(), ct), "Desfeito. A linha voltou para Sem par.");
    }
}

/// <summary>Fluxo (por semana), resultado do mês e previsão sobre IRelatoriosDoFinanceiro.</summary>
public sealed class FluxoSobreOMotor(IRelatoriosDoFinanceiro relatorios) : IFluxoDeCaixa
{
    public async Task<FluxoDoMes> FluxoAsync(int ano, int mes, CancellationToken ct = default)
    {
        var inicio = new DateOnly(ano, mes, 1);
        var f = await relatorios.FluxoDeCaixaAsync(inicio, inicio.AddMonths(1).AddDays(-1), AgrupamentoDoFluxo.Semana, null, ct);
        var saldoHoje = f.Periodos.Where(p => p.SaldoReal is not null).Select(p => p.SaldoReal!.Value).DefaultIfEmpty(f.SaldoInicial).Last();
        return new(ano, mes, f.SaldoInicial, saldoHoje, f.SaldoPrevistoNoFim, f.EntradasPrevistas, f.Entraram, f.SaidasPrevistas, f.Sairam,
            f.Periodos.Select(p => new SemanaDoFluxo(p.Rotulo, p.EntradasPrevistas, p.SaldoReal is null ? null : p.Entraram, p.SaidasPrevistas, p.SaldoReal is null ? null : p.Sairam,
                p.SaldoPrevisto, p.SaldoReal)).ToList());
    }

    public async Task<T.ResultadoDoMes> ResultadoAsync(int ano, int mes, CancellationToken ct = default)
    {
        var anterior = new DateOnly(ano, mes, 1).AddMonths(-1);
        var r = await relatorios.ResultadoDoMesAsync(ano, mes, anterior.Year, anterior.Month, ct);
        var linhas = r.Linhas.Select(l =>
        {
            var despesa = l.Natureza == NaturezaDaCategoria.Despesa;
            var sinal = despesa ? -1 : 1;
            var boa = l.Variacao is not { } v || (despesa ? v <= 0 : v >= 0);
            return new T.LinhaDoResultado(despesa ? "Despesas" : "Receita", new string(' ', Math.Max(0, l.Nivel - 1) * 2) + l.Nome, sinal * Math.Abs(l.Valor),
                l.ValorComparado is { } c ? sinal * Math.Abs(c) : null, l.Variacao, l.Nivel <= 1, boa);
        }).ToList();
        decimal? variacao = r.ResultadoComparado is { } rc && rc != 0 ? Math.Round((r.Resultado - rc) / Math.Abs(rc) * 100, 1) : null;
        return new(ano, mes, r.MesFechado, Formato.Mes(anterior.Year, anterior.Month).Split(' ')[0], linhas, r.Receitas, r.Despesas, r.Resultado, r.ResultadoComparado, variacao);
    }

    public async Task<T.PrevisaoDeCaixa> PrevisaoAsync(CancellationToken ct = default)
    {
        var p = await relatorios.PrevisaoDeCaixaAsync(90, ct);
        var dias = p.Dias.OrderBy(d => d.Dia).ToList();
        HorizonteDaPrevisao H(int n, decimal saldoFinal)
        {
            var parte = dias.Where(d => d.Dia <= p.Hoje.AddDays(n)).ToList();
            var menor = parte.Count == 0 ? null : parte.MinBy(d => d.Saldo);
            // G17: o menor saldo do horizonte nunca passa do saldo de agora.
            if (menor is null || p.SaldoHoje <= menor.Saldo) return new(n, parte.Sum(d => d.Entradas), parte.Sum(d => d.Saidas), saldoFinal, p.SaldoHoje, p.Hoje);
            return new(n, parte.Sum(d => d.Entradas), parte.Sum(d => d.Saidas), saldoFinal, menor.Saldo, menor.Dia);
        }
        var serie = dias.Select(d => d.Saldo).ToList();
        if (serie.Count < 2) serie = [p.SaldoHoje, p.SaldoEm90Dias];
        return new(p.SaldoHoje, [H(30, p.SaldoEm30Dias), H(60, p.SaldoEm60Dias), H(90, p.SaldoEm90Dias)], serie, dias.FirstOrDefault(d => d.Saldo < 0)?.Dia);
    }
}

/// <summary>Fechamento do mês sobre IServicoDeFechamentoDeMes e o pacote do contador.</summary>
public sealed class FechamentoSobreOMotor(IServicoDeFechamentoDeMes fechamento, IServicoDoPacoteDoContador pacote) : IFechamentoDoMes
{
    /// <summary>O que o pacote do motor leva hoje (IServicoDoPacoteDoContador.GerarAsync). Muda junto com o motor.</summary>
    private static readonly string[] ConteudoDoPacote =
    [
        "Lançamentos do mês (movimentos), em planilha CSV", "Contas lançadas no mês, em planilha CSV", "Contas em aberto no fim do mês, em planilha CSV",
        "Plano de contas, em planilha CSV", "Comprovantes anexados às contas do mês, como foram enviados",
    ];

    public async Task<IReadOnlyList<MesNaTela>> MesesAsync(CancellationToken ct = default)
        => (await fechamento.ListarAsync(12, ct)).Select(m => new MesNaTela(m.Ano, m.Mes, m.Fechado, m.FechadoPor, m.FechadoEm,
            m.Reabertura?.Por, m.Reabertura?.Em, m.Reabertura?.Motivo)).ToList();

    public async Task<FechamentoDoMes> LerAsync(int ano, int mes, CancellationToken ct = default)
    {
        var c = await fechamento.ConferirAsync(ano, mes, ct);
        var situacao = (await fechamento.ListarAsync(24, ct)).FirstOrDefault(s => s.Ano == ano && s.Mes == mes);
        var itens = c.Impedimentos.Select(i => new ItemDoFechamento(i, false, null, null))
            .Concat(c.Avisos.Select(a => new ItemDoFechamento(a, true, "aviso: não impede fechar", null))).ToList();
        if (itens.Count == 0) itens.Add(new ItemDoFechamento("Nada impede o fechamento do mês", true, null, null));
        return new(ano, mes, situacao?.Fechado == true ? EstadoDoMes.Fechado : EstadoDoMes.Aberto, itens, situacao?.FechadoPor, situacao?.FechadoEm, ConteudoDoPacote);
    }

    public async Task<ResultadoDaAcao> FecharAsync(int ano, int mes, CancellationToken ct = default)
        => Traducao.Acao(await fechamento.FecharAsync(ano, mes, ct), $"{Formato.Mes(ano, mes)} fechado. Lançamentos do mês só mudam reabrindo, com motivo.");

    public async Task<ResultadoDaAcao> ReabrirAsync(int ano, int mes, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("O mês continua fechado.", new Dictionary<string, string> { ["Motivo"] = "Escreva por que o mês precisa ser reaberto." });
        return Traducao.Acao(await fechamento.ReabrirAsync(ano, mes, motivo.Trim(), ct), $"{Formato.Mes(ano, mes)} reaberto. O motivo ficou na trilha.");
    }

    public async Task<T.ArquivoGerado> PacoteDoContadorAsync(int ano, int mes, CancellationToken ct = default)
    {
        var r = await pacote.GerarAsync(ano, mes, ct);
        if (!r.Sucesso || r.Valor is not { } a) throw new InvalidOperationException(r.Mensagem ?? "O pacote não pôde ser gerado.");
        return new(a.NomeDoArquivo, a.TipoDeConteudo, a.Conteudo);
    }
}
