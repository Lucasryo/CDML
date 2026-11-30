using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Telas;
using CDML.Web.Design;
using CDML.Web.Moldura;

namespace CDML.Web.Previa;

/// <summary>Atraso artificial da prévia: deixa o "carregando" visível por um instante, como na rede de verdade.</summary>
internal static class Espera
{
    public static Task Curta(CancellationToken ct) => Task.Delay(120, ct);
}

/// <summary>Quem está logado na prévia (fictícia).</summary>
/// <summary>
/// Pode tudo, como a gestora fictícia, salvo quando ela escolhe "ver como" outro perfil (<see cref="VerComoNaPrevia"/>):
/// aí pode só o que o perfil escolhido recebe de partida. A escolha é de quem entrou de verdade (o id da sessão); sem
/// sessão (os testes das telas), vale o id fixo da prévia.
/// </summary>
public sealed class UsuarioDaPrevia(VerComoNaPrevia verComo, IServiceProvider servicos) : IUsuarioAtual
{
    /// <summary>
    /// v98 (CI da rodada, "Contas: leitura da lista falhou", "Equipe: lista não lida"): a sessão é resolvida UMA vez, aqui, e o
    /// objeto fica; o provedor não. Guardar o provedor do circuito fazia cada .Id/.Pode bater num provedor já descartado quando a
    /// pessoa trocava de página inteira no meio de uma leitura (ObjectDisposedException). A sessão continua viva: o circuito põe nela
    /// quem está na tela a cada evento (CircuitoDeAcesso), como no UsuarioAtualDaSessao da produção.
    /// </summary>
    private readonly CDML.Web.Entrada.Sessao.SessaoDaConexao? _sessao =
        servicos.GetService(typeof(CDML.Web.Entrada.Sessao.SessaoDaConexao)) as CDML.Web.Entrada.Sessao.SessaoDaConexao;

    public static readonly Guid IdFixo = Guid.Parse("00000000-0000-0000-0000-000000000001");

    /// <summary>
    /// Quem entrou de verdade (o login da prévia): "Minha conta" e "sair" leem a conta real. Sem sessão, o id fixo.
    /// Vendo como Profissional, a pessoa vira a médica fictícia da prévia (a Dra. Lívia, ligada ao id fixo nos dados
    /// semeados): Meu dia, Minha agenda, atendimento e evolução funcionam de ponta a ponta, como para um médico de verdade.
    /// </summary>
    public Guid? Id => verComo.Atual(QuemEntrou).Partida == CDML.Dominio.Acesso.PerfilDePartida.Profissional ? IdFixo : QuemEntrou;
    public string Nome => BancoDaPrevia.Usuaria;
    public bool Pode(string permissao) => verComo.Permite(QuemEntrou, permissao);

    /// <summary>Quem entrou de verdade (o login da prévia), para a escolha do "ver como".</summary>
    public Guid QuemEntrou =>
        _sessao is { } sessao
        && Guid.TryParse(sessao.Usuario.FindFirst(CDML.Web.Entrada.Sessao.NomesDaSessao.AfirmacaoId)?.Value, out var id) ? id : IdFixo;
}

public sealed class ContagensDaPrevia(BancoDaPrevia b, BancoDasGuiasDaPrevia guias, CDML.Aplicacao.Portal.IServicoDosPedidosDoPortal? pedidos = null) : IContagensDoMenu
{
    public async Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default)
    {
        var r = new Dictionary<string, int>(Ler());
        // Os pedidos do portal, pelo mesmo motor (dados fictícios em memória).
        if (pedidos is not null) r["pedidos-do-portal"] = await pedidos.EsperamARecepcaoAsync(ct);
        return r;
    }

    private IReadOnlyDictionary<string, int> Ler()
    {
        int autorizacoes, glosas, envio;
        lock (guias.Trava)
        {
            autorizacoes = guias.Autorizacoes().Resumo.PedemAcao;
            glosas = guias.Glosas().Resumo.PedemAcao;
            // A mesma regra do motor, sobre as guias fictícias.
            envio = guias.Guias.Count(g => CDML.Dominio.Faturamento.RegraDoPrazoDeEnvio.Conta(g.Situacao)
                && CDML.Dominio.Faturamento.RegraDoPrazoDeEnvio.Situacao(CDML.Dominio.Faturamento.RegraDoPrazoDeEnvio.Prazo(g.DataDoAtendimento,
                    guias.ConvenioDe(g.ConvenioId).Convenio.PrazoDeEnvioEmDias), b.Hoje) != CDML.Dominio.Faturamento.SituacaoDoPrazoDeEnvio.NoPrazo);
        }

        lock (b.Trava)
        {
            IReadOnlyDictionary<string, int> r = new Dictionary<string, int>
            {
                ["autorizacoes"] = autorizacoes,
                ["glosas"] = glosas,
                ["envio"] = envio,
                ["receber"] = b.Titulos.Count(t => t.Situacao == SituacaoDoTitulo.Vencido),
                ["pagar"] = b.Contas.Count(c => c.Situacao is SituacaoDaConta.Vencida or SituacaoDaConta.AguardandoAprovacao),
                ["conciliacao"] = b.Pares.Count(p => p.Estado != EstadoDoPar.Conciliado),
                ["cobranca"] = b.Regua.TarefasAbertas(),
            };
            return r;
        }
    }
}

public sealed class PainelDaPrevia(BancoDaPrevia b, MetasDaPrevia? metas = null) : IPainelFinanceiro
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
                pend.Add(new("erro", "Atrasado", $"{conv.Devedor}: {conv.Descricao.Replace("Convênio · ", string.Empty, StringComparison.Ordinal)} vencido em {Formato.Data(conv.Vencimento)}", vencidos.Sum(v => v.Saldo), "Cobrar", Enderecos.Receber(SituacaoDoTitulo.Vencido),
                    vencidos.Count, vencidos.Count == 1 ? "Conta a receber vencida" : "Contas a receber vencidas", $"{(vencidos.Count == 1 ? "Venceu em" : "A mais antiga venceu em")} {vencidos.Min(v => v.Vencimento):dd/MM}"));
            if (contasVencidas.Count > 0)
                pend.Add(new("erro", "Vencidas", $"{contasVencidas.Count} contas a pagar", contasVencidas.Sum(c => c.Valor), "Pagar", Enderecos.Pagar(SituacaoDaConta.Vencida),
                    contasVencidas.Count, contasVencidas.Count == 1 ? "Conta a pagar vencida" : "Contas a pagar vencidas", $"{(contasVencidas.Count == 1 ? "Venceu em" : "A mais antiga venceu em")} {contasVencidas.Min(c => c.Vencimento):dd/MM}"));
            if (semPar > 0)
                pend.Add(new("info", "Extrato", $"{semPar} linhas do extrato sem lançamento correspondente", null, "Conciliar", "conciliacao",
                    semPar, semPar == 1 ? "Linha do extrato sem par" : "Linhas do extrato sem par", $"Extrato conferido até {b.Hoje.AddDays(-2):dd/MM}"));
            var aprovar = b.Contas.Count(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao);
            if (aprovar > 0) pend.Add(new("atencao", "Aprovação", $"{aprovar} conta aguardando aprovação", b.Contas.Where(c => c.Situacao == SituacaoDaConta.AguardandoAprovacao).Sum(c => c.Valor), "Aprovar", Enderecos.Pagar(SituacaoDaConta.AguardandoAprovacao),
                aprovar, aprovar == 1 ? "Pagamento aguardando aprovação" : "Pagamentos aguardando aprovação", "Acima da alçada, com o gestor"));
            var tarefas = b.Regua.TarefasAbertas();
            if (tarefas > 0) pend.Add(new("atencao", "Cobrança", $"{tarefas} tarefas da régua para a equipe", null, "Enviar", "cobranca?aba=tarefas",
                tarefas, tarefas == 1 ? "Tarefa da régua de cobrança" : "Tarefas da régua de cobrança", "Mensagens para a equipe enviar"));
            // A mesma definição da lista da prévia (situação "vence hoje"): o indicador e o pop-out dele fecham.
            // A meta que falta: a mesma regra do motor (RegraDoAvisoDeMeta), sobre as metas da prévia.
            if (metas is not null) pend.AddRange(metas.QueFaltam().Select(Ligacoes.PainelSobreOMotor.PendenciaDeMeta));
            var vencemHoje = b.Titulos.Where(t => t.Situacao == SituacaoDoTitulo.VenceHoje).ToList();
            DateOnly? maisAntigo = vencidos.Count == 0 ? null : vencidos.Min(v => v.Vencimento);
            // A frase de "O sistema notou" é a MESMA regra do motor, sobre os números fictícios desta prévia.
            var notou = Ligacoes.PainelSobreOMotor.Notou(CDML.Aplicacao.Financeiro.RegraDoDestaqueDoDia.Escolher(new(b.Hoje,
                new(vencidos.Sum(v => v.Saldo), vencidos.Count, maisAntigo), new(vencemHoje.Sum(t => t.Saldo), vencemHoje.Count), 41907.30m, 78412.55m)));
            return new PainelDoFinanceiro(
                b.Titulos.Count == 0 && b.Contas.Count == 0,
                new(vencidos.Sum(v => v.Saldo), vencidos.Count, maisAntigo,
                    hoje.Sum(c => c.Valor), hoje.Count, 58204.18m, b.Hoje.AddDays(-2),
                    vencemHoje.Sum(t => t.Saldo), vencemHoje.Count),
                semPar > 0
                    ? new($"{semPar} linhas do extrato sem par. Sem conciliar, o saldo do sistema não bate com o do banco.", $"Diferença a explicar hoje: {Formato.Dinheiro(290m)}.", "Conciliar o extrato", "conciliacao")
                    : null,
                pend,
                new(41907.30m, 78412.55m, previsto[diaHoje - 1], realizado, previsto, 41907.30m, 24983.12m, 16924.18m),
                [new("Convênio Fictício B", 15506.18m, false), new("Convênio Fictício A", 14873.42m, true), new("Operadora Exemplo", 5118.64m, true), new("Convênio Fictício C", 3209.87m, false)],
                notou);
        }
    }
}

public sealed class ContasAReceberDaPrevia(BancoDaPrevia b, IGeradorDePix? pix = null) : IContasAReceber
{
    /// <summary>Prévia: quem já pagou antes (os particulares com algo recebido) vem com Pix na conta movimento; os outros, sem histórico.</summary>
    public async Task<UltimaVezDoDevedor?> UltimaVezAsync(Guid contraparteId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var nome = b.Contrapartes.FirstOrDefault(c => c.Id == contraparteId)?.Nome;
            if (nome is null || !b.Titulos.Any(x => x.Devedor == nome && x.Recebido > 0)) return null;
            return new(b.Hoje.AddDays(-7), FormaDePagamento.Pix, b.ContaMovimento, b.ContasFinanceiras.First(c => c.Id == b.ContaMovimento).Nome);
        }
    }

    /// <summary>Prévia: a mesma frase de regra do motor ("14 dias depois do recebimento, no dia útil").</summary>
    public async Task<RestoSugerido?> VencimentoDoRestoAsync(Guid parcelaId, DateOnly? data, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var t = b.Titulos.FirstOrDefault(x => x.Id == parcelaId);
            if (t is null || t.Saldo <= 0) return null;
            var d = (data ?? b.Hoje).AddDays(14);
            while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
            return new(d, "14 dias depois do recebimento, no dia útil");
        }
    }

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
            // Os totais em R$ de cada situação, com a mesma busca e origem da lista (como o motor entrega).
            var daBusca = q.ToList();
            var totais = new TotaisDosChips(
                daBusca.Where(t => t.Situacao is not SituacaoDoTitulo.Recebido and not SituacaoDoTitulo.Estornado).Sum(t => t.Saldo),
                daBusca.Where(t => t.Situacao == SituacaoDoTitulo.Vencido).Sum(t => t.Saldo),
                daBusca.Where(t => t.Situacao == SituacaoDoTitulo.VenceHoje).Sum(t => t.Saldo),
                daBusca.Where(t => t.Situacao == SituacaoDoTitulo.RecebidoEmParte).Sum(t => t.Saldo),
                daBusca.Where(t => t.Situacao == SituacaoDoTitulo.Recebido).Sum(t => t.Valor));
            q = filtro.Situacao switch
            {
                null => q,
                SituacaoDoTitulo.EmAberto => q.Where(t => t.Situacao is SituacaoDoTitulo.EmAberto or SituacaoDoTitulo.VenceHoje or SituacaoDoTitulo.Vencido or SituacaoDoTitulo.RecebidoEmParte),
                var s => q.Where(t => t.Situacao == s)
            };
            var itens = q.ToList();
            // As contagens seguem a mesma busca e origem da lista (como o motor entrega); o total da clínica, não.
            var abertos = daBusca.Count(t => t.Situacao is not SituacaoDoTitulo.Recebido and not SituacaoDoTitulo.Estornado);
            return new(itens, new(abertos, daBusca.Count(t => t.Situacao == SituacaoDoTitulo.Vencido), daBusca.Count(t => t.Situacao == SituacaoDoTitulo.RecebidoEmParte),
                daBusca.Count(t => t.Situacao == SituacaoDoTitulo.Recebido), daBusca.Count), itens.Sum(t => t.Saldo), todos.Count, totais);
        }
    }

    public async Task<DetalheDoTitulo?> DetalheAsync(Guid id, CancellationToken ct = default)
    {
        await Task.Yield();
        lock (b.Trava)
        {
            var t = b.Titulos.FirstOrDefault(x => x.Id == id);
            return t is null ? null : new(t, b.Historicos.GetValueOrDefault(id) ?? [], b.Contrapartes.FirstOrDefault(c => c.Nome == t.Devedor)?.Id)
            {
                UltimoRecebimentoId = t.Recebido > 0 ? t.Id : null,
                UltimoRecebimento = t.Recebido > 0 ? Formato.Dinheiro(t.Recebido) : null,
                PodeCancelar = t.Recebido == 0 && t.Situacao != SituacaoDoTitulo.Estornado,
            };
        }
    }

    public async Task<ResultadoDaAcao> EstornarRecebimentoAsync(Guid movimentoId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi estornado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do estorno." });
        lock (b.Trava)
        {
            var i = b.Titulos.FindIndex(x => x.Id == movimentoId);
            if (i < 0) return ResultadoDaAcao.Recusado("Recebimento não encontrado: recarregue a lista.");
            var t = b.Titulos[i];
            b.Titulos[i] = t with { Recebido = 0m, Saldo = t.Valor, Situacao = SituacaoDoTitulo.EmAberto };
            b.Historicos.TryAdd(t.Id, []);
            b.Historicos[t.Id].Add(new(b.Agora, $"Recebimento estornado ({motivo.Trim()})", BancoDaPrevia.Usuaria, true));
            return ResultadoDaAcao.Feito("Recebimento estornado: a conta voltou a ficar em aberto e o estorno ficou na trilha.");
        }
    }

    public async Task<ResultadoDaAcao> CancelarAsync(Guid tituloId, string? motivo, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi cancelado.", new Dictionary<string, string> { ["Motivo"] = "Diga o motivo do cancelamento." });
        lock (b.Trava)
        {
            var i = b.Titulos.FindIndex(x => x.TituloId == tituloId || x.Id == tituloId);
            if (i < 0) return ResultadoDaAcao.Recusado("Conta não encontrada: recarregue a lista.");
            var t = b.Titulos[i];
            if (t.Recebido > 0) return ResultadoDaAcao.Recusado("Esta conta tem recebimento: estorne antes de cancelar.");
            b.Titulos[i] = t with { Saldo = 0m, Situacao = SituacaoDoTitulo.Estornado };
            b.Historicos.TryAdd(t.Id, []);
            b.Historicos[t.Id].Add(new(b.Agora, $"Conta cancelada ({motivo.Trim()})", BancoDaPrevia.Usuaria, true));
            return ResultadoDaAcao.Feito("Conta cancelada: ela continua na trilha, com o motivo.");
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
            var movimento = Guid.NewGuid();
            _desfazer[movimento] = t;   // como o título estava antes, para o Desfazer da prévia
            return ResultadoDaAcao.Feito(resto > 0
                ? $"Recebimento de {Formato.Dinheiro(comando.Valor.Value)} registrado. Ficam {Formato.Dinheiro(resto)} em aberto."
                : $"Recebimento de {Formato.Dinheiro(comando.Valor.Value)} registrado. Título quitado.", movimento, comando.Valor.Value);
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, TituloAReceber> _desfazer = new();

    public async Task<ResultadoDaAcao> DesfazerRecebimentoAsync(Guid movimentoId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            if (!_desfazer.TryRemove(movimentoId, out var antes)) return ResultadoDaAcao.Recusado("Esse recebimento não pode mais ser desfeito aqui.");
            var i = b.Titulos.FindIndex(x => x.Id == antes.Id);
            if (i >= 0) b.Titulos[i] = antes;
            b.Historicos[antes.Id].Add(new(b.Agora, "Recebimento estornado: desfeito logo após o registro", BancoDaPrevia.Usuaria, true));
            return ResultadoDaAcao.Feito("Recebimento desfeito: o estorno ficou na trilha do título.");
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
            if (comando.Valor is null) erros[nameof(comando.Valor)] = "Informe o valor.";
            else if (comando.Valor <= 0) erros[nameof(comando.Valor)] = "O valor tem de ser maior que zero.";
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
        var valor = t.Recebido > 0 ? t.Recebido : t.Valor;
        var particular = t.Origem == OrigemDoTitulo.Particular;
        return new($"{(int)(t.Id.ToByteArray()[0] % 90) + 1:D4}/{b.Hoje.Year}", "Clínica CDML", "00.000.000/0001-00", t.Devedor, t.Descricao, valor, b.Hoje, copia, qr, motivo,
            particular ? "123.456.789-09" : null, CDML.Dominio.Financeiro.Extenso.Reais(valor), particular ? t.Devedor : null, particular ? "123.456.789-09" : null,
            "K7QX-M4RT2X"[..4] + "-M4RT2X", false, null, "PIX");
    }
}

/// <summary>Painel v5 da prévia: série e números derivados dos títulos fictícios do banco da prévia.</summary>
public sealed class PainelVivoDaPrevia(BancoDaPrevia b, BancoDasGuiasDaPrevia? guias = null) : IPainelVivo
{
    /// <summary>Os convênios com valor em aberto nos títulos fictícios; guias baixadas e prazo vêm do banco das guias da prévia, pelo nome.</summary>
    public async Task<AReceberDeConvenios> PorConvenioAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        Dictionary<string, (int Guias, int Combinado)> doFaturamento = [];
        if (guias is not null)
        {
            lock (guias.Trava)
            {
                doFaturamento = guias.Convenios.ToDictionary(c => c.Nome, c => (guias.Guias.Count(g => g.ConvenioId == c.Convenio.Id && g.Situacao == CDML.Dominio.Faturamento.SituacaoDaGuia.Baixada), c.Convenio.PrazoDePagamentoEmDias));
            }
        }
        lock (b.Trava)
        {
            var abertos = b.Titulos.Where(t => t.Saldo > 0).ToList();
            var fora = abertos.Where(t => t.Origem != OrigemDoTitulo.Convenio).ToList();
            var convenios = abertos.Where(t => t.Origem == OrigemDoTitulo.Convenio).GroupBy(t => t.Devedor).Select(g =>
            {
                var vencidos = g.Where(t => t.Situacao == SituacaoDoTitulo.Vencido).ToList();
                (int Guias, int Combinado)? fat = doFaturamento.TryGetValue(g.Key, out var x) ? x : null;
                return new ConvenioAReceber(null, g.Key, g.Count(), g.Sum(t => t.Saldo), vencidos.Sum(t => t.Saldo), vencidos.Count == 0 ? null : vencidos.Min(t => t.Vencimento), fat?.Guias, fat?.Combinado);
            }).OrderByDescending(c => c.AReceber).ToList();
            return new(convenios, fora.Sum(t => t.Saldo), fora.Count);
        }
    }

    public async Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var hoje = b.Hoje;
            var (ini, fim) = aba switch
            {
                AbaDoPainel.Hoje => (hoje, hoje),
                AbaDoPainel.Trinta => (hoje, hoje.AddDays(29)),
                _ => (b.InicioDoMes, b.InicioDoMes.AddMonths(1).AddDays(-1))
            };
            var dias = new List<DiaDoGrafico>();
            decimal ra = 0, pa = 0;
            for (var d = ini; d <= fim; d = d.AddDays(1))
            {
                var previsto = b.Titulos.Where(t => t.Vencimento == d).Sum(t => t.Valor);
                // Fictício: até hoje entrou 80 % do previsto do dia (o "abaixo" aparece); depois de hoje, nada.
                var recebido = d <= hoje ? Math.Round(previsto * 0.8m, 2) : 0m;
                ra += recebido; pa += previsto;
                dias.Add(new(d, recebido, previsto, ra, pa));
            }
            var ateHoje = dias.Where(x => x.Dia <= hoje).ToList();
            var recebidoAteHoje = ateHoje.Sum(x => x.Recebido);
            var previstoAteHoje = ateHoje.Sum(x => x.Previsto);
            var grafico = new GraficoDoPeriodo(ini, fim, hoje >= ini && hoje <= fim ? hoje : null, dias, ra, pa, recebidoAteHoje, Math.Max(0, previstoAteHoje - recebidoAteHoje));
            var aReceber = b.Titulos.Where(t => t.Vencimento >= ini && t.Vencimento <= fim && t.Saldo > 0).ToList();
            var aPagar = b.Contas.Where(c => c.Vencimento >= ini && c.Vencimento <= fim && c.Situacao != SituacaoDaConta.Paga).ToList();
            return new(aba, ini, fim, grafico, aReceber.Sum(t => t.Saldo), aReceber.Count, aPagar.Sum(c => c.Valor), aPagar.Count, 612.40m);
        }
    }

    public async Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        lock (b.Trava)
        {
            var contas = b.ContasFinanceiras.Where(c => c.Ativa).Select(c => new SaldoDeConta(c.Id, c.Nome, c.SaldoInicial, b.Hoje.AddDays(-3))).ToList();
            return new(contas.Sum(c => c.Saldo), contas);
        }
    }
}
