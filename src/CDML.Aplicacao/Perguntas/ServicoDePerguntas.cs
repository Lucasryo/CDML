using System.Globalization;
using CDML.Dominio.Acesso;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Perguntas;

/// <summary>
/// v111 "Pergunte ao CDML": responde à frase que o <see cref="InterpretadorDePerguntas"/> entendeu, com os mesmos dados e as mesmas
/// regras das telas (o recebido é o das Entradas e saídas; o que falta receber, o de Contas a receber; os livres, os do Agendar).
/// Só leitura. Cada intenção confere a permissão do dado antes de ler: sem ela, a resposta é nula (o Ctrl K nem sugere). Nenhum
/// dado clínico: prontuário, evolução e documento emitido não entram.
/// </summary>
public sealed class ServicoDePerguntas(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IConsultasDaAgenda agenda, IServicoDePacientes pacientes,
    IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDePerguntas
{
    private const int LinhasNoCartao = 6;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] PeriodosPassados = ["hoje", "ontem", "semana", "mes"];
    private static readonly string[] PeriodosFuturos = ["hoje", "amanha", "depois-de-amanha"];
    private static readonly string[] PeriodosAVencer = ["semana", "mes", "mes-que-vem"];

    private bool VeORecebido => Usuario.Pode(PermissoesDoFinanceiro.Ver) || Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao);

    private bool VeARecepcao => Usuario.Pode(PermissoesDaRecepcao.Ver);

    public async Task<RespostaDaPergunta?> ResponderAsync(string? frase, CorrecaoDaPergunta? correcao = null, CancellationToken ct = default)
    {
        if (InterpretadorDePerguntas.Interpretar(frase, Hoje) is not { } p) return null;
        correcao ??= new CorrecaoDaPergunta();
        if (p.Periodo is not null && InterpretadorDePerguntas.PeriodoPelaChave(correcao.Periodo, Hoje) is { } corrigido) p = p with { Periodo = corrigido };
        return p.Intencao switch
        {
            IntencaoDaPergunta.QuantoRecebi => await RecebidoAsync(p, ct).ConfigureAwait(false),
            IntencaoDaPergunta.QuantoFaltaReceber => await FaltaReceberAsync(p, ct).ConfigureAwait(false),
            IntencaoDaPergunta.QuemFaltou => await FaltasAsync(p, correcao, ct).ConfigureAwait(false),
            IntencaoDaPergunta.HorariosLivres => await LivresAsync(p, correcao, ct).ConfigureAwait(false),
            IntencaoDaPergunta.PacientesDoProfissional => await PacientesDoProfissionalAsync(p, correcao, ct).ConfigureAwait(false),
            IntencaoDaPergunta.ProximoHorarioDoPaciente => await ProximoHorarioAsync(p, correcao, ct).ConfigureAwait(false),
            IntencaoDaPergunta.Marcar => await MarcarAsync(p, correcao, ct).ConfigureAwait(false),
            IntencaoDaPergunta.AbrirFicha => await FichaAsync(p, correcao, ct).ConfigureAwait(false),
            IntencaoDaPergunta.Documento => await DocumentoAsync(p, correcao, ct).ConfigureAwait(false),
            IntencaoDaPergunta.Recurso => await RecursoAsync(p, ct).ConfigureAwait(false),
            _ => null,
        };
    }

    public async Task<IReadOnlyList<string>> SugestoesAsync(CancellationToken ct = default)
    {
        var sugestoes = new List<string>();
        if (VeORecebido) sugestoes.Add("quanto recebi hoje");
        if (VeARecepcao)
        {
            sugestoes.Add("quem faltou hoje");
            var primeiro = (await ProfissionaisAsync(ct).ConfigureAwait(false)).FirstOrDefault();
            if (primeiro is not null) sugestoes.Add($"horários livres de {PrimeiroNome(primeiro.Nome)} amanhã");
        }

        if (Usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            sugestoes.Add("quanto falta receber este mês");
            sugestoes.Add("quanto entrou em pix essa semana");
        }

        return sugestoes.Take(5).ToList();
    }

    private async Task<RespostaDaPergunta?> RecebidoAsync(PerguntaEntendida p, CancellationToken ct)
    {
        if (!VeORecebido || p.Periodo is not { } periodo) return null;
        var ate = periodo.Ate > Hoje ? Hoje : periodo.Ate;
        var linhas = periodo.De > Hoje ? [] : (await LeituraDasEntradasESaidas.DoPeriodoAsync(Dados, periodo.De, ate, ct).ConfigureAwait(false)).Select(l => l.Lancamento).ToList();
        var formas = p.Formas ?? [FormaNoBalcao.Pix, FormaNoBalcao.Dinheiro, FormaNoBalcao.CartaoDeDebito, FormaNoBalcao.CartaoDeCredito];
        var porForma = formas.Select(f => (Forma: f, LeituraDasEntradasESaidas.Totais(linhas.Where(l => l.Forma == f)).Entrou)).ToList();
        var entendido = new List<string> { "Recebido no balcão", periodo.Rotulo };
        if (p.Formas is not null) entendido.Add(string.Join(" e ", p.Formas.Select(NomeDaForma)));
        // A tela das Entradas e saídas é de um dia: a faixa leva ao último dia dela que já passou.
        var dia = ate < periodo.De ? Hoje : ate;
        return new RespostaDaPergunta(p.Intencao, entendido, Valor: porForma.Sum(x => x.Entrou),
            Linhas: formas.Count > 1 ? porForma.Where(x => x.Entrou != 0).Select(x => new LinhaDaResposta(NomeDaForma(x.Forma), Dinheiro(x.Entrou))).ToList() : null,
            Destino: new(TelaDaResposta.EntradasESaidas, $"Abrir Entradas e saídas de {dia.ToString("dd/MM", PtBr)}", dia),
            Periodos: Periodos(PeriodosPassados, periodo));
    }

    private async Task<RespostaDaPergunta?> FaltaReceberAsync(PerguntaEntendida p, CancellationToken ct)
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver) || p.Periodo is not { } periodo) return null;
        var abertas = await Dados.ListarAsync(BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados))
            .Where(x => x.Natureza == NaturezaDoTitulo.Receber && x.Vencimento >= periodo.De && x.Vencimento <= periodo.Ate)
            .Select(x => new { x.Valor, x.ValorBaixado, x.Vencimento }), ct).ConfigureAwait(false);
        var vencidas = abertas.Where(x => x.Vencimento < Hoje).ToList();
        var linhas = new List<LinhaDaResposta> { new(Plural.Contagem(abertas.Count, "conta em aberto", "contas em aberto")) };
        if (vencidas.Count > 0) linhas.Add(new(Plural.Contagem(vencidas.Count, "já venceu", "já venceram"), Dinheiro(vencidas.Sum(x => x.Valor - x.ValorBaixado))));
        return new RespostaDaPergunta(p.Intencao, ["Falta receber", $"vence {periodo.Rotulo}"], Valor: abertas.Sum(x => x.Valor - x.ValorBaixado), Linhas: linhas,
            Destino: new(TelaDaResposta.ContasAReceber, "Abrir Contas a receber"), Periodos: Periodos(PeriodosAVencer, periodo));
    }

    private async Task<RespostaDaPergunta?> FaltasAsync(PerguntaEntendida p, CorrecaoDaPergunta c, CancellationToken ct)
    {
        if (!VeARecepcao || p.Periodo is not { } periodo) return null;
        var entendido = new List<string> { "Faltas", periodo.Rotulo };
        Guid? profissionalId = null;
        IReadOnlyList<OpcaoDaPergunta>? outros = null;
        if (p.Profissional is not null)
        {
            var (prof, duvida, opcoes) = await ProfissionalAsync(p, c, entendido, ct).ConfigureAwait(false);
            if (duvida is not null) return duvida;
            if (prof is null) return null;
            (profissionalId, outros) = (prof.Id, opcoes);
            entendido.Add(prof.Nome);
        }

        var faltas = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Faltou && a.Data >= periodo.De && a.Data <= periodo.Ate
                && (profissionalId == null || a.ProfissionalId == profissionalId))
            join pac in Dados.Ler<Contraparte>() on a.PacienteId equals pac.Id
            join pr in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals pr.Id
            orderby a.Data, a.Inicio
            select new { a.Data, a.Inicio, Paciente = pac.Nome, Profissional = pr.Nome }, ct).ConfigureAwait(false);
        var dia = periodo.UmDia ? periodo.De : periodo.Ate > Hoje ? Hoje : periodo.Ate;
        return new RespostaDaPergunta(p.Intencao, entendido,
            Numero: faltas.Count == 0 ? "Ninguém faltou" : Plural.Contagem(faltas.Count, "falta", "faltas"),
            Linhas: faltas.Take(LinhasNoCartao).Select(f => new LinhaDaResposta(f.Paciente, $"{Quando(f.Data, f.Inicio, periodo.UmDia)} · {f.Profissional}")).ToList(),
            Mais: Mais(faltas.Count),
            Destino: new(TelaDaResposta.RecepcaoDoDia, $"Abrir a Recepção de {dia.ToString("dd/MM", PtBr)}", dia),
            Periodos: Periodos(PeriodosPassados, periodo), Profissionais: outros);
    }

    private async Task<RespostaDaPergunta?> LivresAsync(PerguntaEntendida p, CorrecaoDaPergunta c, CancellationToken ct)
    {
        if (!VeARecepcao || p.Periodo is not { } periodo) return null;
        var entendido = new List<string> { "Horários livres", periodo.Rotulo };
        var (prof, duvida, outros) = await ProfissionalAsync(p, c, entendido, ct).ConfigureAwait(false);
        if (duvida is not null) return duvida;
        if (prof is null) return null;
        entendido.Add(prof.Nome);
        var livres = periodo.De < Hoje ? [] : (await agenda.LivresDoDiaAsync(prof.Id, periodo.De, null, ct).ConfigureAwait(false)).Horarios;
        var agendar = Usuario.Pode(PermissoesDaRecepcao.Agendar);
        return new RespostaDaPergunta(p.Intencao, entendido,
            Numero: livres.Count == 0 ? "Sem horário livre" : Plural.Contagem(livres.Count, "horário livre", "horários livres"),
            Linhas: livres.Count == 0 ? null : [new LinhaDaResposta(string.Join(" · ", livres.Take(8).Select(h => h.ToString("HH:mm", PtBr))), livres.Count > 8 ? $"e mais {livres.Count - 8}" : null)],
            Destino: new(agendar ? TelaDaResposta.Agendar : TelaDaResposta.Agenda, agendar ? $"Agendar com {prof.Nome}" : "Abrir a Agenda", periodo.De, prof.Id),
            Periodos: Periodos(PeriodosFuturos, periodo), Profissionais: outros);
    }

    private async Task<RespostaDaPergunta?> PacientesDoProfissionalAsync(PerguntaEntendida p, CorrecaoDaPergunta c, CancellationToken ct)
    {
        if (!VeARecepcao || p.Periodo is not { } periodo) return null;
        var entendido = new List<string> { "Pacientes", periodo.Rotulo };
        var (prof, duvida, outros) = await ProfissionalAsync(p, c, entendido, ct).ConfigureAwait(false);
        if (duvida is not null) return duvida;
        if (prof is null) return null;
        entendido.Add(prof.Nome);
        var profissionalId = prof.Id;
        var doDia = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == periodo.De && a.Situacao != SituacaoDoAgendamento.Cancelado)
            join pac in Dados.Ler<Contraparte>() on a.PacienteId equals pac.Id
            orderby a.Inicio
            select new { a.Inicio, a.Situacao, a.SemHorario, pac.Nome }, ct).ConfigureAwait(false);
        return new RespostaDaPergunta(p.Intencao, entendido,
            Numero: doDia.Count == 0 ? "Nenhum paciente" : Plural.Contagem(doDia.Count, "paciente", "pacientes"),
            Linhas: doDia.Take(LinhasNoCartao).Select(a => new LinhaDaResposta(a.Nome, $"{(a.SemHorario ? "sem horário" : a.Inicio.ToString("HH:mm", PtBr))} · {Agendamento.Rotulo(a.Situacao)}")).ToList(),
            Mais: Mais(doDia.Count),
            Destino: new(TelaDaResposta.Agenda, $"Abrir a Agenda de {periodo.De.ToString("dd/MM", PtBr)}", periodo.De, prof.Id),
            Periodos: Periodos(PeriodosFuturos, periodo), Profissionais: outros);
    }

    private async Task<RespostaDaPergunta?> ProximoHorarioAsync(PerguntaEntendida p, CorrecaoDaPergunta c, CancellationToken ct)
    {
        if (!VeARecepcao) return null;
        var entendido = new List<string> { "Próximo horário" };
        var (pac, duvida) = await PacienteAsync(p, c, entendido, ct).ConfigureAwait(false);
        if (duvida is not null) return duvida;
        if (pac is null) return null;
        entendido.Add(pac.Nome);
        var (pacienteId, hoje) = (pac.PacienteId, Hoje);
        var proximos = await Dados.ListarAsync(
            (from a in Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Data >= hoje
                    && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))
                join pr in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals pr.Id
                orderby a.Data, a.Inicio
                select new { a.Data, a.Inicio, a.SemHorario, Profissional = pr.Nome }).Take(4), ct).ConfigureAwait(false);
        if (proximos.Count == 0)
        {
            var agendar = Usuario.Pode(PermissoesDaRecepcao.Agendar);
            return new RespostaDaPergunta(p.Intencao, entendido, Numero: "Sem horário marcado",
                Destino: agendar ? new(TelaDaResposta.Agendar, $"Agendar para {pac.Nome}", PacienteId: pac.PacienteId) : new(TelaDaResposta.Ficha, "Abrir a ficha", PacienteId: pac.PacienteId));
        }

        var primeiro = proximos[0];
        return new RespostaDaPergunta(p.Intencao, entendido,
            Numero: primeiro.SemHorario ? DiaPorExtenso(primeiro.Data) : $"{DiaPorExtenso(primeiro.Data)} às {primeiro.Inicio.ToString("HH:mm", PtBr)}",
            Linhas: [new LinhaDaResposta(primeiro.Profissional), .. proximos.Skip(1).Select(a => new LinhaDaResposta($"Depois: {Quando(a.Data, a.Inicio, false)}", a.Profissional))],
            Destino: new(TelaDaResposta.Agenda, $"Abrir a Agenda de {primeiro.Data.ToString("dd/MM", PtBr)}", primeiro.Data));
    }

    private async Task<RespostaDaPergunta?> MarcarAsync(PerguntaEntendida p, CorrecaoDaPergunta c, CancellationToken ct)
    {
        if (!VeARecepcao || !Usuario.Pode(PermissoesDaRecepcao.Agendar)) return null;
        var entendido = new List<string> { "Marcar" };
        if (p.Periodo is not null) entendido.Add(p.Periodo.Rotulo);
        var (pac, duvida) = await PacienteAsync(p, c, entendido, ct).ConfigureAwait(false);
        if (duvida is not null) return duvida;
        if (pac is null) return null;
        entendido.Insert(1, pac.Nome);
        ProfissionalDaClinica? prof = null;
        IReadOnlyList<OpcaoDaPergunta>? outros = null;
        if (p.Profissional is not null)
        {
            (prof, duvida, outros) = await ProfissionalAsync(p, c, entendido, ct).ConfigureAwait(false);
            if (duvida is not null) return duvida;
            if (prof is null) return null;
            entendido.Add(prof.Nome);
        }

        string? numero = null;
        if (prof is not null && p.Periodo is { } periodo)
        {
            var livres = periodo.De < Hoje ? [] : (await agenda.LivresDoDiaAsync(prof.Id, periodo.De, null, ct).ConfigureAwait(false)).Horarios;
            numero = livres.Count == 0 ? "Sem horário livre nesse dia" : Plural.Contagem(livres.Count, "horário livre", "horários livres");
        }

        return new RespostaDaPergunta(p.Intencao, entendido, Numero: numero,
            Destino: new(TelaDaResposta.Agendar, $"Agendar para {pac.Nome}", p.Periodo?.De, prof?.Id, pac.PacienteId),
            Periodos: p.Periodo is null ? null : Periodos(PeriodosFuturos, p.Periodo), Profissionais: outros);
    }

    private async Task<RespostaDaPergunta?> FichaAsync(PerguntaEntendida p, CorrecaoDaPergunta c, CancellationToken ct)
    {
        if (!VeARecepcao) return null;
        var entendido = new List<string> { "Ficha" };
        var (pac, duvida) = await PacienteAsync(p, c, entendido, ct).ConfigureAwait(false);
        if (duvida is not null) return duvida;
        if (pac is null) return null;
        entendido.Add(pac.Nome);
        return new RespostaDaPergunta(p.Intencao, entendido, Destino: new(TelaDaResposta.Ficha, $"Abrir a ficha de {pac.Nome}", PacienteId: pac.PacienteId));
    }

    private async Task<RespostaDaPergunta?> DocumentoAsync(PerguntaEntendida p, CorrecaoDaPergunta c, CancellationToken ct)
    {
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender)) return null;
        var entendido = new List<string> { NomeDoDocumento(p.Documento) };
        var (pac, duvida) = await PacienteAsync(p, c, entendido, ct).ConfigureAwait(false);
        if (duvida is not null) return duvida;
        if (pac is null) return null;
        entendido.Add(pac.Nome);
        return new RespostaDaPergunta(p.Intencao, entendido, Destino: new(TelaDaResposta.Documentos, $"Novo documento para {pac.Nome}", PacienteId: pac.PacienteId));
    }

    private async Task<RespostaDaPergunta?> RecursoAsync(PerguntaEntendida p, CancellationToken ct)
    {
        if (!Usuario.Pode(PermissoesDoAcesso.ConfigurarRecursos) || recursos is null || CatalogoDeRecursos.Todos.FirstOrDefault(r => r.Chave == p.Recurso) is not { } recurso) return null;
        var ligado = await recursos.EstaLigadoAsync(recurso.Chave, ct).ConfigureAwait(false);
        return new RespostaDaPergunta(p.Intencao, [p.Ligar ? "Ligar" : "Desligar", recurso.Nome],
            Numero: ligado == p.Ligar ? (ligado ? "Já está ligado" : "Já está desligado") : (ligado ? "Está ligado" : "Está desligado"),
            Destino: new(TelaDaResposta.Recursos, ligado == p.Ligar ? "Abrir O que a clínica usa" : p.Ligar ? "Ligar em O que a clínica usa" : "Desligar em O que a clínica usa"));
    }

    // ───────── nomes ─────────

    private async Task<List<ProfissionalDaClinica>> ProfissionaisAsync(CancellationToken ct) =>
        [.. (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Ativo), ct).ConfigureAwait(false)).OrderBy(x => x.Nome, StringComparer.Create(PtBr, true))];

    /// <summary>
    /// O profissional da frase: um só, ou a dúvida (o nome casa com mais de um), ou nada (ninguém casa: a pergunta não é respondida).
    /// Com um achado, os outros profissionais ativos vão como "não era isso".
    /// </summary>
    private async Task<(ProfissionalDaClinica? Achado, RespostaDaPergunta? Duvida, IReadOnlyList<OpcaoDaPergunta>? Outros)> ProfissionalAsync(
        PerguntaEntendida p, CorrecaoDaPergunta c, List<string> entendido, CancellationToken ct)
    {
        var todos = await ProfissionaisAsync(ct).ConfigureAwait(false);
        var achados = c.ProfissionalId is { } id ? todos.Where(x => x.Id == id).ToList() : NomesParecidos.Achar(todos, x => x.Nome, p.Profissional ?? string.Empty);
        if (achados.Count == 0) return (null, null, null);
        if (achados.Count > 1)
        {
            return (null, new RespostaDaPergunta(p.Intencao, entendido, Pergunta: "Qual profissional?",
                Escolhas: achados.Take(LinhasNoCartao).Select(x => new OpcaoDaPergunta(x.Nome, new CorrecaoDaPergunta(ProfissionalId: x.Id))).ToList()), null);
        }

        var outros = todos.Count is > 1 and <= 8
            ? todos.Select(x => new OpcaoDaPergunta(x.Nome, new CorrecaoDaPergunta(ProfissionalId: x.Id), x.Id == achados[0].Id)).ToList()
            : null;
        return (achados[0], null, outros);
    }

    private async Task<(PacienteNaLista? Achado, RespostaDaPergunta? Duvida)> PacienteAsync(PerguntaEntendida p, CorrecaoDaPergunta c, List<string> entendido, CancellationToken ct)
    {
        var achados = await pacientes.BuscarAsync(p.Paciente, 8, ct).ConfigureAwait(false);
        if (c.PacienteId is { } id && achados.FirstOrDefault(x => x.PacienteId == id) is { } escolhido) return (escolhido, null);
        if (achados.Count == 0) return (null, null);
        var exatos = achados.Where(x => InterpretadorDePerguntas.Limpar(x.Nome) == p.Paciente).ToList();
        if (achados.Count == 1 || exatos.Count == 1) return (exatos.Count == 1 ? exatos[0] : achados[0], null);
        return (null, new RespostaDaPergunta(p.Intencao, entendido, Pergunta: "Qual paciente?",
            Escolhas: achados.Take(LinhasNoCartao).Select(x => new OpcaoDaPergunta(x.Nome, new CorrecaoDaPergunta(PacienteId: x.PacienteId),
                Apoio: x.DataDeNascimento is { } n ? $"nasc. {n.ToString("dd/MM/yyyy", PtBr)}" : null)).ToList(),
            Mais: achados.Count > LinhasNoCartao ? "Há mais: digite o sobrenome." : null));
    }

    // ───────── textos ─────────

    private List<OpcaoDaPergunta> Periodos(string[] chaves, PeriodoDaPergunta atual)
    {
        var opcoes = chaves.Select(k => InterpretadorDePerguntas.PeriodoPelaChave(k, Hoje)!).Select(x => new OpcaoDaPergunta(NomeDoPeriodo(x), new CorrecaoDaPergunta(x.Chave), x.Chave == atual.Chave)).ToList();
        if (!opcoes.Any(o => o.Atual)) opcoes.Insert(0, new OpcaoDaPergunta(NomeDoPeriodo(atual), new CorrecaoDaPergunta(atual.Chave), true));
        return opcoes;
    }

    private static string NomeDoPeriodo(PeriodoDaPergunta p)
    {
        var nome = p.Rotulo.Split(',')[0];
        return char.ToUpper(nome[0], PtBr) + nome[1..];
    }

    private static string? Mais(int total) => total > LinhasNoCartao ? $"e mais {total - LinhasNoCartao}" : null;

    private static string Quando(DateOnly data, TimeOnly inicio, bool soHora) =>
        soHora ? inicio.ToString("HH:mm", PtBr) : $"{data.ToString("dd/MM", PtBr)} às {inicio.ToString("HH:mm", PtBr)}";

    private static string DiaPorExtenso(DateOnly d) => d.ToString("dddd, dd/MM", PtBr) is var s ? char.ToUpper(s[0], PtBr) + s[1..] : string.Empty;

    private static string Dinheiro(decimal v) => v.ToString("C2", PtBr);

    private static string PrimeiroNome(string nome) =>
        nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(x => !x.EndsWith('.')) ?? nome;

    private static string NomeDaForma(FormaNoBalcao f) => f switch
    {
        FormaNoBalcao.Pix => "PIX",
        FormaNoBalcao.Dinheiro => "Dinheiro",
        FormaNoBalcao.CartaoDeDebito => "Débito",
        _ => "Crédito",
    };

    private static string NomeDoDocumento(string? doc) => doc switch
    {
        "receita" => "Receita",
        "declaracao" => "Declaração",
        "pedido de exame" => "Pedido de exame",
        "laudo" => "Laudo",
        "encaminhamento" => "Encaminhamento",
        _ => "Atestado",
    };
}
