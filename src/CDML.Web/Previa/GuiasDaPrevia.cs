using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Faturamento.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>
/// As guias da prévia, em memória, com as entidades do domínio de verdade (Guia, ConvenioDeFaturamento) e a conferência da
/// aplicação (Conferencia.Pendencias): as frases e as recusas são as mesmas do sistema. Tudo inventado (dados-f1.md), com as
/// datas contadas a partir de hoje.
/// </summary>
public sealed class BancoDasGuiasDaPrevia
{
    public sealed record ConvenioDaPrevia(ConvenioDeFaturamento Convenio, string Nome, IReadOnlyDictionary<string, (string Descricao, decimal Valor)> Tabela);

    public sealed record PacienteDaPrevia(Guid Id, string Nome);

    /// <summary>A carteirinha do paciente no cadastro (uma por convênio; a última informada vale).</summary>
    public sealed record CarteirinhaDaPrevia(Guid Id, Guid PacienteId, Guid ConvenioId, string Numero, DateOnly? Validade);

    public Dictionary<(Guid Paciente, Guid Convenio), CarteirinhaDaPrevia> Carteirinhas { get; } = [];

    /// <summary>Os profissionais do cadastro do faturamento (com conselho e CBO).</summary>
    public IReadOnlyList<(Guid Id, ProfissionalDaGuia Dados, string Especialidade)> Profissionais { get; } =
    [
        (Guid.NewGuid(), Patricia, "Clínica geral"),
        (Guid.NewGuid(), Juliana, "Dermatologia"),
        (Guid.NewGuid(), Renato, "Psicologia"),
    ];

    public static readonly ProfissionalDaGuia Patricia = new("Dra. Patrícia Gomes", "CRM", "0000001", "RJ", "225125");
    public static readonly ProfissionalDaGuia Juliana = new("Dra. Juliana Martins", "CRM", "0000002", "RJ", "225105");
    public static readonly ProfissionalDaGuia Renato = new("Dr. Renato Lima", "CRP", "0000003", "RJ", "251510");

    private static readonly Autor Secretaria = new(null, "Camila Rodrigues");
    private static readonly Autor Gestora = new(null, "Marina Albuquerque");

    public object Trava { get; } = new();
    public List<ConvenioDaPrevia> Convenios { get; } = [];
    public List<PacienteDaPrevia> Pacientes { get; } = [];
    public List<Guia> Guias { get; } = [];
    public Dictionary<Guid, DateOnly> Vencimentos { get; } = [];
    public Dictionary<Guid, List<EventoDoHistorico>> Historico { get; } = [];

    /// <summary>Quando cada glosa foi dada como perda (no motor, a data vem da trilha).</summary>
    public Dictionary<Guid, DateOnly> PerdasEm { get; } = [];

    /// <summary>O recurso de cada glosa que tem um (por guia), com as entidades do domínio de verdade.</summary>
    public Dictionary<Guid, RecursoDeGlosa> Recursos { get; } = [];

    public BancoDasGuiasDaPrevia(IRelogio relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        var hoje = relogio.Hoje;
        var agora = relogio.Agora;
        Hoje = hoje;
        var a = Convenio("Convênio Fictício A", "999981", 60, ["31601014", "20104219"], agora, new()
        {
            ["10101012"] = ("Consulta em consultório (no horário normal ou preestabelecido)", 120.00m),
            ["40101010"] = ("ECG convencional de até 12 derivações", 38.90m),
            ["40304361"] = ("Hemograma com contagem de plaquetas ou frações", 11.37m),
            ["40302040"] = ("Glicose - pesquisa e/ou dosagem", 4.65m),
            ["20104219"] = ("Sessão de psicoterapia individual", 71.80m),
            ["31601014"] = ("Acupuntura por sessão", 54.35m),
        });
        var b = Convenio("Convênio Fictício B", "999982", 30, ["31601014"], agora, new()
        {
            ["10101012"] = ("Consulta em consultório (no horário normal ou preestabelecido)", 105.60m),
            ["40101010"] = ("ECG convencional de até 12 derivações", 42.15m),
            ["40304361"] = ("Hemograma com contagem de plaquetas ou frações", 12.08m),
            ["40301630"] = ("Creatinina - pesquisa e/ou dosagem", 5.12m),
            ["31601014"] = ("Acupuntura por sessão", 58.90m),
        });
        var c = Convenio("Convênio Fictício C", "999983", 30, ["20104219"], agora, new()
        {
            ["10101012"] = ("Consulta em consultório (no horário normal ou preestabelecido)", 93.25m),
            ["40304361"] = ("Hemograma com contagem de plaquetas ou frações", 10.94m),
            ["40302040"] = ("Glicose - pesquisa e/ou dosagem", 4.21m),
            ["20104219"] = ("Sessão de psicoterapia individual", 66.40m),
        });
        var o = Convenio("Operadora Exemplo", "999984", 90, ["31601014"], agora, new()
        {
            ["10101012"] = ("Consulta em consultório (no horário normal ou preestabelecido)", 131.90m),
            ["40301630"] = ("Creatinina - pesquisa e/ou dosagem", 5.87m),
            ["31601014"] = ("Acupuntura por sessão", 61.25m),
        });

        var ana = Paciente("Ana Paula Ferreira");
        var jose = Paciente("José Roberto Alves");
        var lucas = Paciente("Lucas Henrique Barros");
        var carlos = Paciente("Carlos Eduardo Silva");
        var helena = Paciente("Helena Duarte Costa");
        var fernanda = Paciente("Fernanda Rocha Lima");
        var otavio = Paciente("Otávio Pereira Reis");
        var sonia = Paciente("Sônia Freitas Leal");
        var maria = Paciente("Maria José Santos");
        var ricardo = Paciente("Ricardo Nogueira Prado");
        var beatriz = Paciente("Beatriz Campos Moura");
        var validade = hoje.AddYears(1);

        void Nova(long numero, TipoDeGuia tipo, ConvenioDaPrevia cv, PacienteDaPrevia p, string carteirinha, DateOnly? validadeCart, ProfissionalDaGuia prof, int diasAtras,
            (string Codigo, int Qtd)[] itens, SituacaoDaGuia ate, string? senha = null, string? portal = null, int baixaDepois = 1, int? senhaValeAte = null)
        {
            var atendimento = hoje.AddDays(-diasAtras);
            var tipoDeAtendimento = tipo == TipoDeGuia.SpSadt ? itens.Any(i => i.Codigo is "31601014" or "20104219") ? TipoDeAtendimento.OutrasTerapias : TipoDeAtendimento.Exame : (TipoDeAtendimento?)null;
            var dados = new DadosDaGuia(tipo, cv.Convenio.Id, p.Id, p.Nome, carteirinha, validadeCart, atendimento, prof, senha, senha is null ? null : senhaValeAte is { } vale ? hoje.AddDays(vale) : atendimento.AddDays(29),
                itens.Select(i => (i.Codigo, (string?)null, i.Qtd)).ToList(), null, tipo == TipoDeGuia.Consulta ? TipoDeConsulta.Primeira : null, tipoDeAtendimento,
                senha is null ? null : atendimento.AddDays(-1));
            var g = Guia.Criar(numero, dados, Secretaria, agora.AddDays(-diasAtras));
            Carteirinhas[(p.Id, cv.Convenio.Id)] = new CarteirinhaDaPrevia(Guid.NewGuid(), p.Id, cv.Convenio.Id, carteirinha, validadeCart);
            Guias.Add(g);
            Evento(g, agora.AddDays(-diasAtras), $"Guia {numero} criada: {p.Nome}, atendimento em {atendimento:dd/MM/yyyy}");
            Precificar(g);
            if (ate == SituacaoDaGuia.Rascunho) return;
            g.MarcarPronta(Pendencias(g));
            Evento(g, agora.AddDays(-diasAtras), $"Guia {numero} conferida e pronta para registrar: {Formato(g.Valor)}");
            if (ate == SituacaoDaGuia.Pronta) return;
            var baixa = atendimento.AddDays(baixaDepois);
            g.Baixar(portal!, baixa, Secretaria);
            g.LigarAoTitulo(Guid.NewGuid());
            Vencimentos[g.Id] = baixa.AddDays(cv.Convenio.PrazoDePagamentoEmDias);
            Evento(g, agora.AddDays(-diasAtras + baixaDepois), $"Guia {numero} registrada no portal com o número {portal} em {baixa:dd/MM/yyyy}: {Formato(g.Valor)}");
            if (ate == SituacaoDaGuia.Baixada) return;
            g.RegistrarRetorno(g.ValorBaixado ?? g.Valor, null, baixa.AddDays(30));
            Evento(g, agora.AddDays(-diasAtras + baixaDepois + 30), $"Guia {numero} paga pela operadora: {Formato(g.Valor)}");
        }

        Nova(141, TipoDeGuia.Consulta, a, ana, "0981000012345678", validade, Patricia, 52, [("10101012", 1)], SituacaoDaGuia.Paga, portal: "4820117735");
        Nova(142, TipoDeGuia.SpSadt, b, carlos, "B20260004417", validade, Patricia, 50, [("40101010", 1), ("40304361", 1), ("40301630", 1)], SituacaoDaGuia.Paga, portal: "FB2609240071");
        Nova(146, TipoDeGuia.SpSadt, a, jose, "0981000012340021", validade, Juliana, 30, [("31601014", 4)], SituacaoDaGuia.Baixada, "A7731942", "4820131902", 2);
        Nova(147, TipoDeGuia.Consulta, o, maria, "00019840000123456", validade, Patricia, 24, [("10101012", 1)], SituacaoDaGuia.Baixada, portal: "202600018837");
        Nova(149, TipoDeGuia.SpSadt, c, fernanda, "7700012345601", validade, Renato, 17, [("20104219", 2)], SituacaoDaGuia.Baixada, "C-55120", "73019528-4", 2);
        Nova(150, TipoDeGuia.Consulta, b, helena, "B20260003902", validade, Patricia, 14, [("10101012", 1)], SituacaoDaGuia.Baixada, portal: "FB2610300112", baixaDepois: 4);
        Nova(152, TipoDeGuia.SpSadt, o, beatriz, "00019840000118870", validade, Juliana, 10, [("31601014", 2)], SituacaoDaGuia.Baixada, "EX0091377", "202600019410");
        Nova(153, TipoDeGuia.SpSadt, a, ana, "0981000012345678", validade, Patricia, 8, [("40101010", 1), ("40304361", 1), ("40302040", 1)], SituacaoDaGuia.Pronta);
        Nova(154, TipoDeGuia.Consulta, c, otavio, "7700012345719", validade, Patricia, 7, [("10101012", 1)], SituacaoDaGuia.Pronta);
        Nova(155, TipoDeGuia.SpSadt, b, carlos, "B20260004417", validade, Patricia, 4, [("40101010", 1), ("40301630", 1)], SituacaoDaGuia.Pronta);
        Nova(156, TipoDeGuia.SpSadt, b, helena, "B20260003902", validade, Juliana, 3, [("31601014", 3)], SituacaoDaGuia.Pronta, "B33018");
        Nova(157, TipoDeGuia.SpSadt, a, lucas, "0981000012339954", validade, Renato, 3, [("20104219", 1)], SituacaoDaGuia.Pronta, "A7740215", senhaValeAte: 4);
        Nova(158, TipoDeGuia.Consulta, a, jose, "0981000012340021", hoje.AddDays(-13), Patricia, 2, [("10101012", 1)], SituacaoDaGuia.Rascunho);
        Nova(159, TipoDeGuia.SpSadt, a, lucas, "0981000012339954", validade, Juliana, 2, [("31601014", 2)], SituacaoDaGuia.Rascunho);
        Nova(160, TipoDeGuia.SpSadt, o, ricardo, "00019840000124011", validade, Patricia, 1, [("40316491", 1), ("40301630", 1)], SituacaoDaGuia.Rascunho);
        Nova(161, TipoDeGuia.Consulta, c, sonia, "7700012345836", validade, Patricia, 0, [("10101012", 1)], SituacaoDaGuia.Rascunho);
        Nova(162, TipoDeGuia.SpSadt, c, fernanda, "7700012345601", validade, Patricia, 0, [("40304361", 1), ("40302040", 1)], SituacaoDaGuia.Rascunho);
        Nova(163, TipoDeGuia.Consulta, o, ricardo, "00019840000124011", validade, Patricia, 0, [("10101012", 1)], SituacaoDaGuia.Rascunho);

        // Glosas (Glosas e recursos): o convênio A e o B têm prazo de recurso cadastrado; o C e a Operadora Exemplo, não.
        a.Convenio.DefinirTiss(null, 30, null);
        b.Convenio.DefinirTiss(null, 30, null);
        void Glosa(long numero, TipoDeGuia tipo, ConvenioDaPrevia cv, PacienteDaPrevia p, string carteirinha, ProfissionalDaGuia prof, int diasAtras, (string Codigo, int Qtd)[] itens, string portal,
            decimal glosado, string motivo, int retornoHa, string? senha = null, string? motivoDaPerda = null, int perdaHa = 0)
        {
            Nova(numero, tipo, cv, p, carteirinha, validade, prof, diasAtras, itens, SituacaoDaGuia.Baixada, senha, portal);
            var g = Guias[^1];
            var pago = (g.ValorBaixado ?? g.Valor) - glosado;
            g.RegistrarRetorno(pago, motivo, hoje.AddDays(-retornoHa));
            Vencimentos.Remove(g.Id);
            Evento(g, agora.AddDays(-retornoHa), $"Guia {numero} glosada em {Formato(glosado)} (paga {Formato(pago)}); vai para recurso", motivo);
            if (motivoDaPerda is null) return;
            g.DarComoPerda(motivoDaPerda, Gestora);
            PerdasEm[g.Id] = hoje.AddDays(-perdaHa);
            Historico[g.Id].Add(new EventoDoHistorico(agora.AddDays(-perdaHa), Gestora.Nome, $"Glosa da guia {numero} dada como perda: {Formato(glosado)}", motivoDaPerda));
        }

        // Pacientes só das glosas: os outros ficam com as carteirinhas que já tinham (a nova guia preenche por elas).
        var paulo = Paciente("Paulo Sérgio Antunes");
        var marta = Paciente("Marta Coelho Dias");
        var bianca = Paciente("Bianca Furtado Reis");
        var vera = Paciente("Vera Lúcia Pacheco");
        var sergio = Paciente("Sérgio Braga Neto");
        Glosa(143, TipoDeGuia.Consulta, a, paulo, "0981000012341187", Patricia, 47, [("10101012", 1)], "4820120488", 120.00m, "Cobrança em duplicidade", retornoHa: 27);
        Glosa(144, TipoDeGuia.SpSadt, b, marta, "B20260004630", Patricia, 55, [("40101010", 1), ("40304361", 1)], "FB2609180934", 12.08m, "Falta o pedido médico", retornoHa: 32);
        Glosa(145, TipoDeGuia.SpSadt, a, bianca, "0981000012342290", Juliana, 40, [("31601014", 4)], "4820125517", 54.35m, "Sessão além da quantidade autorizada", retornoHa: 5, senha: "A7718830");
        Glosa(148, TipoDeGuia.SpSadt, c, vera, "7700012345902", Renato, 38, [("20104219", 2)], "73011406-9", 66.40m, "Valor diferente da tabela", retornoHa: 10, senha: "C-54077");
        Glosa(151, TipoDeGuia.Consulta, o, sergio, "00019840000120075", Patricia, 70, [("10101012", 1)], "202600017261", 131.90m, "Guia fora do prazo de envio", retornoHa: 41,
            motivoDaPerda: "O prazo de envio da operadora já tinha passado: sem recurso possível", perdaHa: 12);

        // Recursos em cada passo: 148 em preparo (convênio sem prazo), 145 enviado (aguarda o convênio), 139 respondido em parte (o resto segue em
        // recurso até a gestora decidir), 140 acatado (a guia ficou paga).
        void Recurso(long numero, string justificativa, int preparadoHa, string? protocolo = null, int enviadoHa = 0, ResultadoDoRecurso? resultado = null, decimal? recuperado = null, int respondidoHa = 0)
        {
            var g = Guias.Single(x => x.Numero == numero);
            var r = RecursoDeGlosa.Preparar(g, justificativa, Secretaria, agora.AddDays(-preparadoHa));
            Recursos[g.Id] = r;
            Evento(g, agora.AddDays(-preparadoHa), $"Recurso da glosa da guia {numero} preparado: {Formato(r.ValorRecorrido)} em disputa", justificativa);
            if (protocolo is null) return;
            r.RegistrarEnvio(hoje.AddDays(-enviadoHa), protocolo, g.RetornoEm, hoje, Secretaria, agora.AddDays(-enviadoHa));
            Evento(g, agora.AddDays(-enviadoHa), $"Recurso da guia {numero} registrado como enviado ao convênio em {hoje.AddDays(-enviadoHa):dd/MM/yyyy}, protocolo {protocolo}");
            if (resultado is not { } res) return;
            r.RegistrarResposta(g, hoje.AddDays(-respondidoHa), res, recuperado, hoje, Secretaria, agora.AddDays(-respondidoHa));
            Evento(g, agora.AddDays(-respondidoHa), $"Recurso da guia {numero} {RecursoDeGlosa.EmTexto(res)}: {Formato(r.ValorRecuperado ?? 0m)} recuperados");
        }

        var rogerio = Paciente("Rogério Tavares Lins");
        var claudia = Paciente("Cláudia Menezes Prado");
        Glosa(139, TipoDeGuia.SpSadt, b, rogerio, "B20260005108", Juliana, 230, [("40101010", 1), ("40304361", 1)], "FB2609050217", 42.15m, "Procedimento sem cobertura contratual", retornoHa: 200);
        Glosa(140, TipoDeGuia.Consulta, a, claudia, "0981000012343316", Patricia, 225, [("10101012", 1)], "4820119906", 36.00m, "Valor diferente da tabela", retornoHa: 196);
        Recurso(145, "As quatro sessões estão na senha A7718830, autorizada para quatro sessões no mês do atendimento. Segue a autorização em anexo no portal.", 4, "4820-R-02077", 3);
        Recurso(148, "O valor cobrado é o da tabela vigente no dia do atendimento (R$ 66,40 por sessão), conforme o contrato com o convênio.", 2);
        Recurso(139, "O ECG foi pedido pela médica assistente e consta do rol de cobertura obrigatória.", 198, "FB-REC-77120", 190, ResultadoDoRecurso.AcatadoEmParte, 21.08m, 6);
        Recurso(140, "A consulta foi cobrada pelo valor da tabela vigente no contrato, sem acréscimo.", 194, "4820-R-01944", 185, ResultadoDoRecurso.Acatado, null, 3);
    }

    /// <summary>A fila de autorizações, pela mesma regra do motor (FilaDeAutorizacoes). Chamar com a trava.</summary>
    public FilaDasAutorizacoes Autorizacoes() =>
        FilaDeAutorizacoes.Montar(Guias.Select(g => { Precificar(g); return FilaDeAutorizacoes.Linha(g, ConvenioDe(g.ConvenioId).Convenio, ConvenioDe(g.ConvenioId).Nome, Hoje); }).OfType<LinhaDeAutorizacao>());

    /// <summary>Glosas e recursos, pela mesma regra do motor (FilaDeGlosas). Chamar com a trava.</summary>
    public FilaDeGlosasERecursos Glosas() =>
        FilaDeGlosas.Montar(Guias.Select(g => FilaDeGlosas.Linha(g, ConvenioDe(g.ConvenioId).Convenio, ConvenioDe(g.ConvenioId).Nome, Hoje, PerdasEm.TryGetValue(g.Id, out var em) ? em : null,
                Recursos.GetValueOrDefault(g.Id)))
            .OfType<LinhaDeGlosa>(), Hoje);

    public DateOnly Hoje { get; }

    public ConvenioDaPrevia ConvenioDe(Guid convenioId) => Convenios.First(c => c.Convenio.Id == convenioId);

    public void Precificar(Guia g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var tabela = ConvenioDe(g.ConvenioId).Tabela;
        g.AplicarPrecos(codigo => tabela.TryGetValue(codigo, out var p) ? (p.Valor, p.Descricao, TabelasTiss.TabelaDeProcedimentos) : null);
    }

    public IReadOnlyList<string> Pendencias(Guia g)
    {
        ArgumentNullException.ThrowIfNull(g);
        Precificar(g);
        return Conferencia.Pendencias(g, ConvenioDe(g.ConvenioId).Convenio, Hoje);
    }

    /// <summary>O aviso de possível repetição, como o motor: outra guia não cancelada, mesmo paciente, convênio, data e algum procedimento.</summary>
    public IReadOnlyList<AvisoDaGuia> Avisos(Guia g)
    {
        ArgumentNullException.ThrowIfNull(g);
        var codigos = g.Itens.Select(i => i.CodigoTuss).ToHashSet();
        IEnumerable<AvisoDaGuia> preco = g.AvisoDePreco is { } aviso ? [new AvisoDaGuia(CodigosDeAviso.PrecoAlterado, aviso)] : [];
        return preco.Concat(Guias.Where(o => o.Id != g.Id && o.Situacao != SituacaoDaGuia.Cancelada && o.PacienteId == g.PacienteId && o.ConvenioId == g.ConvenioId
                && o.DataDoAtendimento == g.DataDoAtendimento && o.Itens.Any(i => codigos.Contains(i.CodigoTuss))).OrderBy(o => o.Numero)
            .Select(o => new AvisoDaGuia(CodigosDeAviso.PossivelRepeticao, $"possível guia repetida: a guia {o.Numero} tem o mesmo paciente, convênio, procedimento e data", o.Id))).ToList();
    }

    public void Evento(Guia g, DateTimeOffset quando, string frase, string? motivo = null)
    {
        ArgumentNullException.ThrowIfNull(g);
        if (!Historico.TryGetValue(g.Id, out var lista)) Historico[g.Id] = lista = [];
        lista.Add(new EventoDoHistorico(quando, Secretaria.Nome, frase, motivo));
    }

    public static string Formato(decimal valor) => Design.Formato.Dinheiro(valor);

    private ConvenioDaPrevia Convenio(string nome, string ans, int prazoDeEnvio, string[] exigem, DateTimeOffset agora, Dictionary<string, (string, decimal)> tabela)
    {
        var c = ConvenioDeFaturamento.Criar(Guid.NewGuid(), ans, prazoDeEnvio, 30, ExigenciaDeAutorizacao.SoNosProcedimentos, exigem, Guid.NewGuid(), agora);
        var cv = new ConvenioDaPrevia(c, nome, tabela);
        Convenios.Add(cv);
        return cv;
    }

    private PacienteDaPrevia Paciente(string nome)
    {
        var p = new PacienteDaPrevia(Guid.NewGuid(), nome);
        Pacientes.Add(p);
        return p;
    }
}

/// <summary>O contrato das guias sobre o banco da prévia. Recusas e frases como as do motor.</summary>
public sealed class GuiasDaPrevia(BancoDasGuiasDaPrevia b, IRelogio relogio) : IGuiasNaTela
{
    public Task<IReadOnlyList<TotalPorSituacaoDaGuia>> TotaisAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            var base_ = Filtrar(filtro with { Situacao = null }).ToList();
            IReadOnlyList<TotalPorSituacaoDaGuia> totais = Enum.GetValues<SituacaoDaGuia>()
                .Select(s => new TotalPorSituacaoDaGuia(s, Conferencia.Rotulo(s), base_.Count(g => g.Situacao == s), base_.Where(g => g.Situacao == s).Sum(ValorDa))).ToList();
            return Task.FromResult(totais);
        }
    }

    public Task<int> RascunhosComPendenciaAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        lock (b.Trava)
        {
            return Task.FromResult(Filtrar(filtro with { Situacao = SituacaoDaGuia.Rascunho, SoComPendencia = true }).Count());
        }
    }

    public async Task<ListaDeGuiasNaTela> ListarAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        await Task.Delay(20, ct);
        lock (b.Trava)
        {
            var todas = Filtrar(filtro).OrderBy(g => g.DataDoAtendimento).ThenBy(g => g.Numero).ToList();
            var tamanho = Math.Max(1, filtro.TamanhoDaPagina);
            var pagina = Math.Max(1, filtro.Pagina);
            var itens = todas.Skip((pagina - 1) * tamanho).Take(tamanho)
                .Select(g => GuiasSobreOMotor.Montar(Linha(g), g.Situacao == SituacaoDaGuia.Rascunho ? b.Pendencias(g) : [], b.Vencimentos.TryGetValue(g.Id, out var v) && g.Situacao == SituacaoDaGuia.Baixada ? v : null, relogio.Hoje))
                .ToList();
            return new ListaDeGuiasNaTela(itens, todas.Count, pagina, tamanho, todas.Sum(ValorDa), b.Guias.Count);
        }
    }

    public Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            var g = b.Guias.FirstOrDefault(x => x.Id == guiaId);
            return Task.FromResult(g is null ? null : Detalhe(g));
        }
    }

    public Task<IReadOnlyList<ItemDeConvenio>> ConveniosAsync(CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            IReadOnlyList<ItemDeConvenio> r = b.Convenios.Where(c => c.Convenio.EhOperadoraAns).Select(c => new ItemDeConvenio(c.Convenio.Id, c.Convenio.ContraparteId, c.Nome, c.Convenio.RegistroAns, c.Convenio.VersaoTiss,
                c.Convenio.PrazoDeRecursoEmDias, c.Convenio.CodigoDaClinicaNaOperadora, c.Convenio.Situacao, c.Convenio.EncerradoEm, c.Convenio.PrazoDeEnvioEmDias,
                c.Convenio.PrazoDePagamentoEmDias, c.Convenio.ExigeAutorizacao, c.Convenio.ProcedimentosQueExigemAutorizacao.ToList(), c.Convenio.CategoriaDeReceitaId, "Receita de convênios",
                c.Tabela.Count, b.Guias.Count(g => g.ConvenioId == c.Convenio.Id && g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))).ToList();
            return Task.FromResult(r);
        }
    }

    public Task<IReadOnlyList<string?>> ConferirNumerosAsync(IReadOnlyList<NumeroAConferir> numeros, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(numeros);
        lock (b.Trava)
        {
            var dicas = new string?[numeros.Count];
            Guid ConvenioDa(Guid id) => b.Guias.FirstOrDefault(g => g.Id == id)?.ConvenioId ?? Guid.Empty;
            for (var i = 0; i < numeros.Count; i++)
            {
                var n = (numeros[i].Numero ?? string.Empty).Trim();
                var cv = ConvenioDa(numeros[i].GuiaId);
                // As frases do motor (ServicoDeGuias.ConferirNumeroDoPortalAsync); a repetição no lote, como a ligação.
                var numero = b.Guias.FirstOrDefault(g => g.Id == numeros[i].GuiaId)?.Numero;
                if (n.Length == 0) { dicas[i] = $"Informe o número que o portal da operadora gerou para a guia {numero}."; continue; }
                if (n.Length > 20) { dicas[i] = "O número do portal passa de 20 caracteres (limite do TISS): confira."; continue; }
                var antes = Enumerable.Range(0, i).FirstOrDefault(j => (numeros[j].Numero ?? string.Empty).Trim() == n && ConvenioDa(numeros[j].GuiaId) == cv, -1);
                if (antes >= 0) { dicas[i] = $"Repetido na linha {antes + 1}"; continue; }
                var outra = b.Guias.FirstOrDefault(g => g.Id != numeros[i].GuiaId && g.ConvenioId == cv && g.NumeroNoPortal == n);
                if (outra is not null) dicas[i] = $"Este número do portal já está na guia {outra.Numero} do mesmo convênio: confira o número.";
            }

            return Task.FromResult<IReadOnlyList<string?>>(dicas);
        }
    }

    public async Task<ResultadoDaAcao> BaixarAsync(DateOnly data, IReadOnlyList<NumeroAConferir> guias, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(guias);
        await Task.Delay(20, ct);
        var dicas = await ConferirNumerosAsync(guias, ct);
        lock (b.Trava)
        {
            if (guias.Count == 0) return ResultadoDaAcao.Recusado("Falha ao registrar. Nenhuma guia foi registrada. Escolha ao menos uma guia para registrar.");
            if (dicas.FirstOrDefault(d => d is not null) is { } dica)
            {
                var frase = dica.StartsWith("Repetido", StringComparison.Ordinal) ? "O número do portal aparece em duas guias do mesmo convênio no lote." : dica;
                return ResultadoDaAcao.Recusado($"Falha ao registrar. Nenhuma guia foi registrada. {frase}");
            }

            var lote = guias.Select(x => b.Guias.First(g => g.Id == x.GuiaId)).ToList();
            if (lote.FirstOrDefault(g => g.Situacao != SituacaoDaGuia.Pronta) is { } fora)
                return ResultadoDaAcao.Recusado($"Falha ao registrar. Nenhuma guia foi registrada. A guia {fora.Numero} não está pronta para registrar.");
            for (var i = 0; i < lote.Count; i++)
            {
                var g = lote[i];
                g.Baixar(guias[i].Numero.Trim(), data, new Autor(null, "Camila Rodrigues"));
                g.LigarAoTitulo(Guid.NewGuid());
                b.Vencimentos[g.Id] = data.AddDays(b.ConvenioDe(g.ConvenioId).Convenio.PrazoDePagamentoEmDias);
                b.Evento(g, relogio.Agora, $"Guia {g.Numero} registrada no portal com o número {g.NumeroNoPortal} em {data:dd/MM/yyyy}: {BancoDasGuiasDaPrevia.Formato(g.Valor)}");
            }

            var resumo = new ResumoDaBaixa(lote.Count, lote.Sum(g => g.ValorBaixado ?? g.Valor), []);
            return ResultadoDaAcao.Feito(GuiasSobreOMotor.MensagemDaBaixa(resumo, lote.Select(Detalhe).ToList()), valor: resumo.Valor);
        }
    }

    public Task<ResultadoDaAcao> CorrigirNumeroAsync(Guid guiaId, string novoNumero, string motivo, CancellationToken ct = default) => Fazer(guiaId, g =>
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Motivo"] = "Diga por que o número muda." });
        var antigo = g.CorrigirNumeroDoPortal(novoNumero.Trim());
        b.Evento(g, relogio.Agora, $"Número do portal da guia {g.Numero}: de {antigo} para {g.NumeroNoPortal}", motivo.Trim());
        return ResultadoDaAcao.Feito("Número do portal corrigido.");
    });

    public Task<ResultadoDaAcao> MarcarProntaAsync(Guid guiaId, CancellationToken ct = default) => Fazer(guiaId, g =>
    {
        var pendencias = b.Pendencias(g);
        g.MarcarPronta(pendencias);   // com pendência, o domínio recusa com "Falta resolver: …" (o mesmo texto do motor)
        b.Evento(g, relogio.Agora, $"Guia {g.Numero} conferida e pronta para registrar: {BancoDasGuiasDaPrevia.Formato(g.Valor)}");
        return ResultadoDaAcao.Feito("Guia pronta para registrar.", g.Id);
    });

    public Task<ResultadoDaAcao> RegistrarPagamentoAsync(Guid guiaId, decimal valorPago, DateOnly data, string? motivoDaGlosa = null, CancellationToken ct = default) => Fazer(guiaId, g =>
    {
        // A recusa e o destino são do domínio (Guia.RegistrarRetorno): valor menor sem motivo é recusado; com motivo, vai para recurso.
        try { g.RegistrarRetorno(valorPago, string.IsNullOrWhiteSpace(motivoDaGlosa) ? null : motivoDaGlosa.Trim(), data); }
        catch (RegraVioladaException e) when (e.Campo is "motivoDaGlosa" or "valorPago")
        {
            return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [e.Campo == "valorPago" ? "Valor" : "MotivoDaGlosa"] = e.Message });
        }

        b.Vencimentos.Remove(g.Id);
        var glosada = g.Situacao == SituacaoDaGuia.EmRecurso;
        b.Evento(g, relogio.Agora, glosada
            ? $"Guia {g.Numero} glosada em {BancoDasGuiasDaPrevia.Formato(g.ValorGlosado ?? 0m)} (paga {BancoDasGuiasDaPrevia.Formato(valorPago)}); vai para recurso"
            : $"Guia {g.Numero} paga pela operadora: {BancoDasGuiasDaPrevia.Formato(valorPago)}", glosada ? g.MotivoDaGlosa : null);
        return ResultadoDaAcao.Feito(GuiasSobreOMotor.MensagemDoRetorno(glosada ? g.ValorGlosado : null));
    });

    public Task<IReadOnlyList<OpcaoDeLista>> PacientesAsync(string? busca, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            IReadOnlyList<OpcaoDeLista> r = b.Pacientes.Where(p => string.IsNullOrWhiteSpace(busca) || p.Nome.Contains(busca.Trim(), StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Nome, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true)).Select(p => new OpcaoDeLista(p.Id, p.Nome)).ToList();
            return Task.FromResult(r);
        }
    }

    /// <summary>Como o motor: o convênio pedido ou o único com carteirinha; a carteirinha dele; o profissional escolhido.</summary>
    public Task<PreenchimentoDaGuia?> PreencherAsync(Guid pacienteId, Guid? convenioId, Guid? profissionalId, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            var paciente = b.Pacientes.FirstOrDefault(p => p.Id == pacienteId);
            if (paciente is null) return Task.FromResult<PreenchimentoDaGuia?>(null);
            var carteirinhas = b.Carteirinhas.Values.Where(c => c.PacienteId == pacienteId)
                .Select(c => new ItemDeCarteirinha(c.Id, c.PacienteId, c.ConvenioId, b.ConvenioDe(c.ConvenioId).Nome, c.Numero, c.Validade, c.Validade < relogio.Hoje, true)).ToList();
            var convenios = carteirinhas.Select(c => c.ConvenioId).Distinct().ToList();
            var convenio = convenioId ?? (convenios.Count == 1 ? convenios[0] : null);
            var carteirinha = convenio is { } cv ? carteirinhas.FirstOrDefault(c => c.ConvenioId == cv) : null;
            var profissional = profissionalId is { } pid ? b.Profissionais.Where(p => p.Id == pid).Select(p => p.Dados with { ContraparteId = null }).FirstOrDefault() : null;
            return Task.FromResult<PreenchimentoDaGuia?>(new PreenchimentoDaGuia(pacienteId, paciente.Nome, convenio, carteirinha?.Numero, carteirinha?.Validade, carteirinhas, profissional));
        }
    }

    public Task<IReadOnlyList<ItemDeProfissional>> ProfissionaisAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ItemDeProfissional>>(b.Profissionais
            .Select(p => new ItemDeProfissional(p.Id, p.Dados.Nome, p.Dados.Conselho, p.Dados.NumeroNoConselho, p.Dados.UfDoConselho, p.Dados.Cbo, p.Especialidade, null, true)).ToList());

    public Task<IReadOnlyList<ProcedimentoDoConvenio>> ProcedimentosAsync(Guid convenioId, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            IReadOnlyList<ProcedimentoDoConvenio> r = b.ConvenioDe(convenioId).Tabela.Select(t => new ProcedimentoDoConvenio(t.Key, t.Value.Descricao, t.Value.Valor)).OrderBy(p => p.CodigoTuss, StringComparer.Ordinal).ToList();
            return Task.FromResult(r);
        }
    }

    public Task<ResultadoDaAcao> CriarAsync(DadosDaGuia dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        lock (b.Trava)
        {
            try
            {
                var g = Guia.Criar(b.Guias.Max(x => x.Numero) + 1, dados, new Autor(null, "Camila Rodrigues"), relogio.Agora);
                b.Guias.Add(g);
                b.Precificar(g);
                b.Evento(g, relogio.Agora, $"Guia {g.Numero} criada: {g.PacienteNome}, atendimento em {g.DataDoAtendimento:dd/MM/yyyy}");
                return Task.FromResult(ResultadoDaAcao.Feito("Rascunho criado.", g.Id));
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(ResultadoDaAcao.Recusado(e.Message));
            }
        }
    }

    public Task<ResultadoDaAcao> EditarAsync(Guid guiaId, DadosDaGuia dados, CancellationToken ct = default) => Fazer(guiaId, g =>
    {
        g.Editar(dados);
        b.Precificar(g);
        return ResultadoDaAcao.Feito("Rascunho salvo.");
    });

    public Task<ConferenciaDaGuia?> ConferirAsync(Guid guiaId, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            var g = b.Guias.FirstOrDefault(x => x.Id == guiaId);
            if (g is null) return Task.FromResult<ConferenciaDaGuia?>(null);
            var p = b.Pendencias(g);
            // A mesma conferência estruturada do núcleo (Conferencia.Detalhadas) e o aviso de possível repetição.
            var detalhes = Conferencia.Detalhadas(g, b.ConvenioDe(g.ConvenioId).Convenio, b.Hoje);
            return Task.FromResult<ConferenciaDaGuia?>(new ConferenciaDaGuia(g.Id, g.Valor, p, detalhes, b.Avisos(g)));
        }
    }

    public Task<ResultadoDaAcao> CancelarAsync(Guid guiaId, string motivo, CancellationToken ct = default) => Fazer(guiaId, g =>
    {
        g.Cancelar(motivo);
        b.Evento(g, relogio.Agora, $"Guia {g.Numero} cancelada", motivo);
        return ResultadoDaAcao.Feito("Guia cancelada.");
    });

    // ───── Peças ─────

    private Task<ResultadoDaAcao> Fazer(Guid guiaId, Func<Guia, ResultadoDaAcao> acao)
    {
        lock (b.Trava)
        {
            var g = b.Guias.FirstOrDefault(x => x.Id == guiaId);
            if (g is null) return Task.FromResult(ResultadoDaAcao.Recusado("Guia não encontrada."));
            try
            {
                return Task.FromResult(acao(g));
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(ResultadoDaAcao.Recusado(e.Message));
            }
        }
    }

    private static decimal ValorDa(Guia g) => g.ValorBaixado ?? g.Valor;

    private IEnumerable<Guia> Filtrar(FiltroDeGuias f)
    {
        var hoje = relogio.Hoje;
        IEnumerable<Guia> q = b.Guias;
        if (f.Situacao is { } s) q = q.Where(g => g.Situacao == s);
        if (f.ConvenioId is { } c) q = q.Where(g => g.ConvenioId == c);
        if (f.Tipo is { } t) q = q.Where(g => g.Tipo == t);
        if (f.SoComPendencia) q = q.Where(g => g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta && b.Pendencias(g).Count > 0);
        if (f.Competencia is { } m) q = q.Where(g => g.Competencia == new DateOnly(m.Year, m.Month, 1));
        if (f.AtendimentoDe is { } de) q = q.Where(g => g.DataDoAtendimento >= de);
        if (f.AtendimentoAte is { } ate) q = q.Where(g => g.DataDoAtendimento <= ate);
        if (f.SoComPrazoDeEnvioVencido)
            q = q.Where(g => g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta && g.DataDoAtendimento.AddDays(b.ConvenioDe(g.ConvenioId).Convenio.PrazoDeEnvioEmDias) < hoje);
        if (!string.IsNullOrWhiteSpace(f.Busca))
        {
            var termo = f.Busca.Trim();
            q = q.Where(g => g.PacienteNome.Contains(termo, StringComparison.OrdinalIgnoreCase) || g.Numero.ToString(System.Globalization.CultureInfo.InvariantCulture) == termo
                || (g.NumeroNoPortal?.Contains(termo, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return q;
    }

    private LinhaDaGuia Linha(Guia g)
    {
        var cv = b.ConvenioDe(g.ConvenioId);
        var prazo = g.DataDoAtendimento.AddDays(cv.Convenio.PrazoDeEnvioEmDias);
        var antes = g.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta;
        return new LinhaDaGuia(g.Id, g.Numero, g.Tipo, g.ConvenioId, cv.Nome, g.PacienteNome, g.DataDoAtendimento, g.Competencia, ValorDa(g), g.Situacao, Conferencia.Rotulo(g.Situacao),
            g.NumeroNoPortal, g.BaixadaEm, prazo, antes ? relogio.Hoje.DayNumber - g.DataDoAtendimento.DayNumber : null, antes && prazo < relogio.Hoje,
            antes ? b.Pendencias(g).Count : 0);
    }

    private DetalheDaGuia Detalhe(Guia g)
    {
        var cv = b.ConvenioDe(g.ConvenioId);
        return new DetalheDaGuia(g.Id, g.Numero, g.Tipo, g.ConvenioId, cv.Nome, g.PacienteId, g.PacienteNome, g.Carteirinha, g.ValidadeDaCarteirinha, g.DataDoAtendimento, g.Competencia,
            g.Profissional, g.SenhaDaAutorizacao, g.DataDaAutorizacao, g.ValidadeDaSenha, g.TipoDeConsulta, g.TipoDeAtendimento, g.AtendimentoRecemNato, g.IndicacaoDeAcidente,
            g.RegimeDeAtendimento, g.CaraterDoAtendimento, g.IndicacaoClinica, g.Observacao,
            g.Itens.Select(i => new ItemNaGuia(i.CodigoTuss, i.CodigoTabela, i.Descricao, i.Quantidade, i.ValorUnitario, i.Valor)).ToList(), ValorDa(g), g.Situacao, Conferencia.Rotulo(g.Situacao),
            g.NumeroNoPortal, g.BaixadaEm, g.BaixadaPorNome, g.TituloId, g.ValorPago, g.ValorGlosado, g.MotivoDaGlosa, g.MotivoDaPerda,
            g.Situacao is SituacaoDaGuia.Rascunho ? b.Pendencias(g) : [], b.Historico.GetValueOrDefault(g.Id) ?? [], g.CriadaPorNome, g.CriadaEm,
            g.Situacao is SituacaoDaGuia.Rascunho ? Conferencia.Detalhadas(g, b.ConvenioDe(g.ConvenioId).Convenio, b.Hoje) : [], b.Avisos(g));
    }

    /// <summary>O vencimento do recebível da guia baixada (a prévia não tem o título; guarda só a data).</summary>
    public DateOnly? VencimentoDe(Guid guiaId) => b.Vencimentos.TryGetValue(guiaId, out var v) ? v : null;
}

/// <summary>A fila de autorizações sobre o banco da prévia: a mesma regra do motor (FilaDeAutorizacoes, Conferencia, Guia.InformarAutorizacao).</summary>
public sealed class AutorizacoesDaPrevia(BancoDasGuiasDaPrevia b, IRelogio relogio) : IAutorizacoesNaTela
{
    public async Task<FilaDasAutorizacoes> ListarAsync(CancellationToken ct = default)
    {
        await Task.Delay(20, ct);
        lock (b.Trava) return b.Autorizacoes();
    }

    public Task<ResultadoDaAcao> InformarAsync(Guid guiaId, DadosDaAutorizacao dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        lock (b.Trava)
        {
            var g = b.Guias.FirstOrDefault(x => x.Id == guiaId);
            if (g is null) return Task.FromResult(ResultadoDaAcao.Recusado("Guia não encontrada."));
            ResultadoDaAcao Recusa(string frase, string? campo) =>
                campo is not null && AutorizacoesSobreOMotor.CamposDaAutorizacao.TryGetValue(campo, out var naTela)
                    ? ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [naTela] = frase })
                    : ResultadoDaAcao.Recusado(frase);

            if (dados.Data > relogio.Hoje) return Task.FromResult(Recusa("A data da autorização não pode ser futura.", "dataDaAutorizacao"));
            try { g.InformarAutorizacao(dados.Senha, dados.Data, dados.Validade); }
            catch (RegraVioladaException e) { return Task.FromResult(Recusa(e.Message, e.Campo)); }

            b.Evento(g, relogio.Agora, $"Autorização da guia {g.Numero} informada: de {g.DataDaAutorizacao:dd/MM/yyyy}, {(g.ValidadeDaSenha is { } v ? $"válida até {v:dd/MM/yyyy}" : "sem validade informada")}");
            return Task.FromResult(ResultadoDaAcao.Feito("Autorização informada."));
        }
    }
}

/// <summary>Glosas e recursos sobre o banco da prévia: a mesma regra do motor (FilaDeGlosas, Guia.DarComoPerda).</summary>
public sealed class GlosasDaPrevia(BancoDasGuiasDaPrevia b, IRelogio relogio) : IGlosasNaTela
{
    public async Task<FilaDeGlosasERecursos> ListarAsync(CancellationToken ct = default)
    {
        await Task.Delay(20, ct);
        lock (b.Trava) return b.Glosas();
    }

    public Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default) => new GuiasDaPrevia(b, relogio).DetalheAsync(guiaId, ct);

    public Task<ResultadoDaAcao> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default)
    {
        lock (b.Trava)
        {
            var g = b.Guias.FirstOrDefault(x => x.Id == guiaId);
            if (g is null) return Task.FromResult(ResultadoDaAcao.Recusado("Guia não encontrada."));
            try
            {
                RecursoDeGlosa.ConferirPerda(b.Recursos.GetValueOrDefault(g.Id));
                g.DarComoPerda(motivo, Usuaria);
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(Recusa(e));
            }

            b.PerdasEm[g.Id] = relogio.Hoje;
            b.Evento(g, relogio.Agora, $"Glosa da guia {g.Numero} dada como perda: {BancoDasGuiasDaPrevia.Formato(g.GlosaEmAberto)}", motivo.Trim());
            return Task.FromResult(ResultadoDaAcao.Feito("Glosa dada como perda."));
        }
    }

    public Task<ResultadoDaAcao> PrepararRecursoAsync(Guid guiaId, string? justificativa, CancellationToken ct = default) => Fazer(guiaId, g =>
    {
        if (b.Recursos.TryGetValue(g.Id, out var r))
        {
            r.ReescreverJustificativa(justificativa ?? string.Empty, Usuaria, relogio.Agora);
            b.Evento(g, relogio.Agora, $"Justificativa do recurso da guia {g.Numero} reescrita", r.Justificativa);
        }
        else
        {
            r = RecursoDeGlosa.Preparar(g, justificativa ?? string.Empty, Usuaria, relogio.Agora);
            b.Recursos[g.Id] = r;
            b.Evento(g, relogio.Agora, $"Recurso da glosa da guia {g.Numero} preparado: {BancoDasGuiasDaPrevia.Formato(r.ValorRecorrido)} em disputa", r.Justificativa);
        }

        return "Recurso preparado.";
    });

    public Task<ResultadoDaAcao> RegistrarEnvioAsync(Guid guiaId, DateOnly? data, string? protocolo, CancellationToken ct = default) =>
        data is null
            ? Task.FromResult(Traducao.Faltando((true, "Data", "Informe o dia em que o recurso foi feito no portal do convênio."))!)
            : Fazer(guiaId, g =>
            {
                var r = b.Recursos.GetValueOrDefault(g.Id) ?? throw new RegraVioladaException("Prepare o recurso (a justificativa) antes de registrar o envio.", "etapa");
                r.RegistrarEnvio(data.Value, protocolo ?? string.Empty, g.RetornoEm, relogio.Hoje, Usuaria, relogio.Agora);
                b.Evento(g, relogio.Agora, $"Recurso da guia {g.Numero} registrado como enviado ao convênio em {data:dd/MM/yyyy}, protocolo {r.Protocolo}");
                return "Envio do recurso registrado.";
            });

    public Task<ResultadoDaAcao> RegistrarRespostaAsync(Guid guiaId, DateOnly? data, ResultadoDoRecurso? resultado, decimal? valor, CancellationToken ct = default) =>
        Traducao.Faltando((data is null, "Data", "Informe o dia da resposta do convênio."), (resultado is null, "Resultado", "Escolha a resposta do convênio.")) is { } falta
            ? Task.FromResult(falta)
            : Fazer(guiaId, g =>
            {
                var r = b.Recursos.GetValueOrDefault(g.Id) ?? throw new RegraVioladaException("Esta guia não tem recurso preparado.", "etapa");
                r.RegistrarResposta(g, data!.Value, resultado!.Value, valor, relogio.Hoje, Usuaria, relogio.Agora);
                b.Evento(g, relogio.Agora, $"Recurso da guia {g.Numero} {RecursoDeGlosa.EmTexto(resultado.Value)}: {BancoDasGuiasDaPrevia.Formato(r.ValorRecuperado ?? 0m)} recuperados");
                return "Resposta do recurso registrada.";
            });

    private static readonly Autor Usuaria = new(null, BancoDaPrevia.Usuaria);

    private Task<ResultadoDaAcao> Fazer(Guid guiaId, Func<Guia, string> acao)
    {
        lock (b.Trava)
        {
            var g = b.Guias.FirstOrDefault(x => x.Id == guiaId);
            if (g is null) return Task.FromResult(ResultadoDaAcao.Recusado("Guia não encontrada."));
            try
            {
                return Task.FromResult(ResultadoDaAcao.Feito(acao(g)));
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(Recusa(e));
            }
        }
    }

    /// <summary>A recusa do domínio como a ligação do motor a traduz (o mesmo mapa de campos).</summary>
    private static ResultadoDaAcao Recusa(RegraVioladaException e) =>
        GlosasSobreOMotor.DoRecurso(CDML.Aplicacao.Financeiro.Resultado.Falha(e.Message, e.Campo), string.Empty);
}
