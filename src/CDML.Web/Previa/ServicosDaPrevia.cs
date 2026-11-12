using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Moldura;

namespace CDML.Web.Previa;

/// <summary>Atraso artificial da prévia: deixa o "carregando" visível por um instante, como na rede de verdade.</summary>
internal static class Espera
{
    public static Task Curta(CancellationToken ct) => Task.Delay(120, ct);
}

/// <summary>Quem está logado na prévia (fictícia).</summary>
public sealed class UsuarioDaPrevia : IUsuarioAtual
{
    public Guid? Id { get; } = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public string Nome => BancoDaPrevia.Usuaria;
    public bool Pode(string permissao) => true;
}

public sealed class ContagensDaPrevia(BancoDaPrevia b) : IContagensDoMenu
{
    public Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            IReadOnlyDictionary<string, int> r = new Dictionary<string, int>
            {
                ["receber"] = b.Titulos.Count(t => t.Situacao == SituacaoDoTitulo.Vencido),
                ["pagar"] = b.Contas.Count(c => c.Situacao is SituacaoDaConta.Vencida or SituacaoDaConta.AguardandoAprovacao),
                ["conciliacao"] = b.Pares.Count(p => p.Estado != EstadoDoPar.Conciliado),
                ["cobranca"] = b.Regua.TarefasAbertas(),
            };
            return Task.FromResult(r);
        }
    }
}

public sealed class PainelDaPrevia(BancoDaPrevia b) : IPainelFinanceiro
{
    public async Task<PainelDoFinanceiro> LerAsync(int ano, int mes, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var vencidos = b.Titulos.Where(t => t.Situacao == SituacaoDoTitulo.Vencido).ToList();
            var hoje = b.Contas.Where(c => c.Situacao == SituacaoDaConta.VenceHoje).ToList();
            var contasVencidas = b.Contas.Where(c => c.Situacao == SituacaoDaConta.Vencida).ToList();
            var semPar = b.Pares.Count(p => p.Estado != EstadoDoPar.Conciliado);
            var dias = DateTime.DaysInMonth(ano, mes);
            var diaHoje = b.Hoje.Year == ano && b.Hoje.Month == mes ? b.Hoje.Day : dias;
            var previsto = Enumerable.Range(1, dias).Select(d => Math.Round(78412.55m * (decimal)Math.Pow((double)d / dias, 0.6), 2)).ToList();
            var realizado = Enumerable.Range(1, diaHoje).Select(d => Math.Round(41907.30m * d / diaHoje * (0.9m + (0.1m * d / diaHoje)), 2)).ToList();
            realizado[^1] = 41907.30m;
            var pend = new List<Pendencia>();
            if (vencidos.FirstOrDefault(v => v.Origem == OrigemDoTitulo.Convenio) is { } conv)
                pend.Add(new("erro", "Atrasado", $"{conv.Devedor}: {conv.Descricao.Replace("Convênio · ", string.Empty, StringComparison.Ordinal)} vencido em {Formato.Data(conv.Vencimento)}", conv.Saldo, "Ver", "receber"));
            if (contasVencidas.Count > 0)
                pend.Add(new("erro", "Vencidas", $"{contasVencidas.Count} contas a pagar", contasVencidas.Sum(c => c.Valor), "Pagar", "pagar"));
            if (semPar > 0)
                pend.Add(new("info", "Extrato", $"{semPar} linhas do extrato sem lançamento correspondente", null, "Conciliar", "conciliacao"));
            var aprovar = b.Contas.Count(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao);
            if (aprovar > 0) pend.Add(new("atencao", "Aprovação", $"{aprovar} conta aguardando aprovação", b.Contas.Where(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao).Sum(c => c.Valor), "Aprovar", "pagar?situacao=aprovacao"));
            var tarefas = b.Regua.TarefasAbertas();
            if (tarefas > 0) pend.Add(new("atencao", "Cobrança", $"{tarefas} tarefas da régua para a equipe", null, "Enviar", "cobranca?aba=tarefas"));
            return new PainelDoFinanceiro(
                b.Titulos.Count == 0 && b.Contas.Count == 0,
                new(vencidos.Sum(v => v.Saldo), vencidos.Count, vencidos.Count == 0 ? null : vencidos.Min(v => v.Vencimento),
                    hoje.Sum(c => c.Valor), hoje.Count, 58204.18m, b.Hoje.AddDays(-2),
                    b.Titulos.Where(t => t.Vencimento == b.Hoje && t.Saldo > 0).Sum(t => t.Saldo), b.Titulos.Count(t => t.Vencimento == b.Hoje && t.Saldo > 0)),
                semPar > 0
                    ? new($"{semPar} linhas do extrato sem par. Sem conciliar, o saldo do sistema não bate com o do banco.", $"Diferença a explicar hoje: {Formato.Dinheiro(290m)}.", "Conciliar o extrato", "conciliacao")
                    : null,
                pend,
                new(41907.30m, 78412.55m, previsto[diaHoje - 1], realizado, previsto, 41907.30m, 24983.12m, 16924.18m),
                [new("Convênio Fictício B", 15506.18m, false), new("Convênio Fictício A", 14873.42m, true), new("Operadora Exemplo", 5118.64m, true), new("Convênio Fictício C", 3209.87m, false)]);
        }
    }
}

public sealed class ContasAReceberDaPrevia(BancoDaPrevia b, IGeradorDePix? pix = null) : IContasAReceber
{
    public async Task<IReadOnlyList<SaldoDoConvenio>> PorConvenioAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
            return b.Titulos.Where(t => t.Origem == OrigemDoTitulo.Convenio && t.Saldo > 0).GroupBy(t => t.Devedor)
                .Select(g => new SaldoDoConvenio(null, g.Key, g.Sum(t => t.Saldo), g.Any(t => t.Situacao == SituacaoDoTitulo.Vencido)))
                .OrderByDescending(c => c.AReceber).ToList();
    }

    public async Task<ListaDeTitulos> ListarAsync(FiltroDeTitulos filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var todos = b.Titulos.OrderBy(t => t.Vencimento).ToList();
            IEnumerable<TituloAReceber> q = todos;
            if (filtro.Busca.Length > 0) q = q.Where(t => (t.Devedor + " " + t.Descricao).Contains(filtro.Busca, StringComparison.OrdinalIgnoreCase));
            if (filtro.Origem is { } o) q = q.Where(t => t.Origem == o);
            q = filtro.Situacao switch
            {
                null => q,
                SituacaoDoTitulo.EmAberto => q.Where(t => t.Situacao is SituacaoDoTitulo.EmAberto or SituacaoDoTitulo.VenceHoje or SituacaoDoTitulo.Vencido or SituacaoDoTitulo.RecebidoEmParte),
                var s => q.Where(t => t.Situacao == s)
            };
            var itens = q.ToList();
            var abertos = todos.Count(t => t.Situacao is not SituacaoDoTitulo.Recebido and not SituacaoDoTitulo.Estornado);
            return new(itens, new(abertos, todos.Count(t => t.Situacao == SituacaoDoTitulo.Vencido), todos.Count(t => t.Situacao == SituacaoDoTitulo.RecebidoEmParte),
                todos.Count(t => t.Situacao == SituacaoDoTitulo.Recebido), todos.Count), itens.Sum(t => t.Saldo), todos.Count);
        }
    }

    public async Task<DetalheDoTitulo?> DetalheAsync(Guid id, CancellationToken ct = default)
    {
        await Task.Yield();
        lock (b.Trava)
        {
            var t = b.Titulos.FirstOrDefault(x => x.Id == id);
            return t is null ? null : new(t, b.Historicos.GetValueOrDefault(id) ?? [], b.Contrapartes.FirstOrDefault(c => c.Nome == t.Devedor)?.Id);
        }
    }

    public EfeitoDoRecebimento Simular(TituloAReceber titulo, decimal? valor)
    {
        ArgumentNullException.ThrowIfNull(titulo);
        if (valor is not { } v) return new(titulo.Saldo, null, false, null);
        if (v <= 0) return new(titulo.Saldo, null, false, "Informe um valor maior que zero.");
        if (v > titulo.Saldo) return new(titulo.Saldo, null, false, $"Valor acima do saldo ({Formato.Dinheiro(titulo.Saldo)}). Para pagamento a maior, registre {Formato.Dinheiro(titulo.Saldo)} e lance {Formato.Dinheiro(v - titulo.Saldo)} como crédito do paciente.");
        return v < titulo.Saldo ? new(titulo.Saldo, titulo.Saldo - v, true, null) : new(titulo.Saldo, 0, false, null);
    }

    public async Task<ResultadoDaAcao> RegistrarRecebimentoAsync(ComandoDeRecebimento comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var i = b.Titulos.FindIndex(t => t.Id == comando.TituloId);
            if (i < 0) return ResultadoDaAcao.Recusado("O título não foi encontrado. Nada foi registrado.");
            var t = b.Titulos[i];
            var erros = new Dictionary<string, string>();
            if (comando.Valor is not { } v || v <= 0) erros[nameof(comando.Valor)] = "Informe quanto entrou.";
            else if (v > t.Saldo) erros[nameof(comando.Valor)] = Simular(t, v).Problema!;
            if (comando.Data is not { } d) erros[nameof(comando.Data)] = "Informe a data do recebimento.";
            else if (d > b.Hoje) erros[nameof(comando.Data)] = "Data futura. Informe a data em que o valor foi recebido.";
            if (comando.Forma is null) erros[nameof(comando.Forma)] = "Escolha a forma do recebimento.";
            if (comando.ContaFinanceiraId is null) erros[nameof(comando.ContaFinanceiraId)] = "Escolha em qual conta o dinheiro entrou.";
            if (comando.Valor is { } vv && vv < t.Saldo && comando.NovoVencimentoDoSaldo is null) erros[nameof(comando.NovoVencimentoDoSaldo)] = "Informe o novo vencimento do saldo que fica em aberto.";
            if (erros.Count > 0) return ResultadoDaAcao.Recusado($"Nada foi registrado. Corrija {(erros.Count == 1 ? "o campo marcado" : $"os {erros.Count} campos marcados")}.", erros);
            var recebido = t.Recebido + comando.Valor!.Value;
            var venc = recebido < t.Valor ? comando.NovoVencimentoDoSaldo!.Value : t.Vencimento;
            b.Titulos[i] = t with { Recebido = recebido, Saldo = t.Valor - recebido, Vencimento = venc, Situacao = b.SituacaoDe(venc, t.Valor, recebido) };
            b.Historicos[t.Id].Insert(b.Historicos[t.Id].Count - 1, new(b.Agora, $"Recebido {Formato.Dinheiro(comando.Valor.Value)} em {Formato.Data(comando.Data!.Value)} · {comando.Forma}", BancoDaPrevia.Usuaria, true));
            var resto = t.Valor - recebido;
            return ResultadoDaAcao.Feito(resto > 0
                ? $"Recebimento de {Formato.Dinheiro(comando.Valor.Value)} registrado. Ficam {Formato.Dinheiro(resto)} em aberto."
                : $"Recebimento de {Formato.Dinheiro(comando.Valor.Value)} registrado. Título quitado.");
        }
    }

    public async Task<ResultadoDaAcao> CriarAsync(ComandoDeNovoTitulo comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var erros = new Dictionary<string, string>();
            var quem = b.Contrapartes.FirstOrDefault(x => x.Id == comando.ContraparteId);
            if (quem is null) erros[nameof(comando.ContraparteId)] = "Escolha quem deve.";
            if (string.IsNullOrWhiteSpace(comando.Descricao)) erros[nameof(comando.Descricao)] = "Escreva a que se refere (ex.: consulta de 12/11).";
            if (comando.Valor is not > 0) erros[nameof(comando.Valor)] = "Informe o valor.";
            if (comando.Vencimento is null) erros[nameof(comando.Vencimento)] = "Informe o vencimento.";
            if (comando.CategoriaId is null) erros[nameof(comando.CategoriaId)] = "Escolha a categoria de receita.";
            if (erros.Count > 0) return ResultadoDaAcao.Recusado("Nada foi lançado. Corrija os campos marcados.", erros);
            var t = new TituloAReceber(Guid.NewGuid(), Guid.NewGuid(), comando.Vencimento!.Value, quem!.Nome, comando.Descricao!.Trim(), comando.Origem ?? OrigemDoTitulo.Particular, comando.Valor!.Value, 0, comando.Valor.Value,
                b.SituacaoDe(comando.Vencimento.Value, comando.Valor.Value, 0));
            b.Titulos.Add(t);
            b.Historicos[t.Id] = [new(b.Agora, $"Lançado · {t.Descricao}", BancoDaPrevia.Usuaria, true)];
            return ResultadoDaAcao.Feito($"Conta a receber de {Formato.Dinheiro(t.Valor)} lançada para {t.Devedor}.");
        }
    }

    public async Task<ReciboDoTitulo?> ReciboAsync(Guid id, CancellationToken ct = default)
    {
        await Task.Yield();
        TituloAReceber? t;
        ChavePixDaClinica chave;
        lock (b.Trava) { t = b.Titulos.FirstOrDefault(x => x.Id == id); chave = b.Pix; }
        if (t is null) return null;
        string? copia = null, qr = null, motivo = null;
        if (t.Saldo <= 0) motivo = "Título quitado: o recibo não leva cobrança PIX.";
        else if (chave.Chave is null) motivo = "Chave PIX da clínica não cadastrada (Configuração → Integrações).";
        else if (pix is null) motivo = "Gerador de PIX ainda não instalado nesta versão.";
        else
        {
            var g = pix.Gerar(new CobrancaPix(chave.Chave, chave.NomeDoRecebedor ?? "CLINICA", chave.Cidade ?? "SAO PAULO", t.Saldo, "REC" + t.Id.ToString("N")[..10].ToUpperInvariant(), null));
            copia = g.CopiaECola;
            qr = g.QrCodeSvg;
        }
        return new("R-" + t.Id.ToString("N")[..6].ToUpperInvariant(), "Clínica CDML", "00.000.000/0001-00", t.Devedor, t.Descricao, t.Recebido > 0 ? t.Recebido : t.Valor, b.Hoje, copia, qr, motivo);
    }
}
