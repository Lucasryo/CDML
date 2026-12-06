using System.Globalization;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Cobranca;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// A central de relatórios (Análise › Relatórios). Só leitura. Uma regra, um lugar: o que já tem leitura pronta vem dela
/// (ticket e recebido do particular de <see cref="ILeiturasDoParticular"/>, caixa e resultado do mês de
/// <see cref="IRelatoriosDoFinanceiro"/>, atraso de <see cref="ConsultasDaCobranca"/>, glosa e prazo de
/// <see cref="IConsultasDoFaturamento"/>, "quem parou de vir" de <see cref="IServicoDaRetencao"/>, faltoso de
/// <see cref="RegraDoFaltoso"/>). O que não tinha leitura (contagem da agenda por situação, espera, produção, contas por
/// vencimento, guias por situação, pacientes novos e recorrentes, aniversariantes) mora aqui, com teste.
/// Permissão por relatório em <see cref="AcessoAosRelatorios"/>. A régua (<see cref="ConsultasDaCobranca"/>) é opcional só porque
/// mora num registro à parte (AddCobranca, com a infraestrutura): sem ela, o atraso vem de
/// <see cref="IRelatoriosDoFinanceiro.InadimplenciaAsync"/>, a mesma base de parcelas, sem pausa da régua.
/// </summary>
public sealed partial class CentralDeRelatorios(
    IDadosDoFinanceiro dados,
    IUsuarioAtual usuario,
    IRelogio relogio,
    ILeiturasDoParticular particular,
    IRelatoriosDoFinanceiro financeiro,
    IConsultasDoFaturamento faturamento,
    IServicoDaRetencao retencao,
    ConsultasDaCobranca? cobranca = null,
    ICalendarioDeDiasUteis? calendario = null,
    CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), ICentralDeRelatorios
{
    public const int MaximoDeDias = 366;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<OpcoesDosRelatorios> OpcoesAsync(CancellationToken ct = default)
    {
        var acesso = AcessoAosRelatorios.De(Usuario);
        if (acesso.Disponiveis.Count == 0)
        {
            throw new UnauthorizedAccessException("Os relatórios pedem acesso à recepção, ao financeiro, ao faturamento ou à própria agenda.");
        }

        var proprio = acesso.SoOProprio ? await MeuProfissionalAsync(ct).ConfigureAwait(false) : null;
        // v106 (dono, 02/12/2026): o profissional inativo sai do filtro (não é oferecido para escolher); a produção dele no período
        // continua nas linhas do relatório, com o nome (NomesAsync lê todos).
        var profissionais = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo || p.Id == proprio).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .Where(p => !acesso.SoOProprio || p.Id == proprio)
            .OrderBy(p => p.Nome, StringComparer.Create(PtBr, true)).Select(p => new OpcaoDoRelatorio(p.Id, p.Nome)).ToList();
        var procedimentos = (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false))
            .OrderBy(t => t.Nome, StringComparer.Create(PtBr, true)).Select(t => new OpcaoDoRelatorio(t.Id, t.Nome)).ToList();
        return new OpcoesDosRelatorios(acesso.Disponiveis, profissionais, procedimentos, proprio, acesso.VeDinheiro);
    }

    public async Task<RelatorioPronto> GerarAsync(PedidoDeRelatorio pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var acesso = AcessoAosRelatorios.De(Usuario);
        if (!acesso.Disponiveis.Contains(pedido.Tipo))
        {
            throw new UnauthorizedAccessException(AcessoAosRelatorios.FraseSemAcesso(pedido.Tipo));
        }

        var (inicio, fim) = pedido.Fim < pedido.Inicio ? (pedido.Fim, pedido.Inicio) : (pedido.Inicio, pedido.Fim);
        if (fim.DayNumber - inicio.DayNumber + 1 > MaximoDeDias)
        {
            throw new ArgumentOutOfRangeException(nameof(pedido), $"O período vai até {MaximoDeDias} dias: escolha um intervalo menor.");
        }

        // O profissional que vê só a própria agenda: o filtro vem travado nele, peça o que pedir.
        if (acesso.SoOProprio)
        {
            var meu = await MeuProfissionalAsync(ct).ConfigureAwait(false)
                ?? throw new UnauthorizedAccessException("Seu acesso não está ligado a uma agenda: peça à gerência para ligar.");
            pedido = pedido with { ProfissionalId = meu };
        }

        pedido = pedido with { Inicio = inicio, Fim = fim };
        var montado = pedido.Tipo switch
        {
            TipoDeRelatorio.Atendimentos => await AtendimentosAsync(pedido, acesso, ct).ConfigureAwait(false),
            TipoDeRelatorio.Producao => await ProducaoAsync(pedido, acesso, ct).ConfigureAwait(false),
            TipoDeRelatorio.Financeiro => await FinanceiroAsync(pedido, ct).ConfigureAwait(false),
            TipoDeRelatorio.Particular => await ParticularAsync(pedido, ct).ConfigureAwait(false),
            TipoDeRelatorio.Pacientes => await PacientesAsync(pedido, ct).ConfigureAwait(false),
            TipoDeRelatorio.ReceitaPrevista => await ReceitaPrevistaAsync(pedido, ct).ConfigureAwait(false),
            TipoDeRelatorio.Rdo => await RdoAsync(pedido, ct).ConfigureAwait(false),
            _ => await ConveniosAsync(pedido, ct).ConfigureAwait(false),
        };
        var filtros = await ResumoDosFiltrosAsync(pedido, ct).ConfigureAwait(false);
        return new RelatorioPronto(pedido.Tipo, AcessoAosRelatorios.Titulo(pedido.Tipo), inicio, fim, filtros, montado.Numeros, montado.Tabelas, montado.Avisos,
            montado.Grafico, Agora, string.IsNullOrWhiteSpace(Usuario.Nome) ? "Sem nome" : Usuario.Nome) { Ponte = montado.Ponte };
    }

    private sealed record Montado(IReadOnlyList<NumeroDoRelatorio> Numeros, IReadOnlyList<TabelaDoRelatorio> Tabelas, IReadOnlyList<string> Avisos, GraficoDoRelatorio? Grafico = null,
        string? Ponte = null);

    private sealed record LinhaDaAgenda(Guid Id, DateOnly Data, Guid ProfissionalId, Guid PacienteId, TipoDeAgendamento Tipo, Guid? ConvenioId, Guid? TipoDeAtendimentoId,
        SituacaoDoAgendamento Situacao, DateTimeOffset? ChegouEm, DateTimeOffset? AtendimentoIniciadoEm, DateTimeOffset? ChamadoEm, Guid? GuiaId, Guid? TabelaDoConvenioId);

    // ═════════════ 1. Atendimentos ═════════════

    private async Task<Montado> AtendimentosAsync(PedidoDeRelatorio p, AcessoAosRelatorios acesso, CancellationToken ct)
    {
        var agenda = await AgendaAsync(p, ct).ConfigureAwait(false);
        var nomes = await NomesDosProfissionaisAsync(agenda.Select(a => a.ProfissionalId), ct).ConfigureAwait(false);
        var contagem = ContagemDaAgenda.De(agenda.Select(a => (a.Situacao, Espera(a))));
        var numeros = new List<NumeroDoRelatorio>
        {
            new("Atendidos", contagem.Atendidos, TipoDaColuna.Inteiro, ApoioDosAtendidos(p, agenda, contagem)),
            new("Faltas", contagem.Faltas, TipoDaColuna.Inteiro, contagem.TaxaDeFaltas is { } t ? $"{t.ToString("0.0", PtBr)}% de atendidos mais faltas" : "sem atendimento resolvido"),
            new("Cancelados", contagem.Cancelados, TipoDaColuna.Inteiro),
            new("Espera média", contagem.EsperaMedia, TipoDaColuna.Minutos, "da chegada ao início do atendimento"),
        };

        var porProfissional = agenda.GroupBy(a => a.ProfissionalId)
            .Select(g => (Nome: nomes.GetValueOrDefault(g.Key, "Profissional"), C: ContagemDaAgenda.De(g.Select(a => (a.Situacao, Espera(a))))))
            .OrderByDescending(x => x.C.Atendidos).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true))
            .Select(x => Linha(x.Nome, x.C.Marcados, x.C.Atendidos, x.C.Faltas, x.C.Cancelados, x.C.TaxaDeFaltas, x.C.EsperaMedia)).ToList();
        var colunas = Colunas(("Profissional", TipoDaColuna.Texto), ("Marcados", TipoDaColuna.Inteiro), ("Atendidos", TipoDaColuna.Inteiro), ("Faltas", TipoDaColuna.Inteiro),
            ("Cancelados", TipoDaColuna.Inteiro), ("Taxa de faltas", TipoDaColuna.Percentual), ("Espera média", TipoDaColuna.Minutos));
        var total = Linha("Total", contagem.Marcados, contagem.Atendidos, contagem.Faltas, contagem.Cancelados, contagem.TaxaDeFaltas, contagem.EsperaMedia);

        var assistencias = await NomesDasAssistenciasAsync(agenda.Where(a => a.ConvenioId is null).Select(a => a.TabelaDoConvenioId), ct).ConfigureAwait(false);
        var porTipo = agenda.GroupBy(a => (Pagamento: a.ConvenioId is not null ? "Convênio" : a.TabelaDoConvenioId is { } t ? assistencias.GetValueOrDefault(t, "Assistência") : "Particular", a.Tipo))
            .OrderBy(g => g.Key.Pagamento == "Particular" ? 0 : g.Key.Pagamento == "Convênio" ? 2 : 1).ThenBy(g => g.Key.Pagamento, StringComparer.Create(PtBr, true)).ThenBy(g => g.Key.Tipo)
            .Select(g =>
            {
                var c = ContagemDaAgenda.De(g.Select(a => (a.Situacao, Espera(a))));
                return Linha(g.Key.Pagamento, NomeDoTipo(g.Key.Tipo), c.Marcados, c.Atendidos, c.Faltas, c.Cancelados, c.TaxaDeFaltas);
            }).ToList();

        var dias = Dias(p.Inicio, p.Fim);
        var grafico = dias.Count is > 1 and <= 31
            ? new GraficoDoRelatorio("Atendidos e faltas por dia; os números por profissional estão na tabela.", dias.Select(d => d.Day.ToString(PtBr)).ToList(), ["Atendidos", "Faltas"],
                dias.Select(d => (IReadOnlyList<decimal?>)[agenda.Count(a => a.Data == d && a.Situacao == SituacaoDoAgendamento.Atendido), agenda.Count(a => a.Data == d && a.Situacao == SituacaoDoAgendamento.Faltou)]).ToList())
            : null;

        var avisos = new List<string>();
        if (contagem.EsperaMedia is null && contagem.Atendidos > 0)
        {
            avisos.Add("Espera sem dado: os atendimentos do período não têm a chegada e o início registrados na fila.");
        }

        _ = acesso;
        return new Montado(numeros,
        [
            new TabelaDoRelatorio("Por profissional", colunas, porProfissional, total, "Nenhum horário marcado no período."),
            new TabelaDoRelatorio("Por tipo", Colunas(("Pagamento", TipoDaColuna.Texto), ("Tipo", TipoDaColuna.Texto), ("Marcados", TipoDaColuna.Inteiro), ("Atendidos", TipoDaColuna.Inteiro),
                ("Faltas", TipoDaColuna.Inteiro), ("Cancelados", TipoDaColuna.Inteiro), ("Taxa de faltas", TipoDaColuna.Percentual)), porTipo,
                Linha("Total", null, contagem.Marcados, contagem.Atendidos, contagem.Faltas, contagem.Cancelados, contagem.TaxaDeFaltas), "Nenhum horário marcado no período."),
        ], avisos, grafico);
    }

    // ═════════════ 2. Produção por profissional ═════════════

    private async Task<Montado> ProducaoAsync(PedidoDeRelatorio p, AcessoAosRelatorios acesso, CancellationToken ct)
    {
        var agenda = (await AgendaAsync(p, ct).ConfigureAwait(false)).Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).ToList();
        var nomes = await NomesDosProfissionaisAsync(agenda.Select(a => a.ProfissionalId), ct).ConfigureAwait(false);
        var veDinheiro = acesso.VeDinheiro || acesso.SoOProprio;

        // Produzido: a conta lançada do atendimento particular (o título que o balcão cria) e o valor da guia do convênio.
        var chaves = agenda.Where(a => a.ConvenioId is null).ToDictionary(a => ServicoDoBalcao.ChaveDoAtendimento(a.Id), a => a.Id);
        var chavesLista = chaves.Keys.ToList();
        var contas = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && chavesLista.Contains(t.ChaveDeOrigem))
                .Select(t => new { Chave = t.ChaveDeOrigem!, Valor = t.Parcelas.Sum(x => x.Valor) }), ct).ConfigureAwait(false))
            .GroupBy(t => chaves[t.Chave]).ToDictionary(g => g.Key, g => g.Sum(t => t.Valor));
        var guiasIds = agenda.Where(a => a.GuiaId is not null).Select(a => a.GuiaId!.Value).ToList();
        var guias = (await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => guiasIds.Contains(g.Id) && g.Situacao != SituacaoDaGuia.Cancelada), ct).ConfigureAwait(false))
            .ToDictionary(g => g.Id, g => g.Valor);
        decimal? Produzido(LinhaDaAgenda a) => a.ConvenioId is null
            ? contas.TryGetValue(a.Id, out var v) ? v : null
            : a.GuiaId is { } gid && guias.TryGetValue(gid, out var gv) ? gv : null;

        // Recebido no período, pela mesma conta dos Indicadores: o balcão pela data do recebimento (estorno fora, desconto
        // descontado), por profissional do atendimento; e o convênio pelo retorno registrado da guia no período.
        var recebidoParticular = new Dictionary<Guid, decimal>();
        // v114: o recebido do balcão não se separa por assistência: com esse filtro, a coluna fica sem número (e o aviso diz).
        var semRecebido = p.Pagamento == PagamentoDoRelatorio.Assistencia;
        if (p.Pagamento is PagamentoDoRelatorio.Todos or PagamentoDoRelatorio.Particular && veDinheiro)
        {
            var ind = await IndicadoresDoParticularSemBarreiraAsync(p, ct).ConfigureAwait(false);
            foreach (var x in ind)
            {
                recebidoParticular[x.Key] = x.Value;
            }
        }

        var recebidoConvenio = new Dictionary<Guid, decimal>();
        if (p.Pagamento is PagamentoDoRelatorio.Todos or PagamentoDoRelatorio.Convenio && veDinheiro)
        {
            var pagas = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.Situacao != SituacaoDaGuia.Cancelada && g.RetornoEm != null && g.RetornoEm >= p.Inicio && g.RetornoEm <= p.Fim
                    && g.ValorPago != null && g.ProfissionalId != null && (p.ProfissionalId == null || g.ProfissionalId == p.ProfissionalId))
                .Select(g => new { g.ProfissionalId, g.ValorPago }), ct).ConfigureAwait(false);
            foreach (var g in pagas.GroupBy(g => g.ProfissionalId!.Value))
            {
                recebidoConvenio[g.Key] = g.Sum(x => x.ValorPago!.Value);
            }
        }

        var ids = agenda.Select(a => a.ProfissionalId).Concat(recebidoParticular.Keys).Concat(recebidoConvenio.Keys).Distinct().ToList();
        foreach (var id in ids.Where(i => !nomes.ContainsKey(i)))
        {
            nomes[id] = (await NomesDosProfissionaisAsync([id], ct).ConfigureAwait(false)).GetValueOrDefault(id, "Profissional");
        }

        var linhas = ids.Select(id =>
        {
            var doProf = agenda.Where(a => a.ProfissionalId == id).ToList();
            var consultas = doProf.Count(a => a.Tipo is TipoDeAgendamento.Consulta or TipoDeAgendamento.Retorno);
            var exames = doProf.Count(a => a.Tipo == TipoDeAgendamento.Exame);
            var semConta = doProf.Count(a => Produzido(a) is null);
            var produzido = doProf.Sum(a => Produzido(a) ?? 0m);
            var recebido = recebidoParticular.GetValueOrDefault(id) + recebidoConvenio.GetValueOrDefault(id);
            return (Nome: nomes.GetValueOrDefault(id, "Profissional"), consultas, exames, semConta, produzido, recebido);
        }).OrderByDescending(x => x.consultas + x.exames).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true)).ToList();

        var colunas = new List<ColunaDoRelatorio> { new("Profissional"), new("Consultas e retornos", TipoDaColuna.Inteiro), new("Exames e procedimentos", TipoDaColuna.Inteiro) };
        if (veDinheiro)
        {
            colunas.AddRange([new("Sem valor lançado", TipoDaColuna.Inteiro), new("Produzido", TipoDaColuna.Dinheiro), new("Recebido dos atendimentos", TipoDaColuna.Dinheiro)]);
        }

        IReadOnlyList<object?> Celulas(string nome, int c, int e, int s, decimal prod, decimal rec) =>
            veDinheiro ? [nome, c, e, s, prod, semRecebido ? null : rec] : [nome, c, e];
        var tabela = new TabelaDoRelatorio("Por profissional", colunas, linhas.Select(x => Celulas(x.Nome, x.consultas, x.exames, x.semConta, x.produzido, x.recebido)).ToList(),
            Celulas("Total", linhas.Sum(x => x.consultas), linhas.Sum(x => x.exames), linhas.Sum(x => x.semConta), linhas.Sum(x => x.produzido), linhas.Sum(x => x.recebido)),
            "Nenhum atendimento no período.");

        var numeros = new List<NumeroDoRelatorio>
        {
            new("Atendimentos", agenda.Count, TipoDaColuna.Inteiro, $"{Quantos(linhas.Sum(x => x.consultas), "consulta ou retorno", "consultas e retornos")}, {Quantos(linhas.Sum(x => x.exames), "exame", "exames")}"),
        };
        var avisos = new List<string>();
        if (veDinheiro)
        {
            numeros.Add(new("Produzido", linhas.Sum(x => x.produzido), TipoDaColuna.Dinheiro, "conta lançada do particular e valor da guia do convênio"));
            if (!semRecebido) numeros.Add(new("Recebido dos atendimentos", linhas.Sum(x => x.recebido), TipoDaColuna.Dinheiro, "balcão pela data do recebimento; convênio pelo retorno da guia"));
            else avisos.Add("O recebido não é separado por assistência: veja o Financeiro sem esse filtro.");
            // G23: o "Entrou" do Início, dos Indicadores e do Fluxo, pela mesma regra (BaseDeLeitura.EntrouNoPeriodo). O recebido
            // dos atendimentos é a parte dele ligada a um atendimento; a diferença (conta a receber avulsa, outra receita) fica escrita.
            if (acesso.VeDinheiro && !acesso.SoOProprio && p.ProfissionalId is null && p.Pagamento == PagamentoDoRelatorio.Todos)
            {
                var entrou = await Dados.SomarAsync(BaseDeLeitura.EntrouNoPeriodo(Dados.Ler<Movimento>(), p.Inicio, p.Fim).Select(m => m.Valor), ct).ConfigureAwait(false);
                var foraDosAtendimentos = entrou - linhas.Sum(x => x.recebido);
                numeros.Add(new("Entrou na clínica", entrou, TipoDaColuna.Dinheiro, foraDosAtendimentos > 0
                    ? $"{Dinheiro(foraDosAtendimentos)} não vieram de atendimento"
                    : "tudo veio de atendimento"));
            }
            var semConta = linhas.Sum(x => x.semConta);
            if (semConta > 0)
            {
                avisos.Add($"{Quantos(semConta, "atendimento ainda não tem", "atendimentos ainda não têm")} valor lançado (conta do balcão ou guia): não entram no produzido.");
            }
        }

        return new Montado(numeros, [tabela], avisos);
    }

    // ═════════════ 3. Financeiro ═════════════

    private async Task<Montado> FinanceiroAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var recebido = await particular.RecebidoAsync(p.Inicio, p.Fim, ct).ConfigureAwait(false);
        var fluxo = await financeiro.FluxoDeCaixaAsync(p.Inicio, p.Fim, AgrupamentoDoFluxo.Dia, null, ct).ConfigureAwait(false);
        var dre = await financeiro.ResultadoDoMesAsync(p.Fim.Year, p.Fim.Month, null, null, ct).ConfigureAwait(false);

        var formas = new (FormaNoBalcao Forma, string Nome, decimal Valor)[]
        {
            (FormaNoBalcao.Dinheiro, "Dinheiro", recebido.Dinheiro),
            (FormaNoBalcao.Pix, "PIX", recebido.Pix),
            (FormaNoBalcao.CartaoDeDebito, "Cartão de débito", recebido.CartaoDeDebito),
            (FormaNoBalcao.CartaoDeCredito, "Cartão de crédito", recebido.CartaoDeCredito),
        }.Where(f => p.Forma is null || f.Forma == p.Forma).ToList();
        var totalFormas = formas.Sum(f => f.Valor);
        var porForma = formas.Select(f => Linha(f.Nome, f.Valor, totalFormas == 0 ? null : (object)Math.Round(f.Valor * 100m / totalFormas, 1, MidpointRounding.AwayFromZero))).ToList();

        // v99 (Chefe, 01/12/2026): sem o recurso "Saldo em contas", o "Caixa por dia" fica sem a coluna do saldo no fim do dia.
        var comSaldo = await CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoAsync(recursos, CDML.Dominio.Recursos.CatalogoDeRecursos.SaldoEmContas, ct).ConfigureAwait(false);
        var caixa = fluxo.Periodos.Where(d => d.Entraram != 0 || d.Sairam != 0)
            .Select(d => comSaldo ? Linha(d.Inicio, d.Entraram, d.Sairam, d.Entraram - d.Sairam, d.SaldoReal) : Linha(d.Inicio, d.Entraram, d.Sairam, d.Entraram - d.Sairam)).ToList();
        var colunasDoCaixa = new List<(string, TipoDaColuna)> { ("Dia", TipoDaColuna.Data), ("Entrou", TipoDaColuna.Dinheiro), ("Saiu", TipoDaColuna.Dinheiro), ("Diferença", TipoDaColuna.Dinheiro) };
        if (comSaldo) colunasDoCaixa.Add(("Saldo no fim do dia", TipoDaColuna.Dinheiro));

        // Contas a receber e a pagar em aberto, por vencimento: o que já venceu (até o início) numa linha, e cada dia do período.
        var abertas = await Dados.ListarAsync(BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(x => x.Vencimento <= p.Fim)
            .Select(x => new { x.Natureza, x.Vencimento, Saldo = x.Valor - x.ValorBaixado }), ct).ConfigureAwait(false);
        var vencidas = abertas.Where(x => x.Vencimento < p.Inicio).ToList();
        var porVencimento = new List<IReadOnlyList<object?>>();
        if (vencidas.Count > 0)
        {
            porVencimento.Add(Linha($"Antes de {p.Inicio:dd/MM/yyyy}", vencidas.Where(x => x.Natureza == NaturezaDoTitulo.Receber).Sum(x => x.Saldo),
                vencidas.Where(x => x.Natureza == NaturezaDoTitulo.Pagar).Sum(x => x.Saldo)));
        }

        porVencimento.AddRange(abertas.Where(x => x.Vencimento >= p.Inicio).GroupBy(x => x.Vencimento).OrderBy(g => g.Key)
            .Select(g => Linha(g.Key, g.Where(x => x.Natureza == NaturezaDoTitulo.Receber).Sum(x => x.Saldo), g.Where(x => x.Natureza == NaturezaDoTitulo.Pagar).Sum(x => x.Saldo))));

        var linhasDre = dre.Linhas.Select(l => Linha($"{l.Codigo} {l.Nome}", l.Natureza == NaturezaDaCategoria.Receita ? "Receita" : "Despesa", l.Valor, l.ValorComparado)).ToList();
        var nomeDoMes = GuardiaoDoPeriodo.NomeDoMes(dre.Ano, dre.Mes);

        var numeros = new List<NumeroDoRelatorio>
        {
            new("Recebido no balcão", p.Forma is null ? recebido.Total : totalFormas, TipoDaColuna.Dinheiro, Quantos(recebido.Recebimentos, "recebimento", "recebimentos")),
            new("Entrou nas contas", fluxo.Entraram, TipoDaColuna.Dinheiro, "entradas em conta, sem transferências"),
            new("Saiu das contas", fluxo.Sairam, TipoDaColuna.Dinheiro),
            new($"Resultado de {nomeDoMes}", dre.Resultado, TipoDaColuna.Dinheiro, dre.MesFechado ? "pela competência (DRE), mês fechado" : "pela competência (DRE), não é o caixa; mês aberto"),
        };
        var avisos = new List<string>();
        if (p.Forma is not null)
        {
            avisos.Add("A forma de pagamento filtra só o recebido no balcão; o caixa, as contas e o resultado são da clínica inteira.");
        }

        return new Montado(numeros,
        [
            new TabelaDoRelatorio("Recebido por forma de pagamento", Colunas(("Forma", TipoDaColuna.Texto), ("Recebido", TipoDaColuna.Dinheiro), ("Parte", TipoDaColuna.Percentual)), porForma,
                Linha("Total", totalFormas, totalFormas == 0 ? null : 100m)),
            new TabelaDoRelatorio("Caixa por dia", Colunas([.. colunasDoCaixa]),
                caixa, comSaldo ? Linha("Total", fluxo.Entraram, fluxo.Sairam, fluxo.Entraram - fluxo.Sairam, null) : Linha("Total", fluxo.Entraram, fluxo.Sairam, fluxo.Entraram - fluxo.Sairam),
                "Nenhum movimento nas contas no período."),
            new TabelaDoRelatorio("Contas em aberto por vencimento", Colunas(("Vencimento", TipoDaColuna.Data), ("A receber", TipoDaColuna.Dinheiro), ("A pagar", TipoDaColuna.Dinheiro)),
                porVencimento, Linha("Total", abertas.Where(x => x.Natureza == NaturezaDoTitulo.Receber).Sum(x => x.Saldo), abertas.Where(x => x.Natureza == NaturezaDoTitulo.Pagar).Sum(x => x.Saldo)),
                "Nenhuma conta em aberto até o fim do período."),
            new TabelaDoRelatorio($"Resultado de {nomeDoMes} (DRE simples)", Colunas(("Categoria", TipoDaColuna.Texto), ("Natureza", TipoDaColuna.Texto), ("Valor", TipoDaColuna.Dinheiro), ("Mês anterior", TipoDaColuna.Dinheiro)),
                [.. linhasDre, Linha("Receitas", null, dre.Receitas, null), Linha("Despesas", null, dre.Despesas, null)],
                Linha("Resultado", null, dre.Resultado, dre.ResultadoComparado), "Nenhum lançamento com competência no mês."),
        ], avisos,
        new GraficoDoRelatorio("Recebido no balcão por forma de pagamento.", formas.Select(f => f.Nome).ToList(), ["Recebido"], formas.Select(f => (IReadOnlyList<decimal?>)[f.Valor]).ToList()));
    }

    // ═════════════ 4. Particular ═════════════

    private async Task<Montado> ParticularAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var ind = await particular.IndicadoresAsync(p.Inicio, p.Fim, ct).ConfigureAwait(false);
        var atraso = await AtrasoDoParticularAsync(ct).ConfigureAwait(false);
        var pacotes = await PacotesAsync(p, ct).ConfigureAwait(false);
        var profissionais = ind.PorProfissional.Where(x => p.ProfissionalId is null || x.ProfissionalId == p.ProfissionalId).ToList();

        // Com o filtro de profissional, os números de cima são os dele (os mesmos da linha da tabela).
        var so = p.ProfissionalId is null ? null : profissionais.FirstOrDefault();
        var recebido = so?.Recebido ?? ind.Recebido;
        var atendidos = so?.Atendimentos ?? ind.Atendimentos;
        var faltas = so?.Faltas ?? ind.Faltas;
        var numeros = new List<NumeroDoRelatorio>
        {
            p.ProfissionalId is null
                ? new("Ticket médio", ind.TicketMedio, TipoDaColuna.Dinheiro, $"{Formatar(ind.Recebido, TipoDaColuna.Dinheiro)} em {Quantos(ind.Recebimentos, "recebimento", "recebimentos")}")
                : new("Ticket médio", atendidos == 0 ? null : Math.Round(recebido / atendidos, 2, MidpointRounding.AwayFromZero), TipoDaColuna.Dinheiro,
                    $"{Formatar(recebido, TipoDaColuna.Dinheiro)} em {Quantos(atendidos, "atendimento", "atendimentos")}"),
            new("Atendidos", atendidos, TipoDaColuna.Inteiro, Quantos(faltas, "falta", "faltas")),
            new("Particular em atraso", atraso.Total, TipoDaColuna.Dinheiro, $"hoje, {Quantos(atraso.Devedores, "paciente", "pacientes")}"),
        };

        return new Montado(numeros,
        [
            new TabelaDoRelatorio("Por profissional", Colunas(("Profissional", TipoDaColuna.Texto), ("Atendidos", TipoDaColuna.Inteiro), ("Faltas", TipoDaColuna.Inteiro), ("Taxa de faltas", TipoDaColuna.Percentual), ("Recebido", TipoDaColuna.Dinheiro)),
                profissionais.Select(x => Linha(x.Nome, x.Atendimentos, x.Faltas, x.TaxaDeFaltas, x.Recebido)).ToList(),
                Linha("Total", profissionais.Sum(x => x.Atendimentos), profissionais.Sum(x => x.Faltas), TaxaDeFaltas.De(profissionais.Sum(x => x.Atendimentos), profissionais.Sum(x => x.Faltas)), profissionais.Sum(x => x.Recebido)),
                "Nenhum atendimento particular no período."),
            new TabelaDoRelatorio("Atraso por faixa (hoje)", Colunas(("Faixa", TipoDaColuna.Texto), ("Pacientes", TipoDaColuna.Inteiro), ("Parcelas", TipoDaColuna.Inteiro), ("Valor", TipoDaColuna.Dinheiro)),
                atraso.Faixas.Select(f => Linha(f.Nome, f.Devedores, f.Parcelas, f.Valor)).ToList(), Linha("Total", atraso.Devedores, atraso.Faixas.Sum(f => f.Parcelas), atraso.Total)),
            new TabelaDoRelatorio("Quem deve (hoje)", Colunas(("Paciente", TipoDaColuna.Texto), ("Parcelas", TipoDaColuna.Inteiro), ("Maior atraso", TipoDaColuna.Dias), ("Vencimento mais antigo", TipoDaColuna.Data), ("Valor", TipoDaColuna.Dinheiro)),
                atraso.PorDevedor.Select(d => Linha(d.Nome, d.Parcelas, d.MaiorAtrasoEmDias, d.VencimentoMaisAntigo, d.Valor)).ToList(), null, "Nenhum particular em atraso hoje."),
            new TabelaDoRelatorio("Pacotes no período", Colunas(("Pacote", TipoDaColuna.Texto), ("Vendidos", TipoDaColuna.Inteiro), ("Valor vendido", TipoDaColuna.Dinheiro), ("Sessões usadas", TipoDaColuna.Inteiro)),
                pacotes.Select(x => Linha(x.Nome, x.Vendidos, x.Valor, x.Sessoes)).ToList(),
                Linha("Total", pacotes.Sum(x => x.Vendidos), pacotes.Sum(x => x.Valor), pacotes.Sum(x => x.Sessoes)), "Nenhum pacote vendido nem sessão usada no período."),
        ],
        [
            "A inadimplência é a de hoje (a mesma da Régua de cobrança e dos Indicadores); não muda com o período.",
            "Pacotes: vendidos pela data da venda (sem os cancelados); sessões pela data do atendimento, sem as devolvidas.",
        ],
        ind.PorDia.Count is > 1 and <= 31
            ? new GraficoDoRelatorio("Recebido no balcão por dia.", ind.PorDia.Select(d => d.Dia.Day.ToString(PtBr)).ToList(), ["Recebido"], ind.PorDia.Select(d => (IReadOnlyList<decimal?>)[d.Recebido]).ToList())
            : null);
    }

    private sealed record PacoteNoRelatorio(string Nome, int Vendidos, decimal Valor, int Sessoes);

    /// <summary>Pacotes vendidos (pela data da venda, sem os cancelados) e sessões usadas (pela data do atendimento, sem as devolvidas) no período.</summary>
    private async Task<List<PacoteNoRelatorio>> PacotesAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var vendidos = await Dados.ListarAsync(Dados.Ler<PacoteDoPaciente>()
            .Where(x => x.CanceladoEm == null && x.VendidoNoDia >= p.Inicio && x.VendidoNoDia <= p.Fim)
            .Select(x => new { x.Nome, x.Preco }), ct).ConfigureAwait(false);
        var sessoes = await Dados.ListarAsync(
            from c in Dados.Ler<ConsumoDePacote>()
            join x in Dados.Ler<PacoteDoPaciente>() on c.PacoteId equals x.Id
            join a in Dados.Ler<Agendamento>() on c.AgendamentoId equals a.Id
            where c.DevolvidoEm == null && c.Dia >= p.Inicio && c.Dia <= p.Fim && (p.ProfissionalId == null || a.ProfissionalId == p.ProfissionalId)
            select x.Nome, ct).ConfigureAwait(false);
        return vendidos.Select(v => v.Nome).Concat(sessoes).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal)
            .Select(n => new PacoteNoRelatorio(n, vendidos.Count(v => v.Nome == n), vendidos.Where(v => v.Nome == n).Sum(v => v.Preco), sessoes.Count(s => s == n)))
            .ToList();
    }

    private sealed record FaixaDoAtraso(string Nome, int? Devedores, int Parcelas, decimal Valor);

    private sealed record DevedorDoAtraso(string Nome, int Parcelas, int MaiorAtrasoEmDias, DateOnly VencimentoMaisAntigo, decimal Valor);

    private sealed record AtrasoDoParticular(decimal Total, int Devedores, IReadOnlyList<FaixaDoAtraso> Faixas, IReadOnlyList<DevedorDoAtraso> PorDevedor);

    /// <summary>O particular em atraso hoje: a leitura da régua (a mesma dos Indicadores), ou a do financeiro sem a régua.</summary>
    private async Task<AtrasoDoParticular> AtrasoDoParticularAsync(CancellationToken ct)
    {
        if (cobranca is not null)
        {
            var r = await cobranca.InadimplenciaAsync(CDML.Dominio.Cobranca.OrigemDoTitulo.Particular, null, ct).ConfigureAwait(false);
            return new AtrasoDoParticular(r.Total, r.Devedores, r.Faixas.Select(f => new FaixaDoAtraso(f.Nome, f.Devedores, f.Parcelas, f.Valor)).ToList(),
                r.PorDevedor.Select(d => new DevedorDoAtraso(d.Nome, d.Parcelas, d.MaiorAtrasoEmDias, d.VencimentoMaisAntigo, d.Valor)).ToList());
        }

        var i = await financeiro.InadimplenciaAsync(NaturezaDoTitulo.Receber, null, TipoDeContraparte.Paciente, null, ct).ConfigureAwait(false);
        return new AtrasoDoParticular(i.Total, i.Devedores.Count, i.Faixas.Select(f => new FaixaDoAtraso(f.Rotulo, null, f.Quantidade, f.Valor)).ToList(),
            i.Devedores.Select(d => new DevedorDoAtraso(d.Nome, d.Parcelas, d.MaiorAtrasoEmDias, d.VencimentoMaisAntigo, d.Valor)).ToList());
    }

    // ═════════════ 5. Pacientes ═════════════

    private async Task<Montado> PacientesAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var inicioUtc = new DateTimeOffset(p.Inicio.ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var fimUtc = new DateTimeOffset(p.Fim.AddDays(1).ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var novos = await Dados.ContarAsync(Dados.Ler<Paciente>().Where(x => x.MescladoNoId == null && x.CriadoEm >= inicioUtc && x.CriadoEm < fimUtc), ct).ConfigureAwait(false);

        var agenda = await AgendaAsync(p, ct).ConfigureAwait(false);
        var atendidos = agenda.Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).Select(a => a.PacienteId).Distinct().ToList();
        var jaVieram = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Atendido && a.Data < p.Inicio && atendidos.Contains(a.PacienteId))
            .Select(a => a.PacienteId).Distinct(), ct).ConfigureAwait(false)).Count;

        // Aniversariantes do mês do fim do período.
        var mes = p.Fim.Month;
        var aniversariantes = (await Dados.ListarAsync(Dados.Ler<Paciente>().Where(x => x.MescladoNoId == null && x.DataDeNascimento != null && x.DataDeNascimento.Value.Month == mes)
                .Join(Dados.Ler<Contraparte>(), x => x.Id, c => c.Id, (x, c) => new { c.Nome, Nascimento = x.DataDeNascimento!.Value }), ct).ConfigureAwait(false))
            .OrderBy(x => x.Nascimento.Day).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true))
            .Select(x => Linha(x.Nome, $"{x.Nascimento.Day:00}/{x.Nascimento.Month:00}", IdadeEm(x.Nascimento, new DateOnly(p.Fim.Year, mes, 1).AddMonths(1).AddDays(-1)))).ToList();

        // Faltosos: a regra da recepção (mínimo de faltas na janela), contada até o fim do período.
        var regra = await Dados.PrimeiroAsync(Dados.Ler<RegraDoFaltoso>().Where(r => r.Id == RegraDoFaltoso.IdUnico), ct).ConfigureAwait(false) ?? RegraDoFaltoso.Padrao();
        var desde = regra.InicioDaJanela(p.Fim);
        var faltas = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Faltou && a.Data >= desde && a.Data <= p.Fim
                && (p.ProfissionalId == null || a.ProfissionalId == p.ProfissionalId))
            .GroupBy(a => a.PacienteId).Select(g => new { PacienteId = g.Key, Faltas = g.Count(), Ultima = g.Max(a => a.Data) }), ct).ConfigureAwait(false);
        var faltosos = faltas.Where(f => regra.Faltoso(f.Faltas)).ToList();
        var idsFaltosos = faltosos.Select(f => f.PacienteId).ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => idsFaltosos.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
        var linhasFaltosos = faltosos.OrderByDescending(f => f.Faltas).ThenBy(f => nomes.GetValueOrDefault(f.PacienteId, ""), StringComparer.Create(PtBr, true))
            .Select(f => Linha(nomes.GetValueOrDefault(f.PacienteId, "Paciente"), f.Faltas, f.Ultima)).ToList();

        var tabelas = new List<TabelaDoRelatorio>();
        var avisos = new List<string>();
        int? pararamDeVir = null;
        if (Usuario.Pode(PermissoesDaRetencao.Trabalhar))
        {
            var painel = await retencao.PainelAsync(null, null, ct).ConfigureAwait(false);
            if (painel.Regra is { } r)
            {
                var lista = painel.Pacientes.Where(x => p.ProfissionalId is null || x.UltimoProfissionalId == p.ProfissionalId).ToList();
                pararamDeVir = lista.Count;
                tabelas.Add(new TabelaDoRelatorio($"Quem parou de vir (regra “{r.Nome}”, hoje)", Colunas(("Paciente", TipoDaColuna.Texto), ("Último atendimento", TipoDaColuna.Data), ("Dias sem vir", TipoDaColuna.Dias), ("Com", TipoDaColuna.Texto)),
                    lista.Select(x => Linha(x.Paciente, x.UltimoAtendimento, x.DiasSem, x.UltimoCom)).ToList(), null, "Ninguém na lista da regra hoje."));
            }
            else
            {
                avisos.Add("Quem parou de vir: a clínica ainda não tem regra de retenção. Cadastre uma em Recepção › Pacientes para voltar.");
            }
        }
        else
        {
            avisos.Add("Quem parou de vir: aparece para quem trabalha a retenção.");
        }

        tabelas.Insert(0, new TabelaDoRelatorio($"Faltosos ({regra.MinimoDeFaltas} faltas ou mais em {regra.JanelaEmMeses} meses)", Colunas(("Paciente", TipoDaColuna.Texto), ("Faltas", TipoDaColuna.Inteiro), ("Última falta", TipoDaColuna.Data)),
            linhasFaltosos, null, "Nenhum paciente faltoso pela regra da clínica."));
        tabelas.Insert(0, new TabelaDoRelatorio($"Aniversariantes de {GuardiaoDoPeriodo.NomeDoMes(p.Fim.Year, mes)}", Colunas(("Paciente", TipoDaColuna.Texto), ("Dia", TipoDaColuna.Texto), ("Faz", TipoDaColuna.Inteiro)),
            aniversariantes, null, "Nenhum aniversariante no mês."));

        var numeros = new List<NumeroDoRelatorio>
        {
            new("Novos", novos, TipoDaColuna.Inteiro, "cadastrados no período"),
            new("Atendidos", atendidos.Count, TipoDaColuna.Inteiro, $"{Quantos(jaVieram, "já tinha vindo antes", "já tinham vindo antes")}"),
            new("Recorrentes", atendidos.Count == 0 ? null : jaVieram, TipoDaColuna.Inteiro, atendidos.Count == 0 ? "sem atendimento no período" : $"{Math.Round(jaVieram * 100m / atendidos.Count, 1, MidpointRounding.AwayFromZero).ToString("0.0", PtBr)}% dos atendidos"),
            new("Faltosos", faltosos.Count, TipoDaColuna.Inteiro, "pela regra da recepção"),
        };
        if (pararamDeVir is { } q)
        {
            numeros.Add(new("Pararam de vir", q, TipoDaColuna.Inteiro, "pela regra de retenção, hoje"));
        }

        return new Montado(numeros, tabelas, avisos);
    }

    // ═════════════ 6. Convênios ═════════════

    private async Task<Montado> ConveniosAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var ind = await faturamento.IndicadoresDosConveniosAsync(p.Inicio, p.Fim, ct).ConfigureAwait(false);
        var guias = await Dados.ListarAsync(Dados.Ler<Guia>().Where(g => g.DataDoAtendimento >= p.Inicio && g.DataDoAtendimento <= p.Fim
            && (p.ProfissionalId == null || g.ProfissionalId == p.ProfissionalId)), ct).ConfigureAwait(false);
        var porSituacao = guias.GroupBy(g => g.Situacao).OrderBy(g => g.Key)
            .Select(g => Linha(NomeDaSituacao(g.Key), g.Count(), g.Sum(x => x.Valor))).ToList();

        var numeros = new List<NumeroDoRelatorio>
        {
            new("Guias do período", guias.Count(g => g.Situacao != SituacaoDaGuia.Cancelada), TipoDaColuna.Inteiro, "pela data do atendimento, sem as canceladas"),
            new("Glosa", ind.PercentualDeGlosa, TipoDaColuna.Percentual, ind.GuiasComRetorno == 0 ? "sem guia com retorno no período" : $"{Formatar(ind.Glosado, TipoDaColuna.Dinheiro)} de {Formatar(ind.Apresentado, TipoDaColuna.Dinheiro)}"),
            new("Prazo médio de pagamento", ind.PrazoRealEmDias, TipoDaColuna.Dias, "da baixa ao retorno registrado"),
        };
        return new Montado(numeros,
        [
            new TabelaDoRelatorio("Guias por situação", Colunas(("Situação", TipoDaColuna.Texto), ("Guias", TipoDaColuna.Inteiro), ("Valor", TipoDaColuna.Dinheiro)), porSituacao,
                Linha("Total", guias.Count, guias.Sum(g => g.Valor)), "Nenhuma guia com atendimento no período."),
            new TabelaDoRelatorio("Glosa e prazo por convênio", Colunas(("Convênio", TipoDaColuna.Texto), ("Guias com retorno", TipoDaColuna.Inteiro), ("Apresentado", TipoDaColuna.Dinheiro),
                    ("Glosado", TipoDaColuna.Dinheiro), ("Glosa", TipoDaColuna.Percentual), ("Prazo real", TipoDaColuna.Dias), ("Combinado", TipoDaColuna.Dias)),
                ind.Convenios.Select(c => Linha(c.Nome, c.GuiasComRetorno, c.Apresentado, c.Glosado, c.PercentualDeGlosa, c.PrazoRealEmDias, c.PrazoCombinadoEmDias)).ToList(),
                Linha("Total", ind.GuiasComRetorno, ind.Apresentado, ind.Glosado, ind.PercentualDeGlosa, ind.PrazoRealEmDias, null), "Nenhuma guia com retorno registrado no período."),
        ], p.ProfissionalId is null ? [] : ["O profissional filtra as guias por situação; glosa e prazo são do convênio inteiro."]);
    }

    // ═════════════ Peças ═════════════

    private async Task<List<LinhaDaAgenda>> AgendaAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var q = RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), p.Inicio, p.Fim);
        if (p.ProfissionalId is { } prof)
        {
            q = q.Where(a => a.ProfissionalId == prof);
        }

        if (p.TipoDeAtendimentoId is { } tipo)
        {
            q = q.Where(a => a.TipoDeAtendimentoId == tipo);
        }

        q = p.Pagamento switch
        {
            PagamentoDoRelatorio.Particular => RegraDosAtendimentos.SoParticular(q),
            PagamentoDoRelatorio.Convenio => RegraDosAtendimentos.SoConvenio(q),
            PagamentoDoRelatorio.Assistencia => RegraDosAtendimentos.SoAssistencia(q),
            _ => q,
        };
        return await Dados.ListarAsync(q.Select(a => new LinhaDaAgenda(a.Id, a.Data, a.ProfissionalId, a.PacienteId, a.Tipo, a.ConvenioId, a.TipoDeAtendimentoId, a.Situacao,
            a.ChegouEm, a.AtendimentoIniciadoEm, a.ChamadoEm, a.GuiaId, a.TabelaDoConvenioId)), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// O recebido do balcão por profissional, com a regra dos Indicadores do particular (<see cref="ILeiturasDoParticular"/>). O
    /// profissional que vê só o próprio não tem Financeiro.Ver: aí a mesma conta é feita aqui, só sobre os atendimentos dele.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> IndicadoresDoParticularSemBarreiraAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        if (Usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            var ind = await particular.IndicadoresAsync(p.Inicio, p.Fim, ct).ConfigureAwait(false);
            return ind.PorProfissional.Where(x => p.ProfissionalId is null || x.ProfissionalId == p.ProfissionalId).ToDictionary(x => x.ProfissionalId, x => x.Recebido);
        }

        var prof = p.ProfissionalId;
        var lista = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.Data >= p.Inicio && r.Data <= p.Fim && r.EstornadoEm == null)
            .Join(Dados.Ler<Agendamento>(), r => r.AgendamentoId, a => a.Id, (r, a) => new { a.ProfissionalId, Valor = r.Valor - r.Desconto - (Dados.Ler<DevolucaoNoBalcao>().Where(d => d.RecebimentoId == r.Id).Sum(d => (decimal?)d.Valor) ?? 0m) })
            .Where(x => x.ProfissionalId == prof), ct).ConfigureAwait(false);
        return lista.GroupBy(x => x.ProfissionalId).ToDictionary(g => g.Key, g => g.Sum(x => x.Valor));
    }

    private async Task<Guid?> MeuProfissionalAsync(CancellationToken ct) =>
        Usuario.Id is { } id
            ? await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId == id).Select(a => (Guid?)a.Id), ct).ConfigureAwait(false)
            : null;

    private async Task<Dictionary<Guid, string>> NomesDosProfissionaisAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        return (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => lista.Contains(x.Id)).Select(x => new { x.Id, x.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id, x => x.Nome);
    }

    private async Task<IReadOnlyList<string>> ResumoDosFiltrosAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var resumo = new List<string> { $"{p.Inicio:dd/MM/yyyy} a {p.Fim:dd/MM/yyyy}" };
        var usaAgenda = p.Tipo is TipoDeRelatorio.Atendimentos or TipoDeRelatorio.Producao or TipoDeRelatorio.Pacientes or TipoDeRelatorio.ReceitaPrevista or TipoDeRelatorio.Rdo;
        if (p.ProfissionalId is { } prof && p.Tipo != TipoDeRelatorio.Financeiro)
        {
            resumo.Add((await NomesDosProfissionaisAsync([prof], ct).ConfigureAwait(false)).GetValueOrDefault(prof, "Profissional"));
        }

        if (p.TipoDeAtendimentoId is { } tipo && usaAgenda)
        {
            resumo.Add(await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipo).Select(t => t.Nome), ct).ConfigureAwait(false) ?? "Procedimento");
        }

        if (p.Pagamento != PagamentoDoRelatorio.Todos && usaAgenda)
        {
            resumo.Add(p.Pagamento switch { PagamentoDoRelatorio.Particular => "Particular", PagamentoDoRelatorio.Assistencia => "Assistência ou cartão", _ => "Convênio" });
        }

        if (p.Forma is { } f && p.Tipo == TipoDeRelatorio.Financeiro)
        {
            resumo.Add(NomeDaForma(f));
        }

        return resumo;
    }

    /// <summary>Espera em minutos: da chegada ao início do atendimento (ou à chamada, se o início não foi registrado).</summary>
    private static int? Espera(LinhaDaAgenda a) =>
        a.ChegouEm is { } chegou && (a.AtendimentoIniciadoEm ?? a.ChamadoEm) is { } inicio && inicio >= chegou ? (int)Math.Floor((inicio - chegou).TotalMinutes) : null;

    private static int IdadeEm(DateOnly nascimento, DateOnly dia)
    {
        var idade = dia.Year - nascimento.Year;
        return nascimento.AddYears(idade) > dia ? idade - 1 : idade;
    }

    private static List<DateOnly> Dias(DateOnly de, DateOnly ate)
    {
        var dias = new List<DateOnly>();
        for (var d = de; d <= ate; d = d.AddDays(1))
        {
            dias.Add(d);
        }

        return dias;
    }

    private static object?[] Linha(params object?[] celulas) => celulas;

    private static List<ColunaDoRelatorio> Colunas(params (string Rotulo, TipoDaColuna Tipo)[] colunas) => colunas.Select(c => new ColunaDoRelatorio(c.Rotulo, c.Tipo)).ToList();

    private static string Dinheiro(decimal v) => "R$ " + v.ToString("N2", PtBr);

    /// <summary>
    /// D070: com particular e convênio juntos, o apoio diz quantos são particulares: é o número dos Indicadores (a mesma regra,
    /// RegraDosAtendimentos, só o particular).
    /// </summary>
    private static string ApoioDosAtendidos(PedidoDeRelatorio p, IReadOnlyList<LinhaDaAgenda> agenda, ContagemDaAgenda contagem)
    {
        var marcados = $"de {Quantos(contagem.Marcados, "marcado", "marcados")}";
        if (p.Pagamento != PagamentoDoRelatorio.Todos) return marcados;
        var particulares = agenda.Count(a => RegraDosAtendimentos.Particular(a.ConvenioId) && RegraDosAtendimentos.Atendido(a.Situacao));
        return particulares == contagem.Atendidos ? $"{marcados}, todos particulares" : $"{marcados}; {particulares} particulares, {contagem.Atendidos - particulares} de convênio";
    }

    private static string Quantos(int n, string um, string varios) => $"{n.ToString("N0", PtBr)} {(n == 1 ? um : varios)}";

    private static string Formatar(object? valor, TipoDaColuna tipo) => FormatoDoRelatorio.Celula(valor, tipo);

    internal static string NomeDoTipo(TipoDeAgendamento t) => t switch
    {
        TipoDeAgendamento.Retorno => "Retorno",
        TipoDeAgendamento.Exame => "Exame",
        TipoDeAgendamento.Sessao => "Sessão",
        _ => "Consulta",
    };

    internal static string NomeDaForma(FormaNoBalcao f) => f switch
    {
        FormaNoBalcao.Pix => "PIX",
        FormaNoBalcao.CartaoDeDebito => "Cartão de débito",
        FormaNoBalcao.CartaoDeCredito => "Cartão de crédito",
        _ => "Dinheiro",
    };

    internal static string NomeDaSituacao(SituacaoDaGuia s) => s switch
    {
        SituacaoDaGuia.Rascunho => "Rascunho",
        SituacaoDaGuia.Pronta => "Pronta para registrar",
        SituacaoDaGuia.Baixada => "Registrada, aguardando retorno",
        SituacaoDaGuia.Paga => "Paga",
        SituacaoDaGuia.Glosada => "Glosada",
        SituacaoDaGuia.EmRecurso => "Em recurso",
        SituacaoDaGuia.Perda => "Perda",
        _ => "Cancelada",
    };
}

/// <summary>
/// Atendidos, faltas, cancelados e espera de um conjunto de horários: uma conta só para o total, por profissional e por tipo.
/// Marcados = todos os horários do período (inclusive os cancelados). Taxa de faltas: <see cref="TaxaDeFaltas"/>. Espera média
/// em minutos inteiros (meio para longe do zero), só dos que têm chegada e início registrados; nula sem nenhum.
/// </summary>
public sealed record ContagemDaAgenda(int Marcados, int Atendidos, int Faltas, int Cancelados, decimal? TaxaDeFaltas, int? EsperaMedia)
{
    public static ContagemDaAgenda De(IEnumerable<(SituacaoDoAgendamento Situacao, int? Espera)> horarios)
    {
        var lista = horarios.ToList();
        var atendidos = lista.Count(h => RegraDosAtendimentos.Atendido(h.Situacao));
        var faltas = lista.Count(h => RegraDosAtendimentos.Falta(h.Situacao));
        var esperas = lista.Where(h => h.Espera is not null).Select(h => h.Espera!.Value).ToList();
        return new ContagemDaAgenda(lista.Count, atendidos, faltas, lista.Count(h => h.Situacao == SituacaoDoAgendamento.Cancelado),
            Financeiro.Particular.TaxaDeFaltas.De(atendidos, faltas),
            esperas.Count == 0 ? null : (int)Math.Round((decimal)esperas.Sum() / esperas.Count, 0, MidpointRounding.AwayFromZero));
    }
}
