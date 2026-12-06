using System.Globalization;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Perguntas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.ComandoDaAgenda;

/// <summary>
/// Agenda por comando escrito: resolve com o banco o que o <see cref="InterpretadorDoComandoDaAgenda"/> entendeu. O paciente pela busca de
/// sempre (a mesma do formulário: um, vários para escolher, nenhum para o pré-cadastro); o profissional pelo nome parecido
/// (<see cref="NomesParecidos"/>) ou pela especialidade; o horário livre pelos livres do Agendar (<see cref="IConsultasDaAgenda.LivresDoDiaAsync"/>);
/// no remarcar e no desmarcar, o horário que o paciente tem marcado. Só leitura e com a permissão do próprio ato (marcar): nada se grava
/// aqui. O resultado abre o pop-out de sempre já preenchido, com o que veio do comando para conferir e o que ficou em branco marcado.
/// </summary>
public sealed class ServicoDoComandoDaAgenda(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IConsultasDaAgenda agenda, IServicoDePacientes pacientes)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDoComandoDaAgenda
{
    /// <summary>Escolhas no Ctrl K: mais que isso, a pessoa digita o sobrenome.</summary>
    public const int MaximoDeEscolhas = 4;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<ComandoResolvido?> ResolverAsync(string? frase, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Agendar)) return null;
        var agora = TimeOnly.FromDateTime(Agora.DateTime);
        if (InterpretadorDoComandoDaAgenda.Interpretar(frase, Hoje, agora) is not { } c) return null;

        // No Ctrl K: o que impede (o paciente, a data que não existe) em frase; o que só ficou em branco, numa linha ("Em branco: hora").
        var problemas = c.Duvidas.Where(d => d.Campo == CampoDoComando.Paciente || !d.Frase.StartsWith("Faltou", StringComparison.Ordinal)).Select(d => d.Frase).ToList();
        var conferir = new List<ConferenciaDoComando>();
        var (prof, nomeDoProfissional) = await ProfissionalAsync(c, conferir, ct).ConfigureAwait(false);
        var emBranco = new List<string>();
        if (c.Intencao != IntencaoDoComando.Desmarcar)
        {
            if (c.Dia is null) emBranco.Add("dia");
            if (c.Hora is null) emBranco.Add("hora");
            if (c.Intencao != IntencaoDoComando.Remarcar && prof is null) emBranco.Add("profissional");
        }

        if (emBranco.Count > 0) problemas.Add($"Em branco, para escolher no pop-out: {string.Join(", ", emBranco)}.");
        var entendido = new List<string> { InterpretadorDoComandoDaAgenda.NomeDoVerbo(c.Intencao) };

        return c.Intencao is IntencaoDoComando.Remarcar or IntencaoDoComando.Desmarcar
            ? await DoQueExisteAsync(c, prof, nomeDoProfissional, entendido, conferir, problemas, ct).ConfigureAwait(false)
            : await MarcarAsync(c, prof, nomeDoProfissional, entendido, conferir, problemas, ct).ConfigureAwait(false);
    }

    // ───────────────────────── marcar e encaixar ─────────────────────────

    private async Task<ComandoResolvido> MarcarAsync(ComandoEntendido c, Guid? prof, string? nomeDoProf, List<string> entendido, List<ConferenciaDoComando> conferir,
        List<string> problemas, CancellationToken ct)
    {
        var encaixe = c.Intencao == IntencaoDoComando.Encaixar;
        if (c.Paciente is null) entendido.Add("paciente?");
        if (InterpretadorDoComandoDaAgenda.Quando(c.Dia, c.Hora, Hoje) is { } quando) entendido.Add(quando);
        if (nomeDoProf is not null) entendido.Add(nomeDoProf);
        if (c.Tipo is { } tipo) entendido.Add(InterpretadorDoComandoDaAgenda.NomeDoTipo(tipo).ToLower(PtBr));

        ConferirQuando(c, conferir);
        if (c.Tipo == TipoDeAgendamento.Retorno && c.Trecho(CampoDoComando.Tipo) is { } tt) conferir.Add(new("Retorno", $"de “{tt.Trecho}”"));

        // O encaixe pode ser por cima de outro horário, mas fora do horário da clínica (dia fechado, antes de abrir, depois de fechar)
        // vai dito para conferir (v115, revisão: passava calado).
        if (encaixe && c.Dia is { } diaDoEncaixe && await ForaDoExpedienteAsync(diaDoEncaixe, c.Hora, ct).ConfigureAwait(false) is { } fora)
            conferir.Add(new(fora, "o encaixe pode, mas confira com o profissional", Ok: false));

        // O livre: a hora pedida que não está entre os livres do Agendar vai dita (no encaixe, não: ele é por cima ou fora da grade).
        string? ocupado = null;
        if (!encaixe && prof is { } p && c.Dia is { } dia && c.Hora is { } hora)
        {
            var livres = (await agenda.LivresDoDiaAsync(p, dia, null, ct).ConfigureAwait(false)).Horarios;
            if (!livres.Contains(hora))
            {
                var depois = livres.Where(h => h > hora).Take(3).Select(h => h.ToString("HH:mm", PtBr)).ToList();
                ocupado = $"{hora.ToString("HH:mm", PtBr)} ocupado · " + (depois.Count == 0 ? "sem outro livre nesse dia" : $"livres depois: {string.Join(" · ", depois)}");
                conferir.Add(new($"{hora.ToString("HH:mm", PtBr)} não está livre com {nomeDoProf}",
                    depois.Count == 0 ? "sem outro livre depois nesse dia: escolha outro dia ou encaixe" : $"livres depois: {string.Join(" · ", depois)}", Ok: false));
            }
        }

        var base_ = new PreenchimentoDoComando(c.Intencao, null, null, null, prof, c.Dia, c.Hora, c.Tipo == TipoDeAgendamento.Retorno, null, null, conferir);
        var verbo = InterpretadorDoComandoDaAgenda.NomeDoVerbo(c.Intencao);
        var cauda = string.Join(" · ", new[] { InterpretadorDoComandoDaAgenda.Quando(c.Dia, c.Hora, Hoje), nomeDoProf }.OfType<string>());
        string Rotulo(string quem) => cauda.Length == 0 ? $"{verbo} {quem}" : $"{verbo} {quem} · {cauda}";

        if (c.Paciente is null)
        {
            conferir.Insert(0, new("Paciente em branco", "escolha no passo 1", Ok: false));
            return new ComandoResolvido(c.Intencao, entendido, [new(Rotulo("…"), null, base_, ocupado)], problemas);
        }

        var achados = SemOsParecidos(await pacientes.BuscarAsync(c.Paciente, 8, ct).ConfigureAwait(false));
        var trecho = c.Trecho(CampoDoComando.Paciente)?.Trecho ?? c.Paciente;
        var exatos = achados.Where(x => InterpretadorDePerguntas.Limpar(x.Nome) == c.Paciente).ToList();
        // O nome PARECIDO (uma letra trocada) nunca vem escolhido sozinho: a pessoa escolhe, com o aviso (v115, revisão).
        var um = achados.Count == 1 && !achados[0].Parecido ? achados[0] : exatos.Count == 1 ? exatos[0] : null;
        if (um is not null)
        {
            entendido.Insert(1, um.Nome);
            var comPaciente = new List<ConferenciaDoComando> { new($"Paciente: {um.Nome}", $"de “{trecho}”") };
            comPaciente.AddRange(conferir);
            return new ComandoResolvido(c.Intencao, entendido,
                [new(Rotulo(um.Nome), Nascimento(um), base_ with { PacienteId = um.PacienteId, Paciente = um.Nome, Conferir = comPaciente }, ocupado)], problemas);
        }

        if (achados.Count == 0)
        {
            entendido.Insert(1, $"“{trecho}”");
            var semCadastro = new List<ConferenciaDoComando> { new($"Sem cadastro com “{trecho}”", "confira a grafia ou faça o pré-cadastro rápido", Ok: false) };
            semCadastro.AddRange(conferir);
            return new ComandoResolvido(c.Intencao, entendido,
                [new(Rotulo($"“{trecho}”"), "sem cadastro: pré-cadastro rápido", base_ with { BuscaDoPaciente = trecho, Conferir = semCadastro })], problemas);
        }

        // Vários com o nome: uma escolha por paciente (o nascimento ao lado); o resto, digitando o sobrenome.
        entendido.Insert(1, $"“{trecho}”");
        if (achados.Count > MaximoDeEscolhas) problemas.Add($"Mais de {MaximoDeEscolhas} pacientes com “{trecho}”: digite o sobrenome.");
        return new ComandoResolvido(c.Intencao, entendido,
            achados.Take(MaximoDeEscolhas).Select(x => new OpcaoDoComando(Rotulo(x.Nome), QualDeles(x),
                base_ with { PacienteId = x.PacienteId, Paciente = x.Nome, Conferir = [ConferirPaciente(x, trecho, achados.Count), .. conferir] }, ocupado)).ToList(),
            problemas);
    }

    private void ConferirQuando(ComandoEntendido c, List<ConferenciaDoComando> conferir)
    {
        var trechos = new[] { c.Trecho(CampoDoComando.Dia), c.Trecho(CampoDoComando.Hora) }.OfType<TrechoDoComando>().ToList();
        if (InterpretadorDoComandoDaAgenda.Quando(c.Dia, c.Hora, Hoje) is { } quando)
            conferir.Add(new($"Quando: {quando}", $"de “{string.Join(" ", trechos.Select(t => t.Trecho))}”"));
        foreach (var d in c.Duvidas.Where(d => d.Campo is CampoDoComando.Dia or CampoDoComando.Hora)) conferir.Add(new(d.Frase, null, Ok: false));
    }

    // ───────────────────────── remarcar e desmarcar ─────────────────────────

    private async Task<ComandoResolvido> DoQueExisteAsync(ComandoEntendido c, Guid? prof, string? nomeDoProf, List<string> entendido, List<ConferenciaDoComando> conferir,
        List<string> problemas, CancellationToken ct)
    {
        var remarcar = c.Intencao == IntencaoDoComando.Remarcar;
        var (diaDeAntes, horaDeAntes) = remarcar ? (c.DiaDeAntes, c.HoraDeAntes) : (c.Dia, c.Hora);
        if (c.Paciente is null) return new ComandoResolvido(c.Intencao, entendido, [], problemas);

        var trecho = c.Trecho(CampoDoComando.Paciente)?.Trecho ?? c.Paciente;
        var achados = SemOsParecidos(await pacientes.BuscarAsync(c.Paciente, 20, ct).ConfigureAwait(false));
        var ids = achados.Select(a => a.PacienteId).ToList();
        var hoje = Hoje;
        var marcados = ids.Count == 0 ? [] : await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => ids.Contains(a.PacienteId) && a.Data >= hoje
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))
            join pr in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals pr.Id
            join pac in Dados.Ler<Contraparte>() on a.PacienteId equals pac.Id
            orderby a.Data, a.Inicio
            select new { a.Id, a.PacienteId, a.Data, a.Inicio, a.ProfissionalId, a.Tipo, a.SemHorario, Profissional = pr.Nome, Paciente = pac.Nome }, ct).ConfigureAwait(false);
        var agora = TimeOnly.FromDateTime(Agora.DateTime);
        var exatos = achados.Where(x => InterpretadorDePerguntas.Limpar(x.Nome) == c.Paciente).Select(x => x.PacienteId).ToHashSet();
        var candidatos = marcados
            .Where(a => a.Data > hoje || a.SemHorario || a.Inicio >= agora)
            .Where(a => diaDeAntes is not { } d || a.Data == d)
            .Where(a => horaDeAntes is not { } h || a.Inicio == h)
            .Where(a => prof is not { } p || a.ProfissionalId == p)
            // "consulta" é a palavra de todo horário; "retorno" e "exame" separam.
            .Where(a => c.Tipo is not (TipoDeAgendamento.Retorno or TipoDeAgendamento.Exame) || a.Tipo == c.Tipo)
            .ToList();
        var parecidos = achados.Where(x => x.Parecido).Select(x => x.PacienteId).ToHashSet();
        // O nome inteiro igual vale sozinho ("Ana Souza" não traz a "Ana Souza Lima").
        var doExato = candidatos.Where(a => exatos.Contains(a.PacienteId)).ToList();
        if (exatos.Count == 1 && doExato.Count > 0) candidatos = doExato;

        var filtro = string.Join(" ", new[] { InterpretadorDoComandoDaAgenda.Quando(diaDeAntes, horaDeAntes, Hoje), nomeDoProf is null ? null : $"com {nomeDoProf}" }.OfType<string>());
        entendido.Add(candidatos.Select(a => a.Paciente).Distinct().Count() == 1 ? candidatos[0].Paciente : $"“{trecho}”");
        if (filtro.Length > 0) entendido.Add(filtro);
        if (remarcar && InterpretadorDoComandoDaAgenda.Quando(c.Dia, c.Hora, Hoje) is { } para) entendido.Add($"para {para}");

        if (candidatos.Count == 0)
        {
            problemas.Insert(0, achados.Count == 0
                ? $"Ninguém com “{trecho}” no cadastro: confira a grafia."
                : $"Nenhum horário marcado de “{trecho}”{(filtro.Length > 0 ? $" {filtro}" : string.Empty)} de hoje em diante.");
            return new ComandoResolvido(c.Intencao, entendido, [], problemas);
        }

        if (candidatos.Count > MaximoDeEscolhas) problemas.Add($"{candidatos.Count} horários marcados: diga o dia (“de amanhã”) ou o nome inteiro.");
        var verbo = InterpretadorDoComandoDaAgenda.NomeDoVerbo(c.Intencao);
        var opcoes = new List<OpcaoDoComando>();
        foreach (var a in candidatos.Take(MaximoDeEscolhas))
        {
            var era = a.SemHorario ? InterpretadorDoComandoDaAgenda.RotuloDoDia(a.Data, Hoje) : InterpretadorDoComandoDaAgenda.Quando(a.Data, a.Inicio, Hoje)!;
            var itens = new List<ConferenciaDoComando>
            {
                parecidos.Contains(a.PacienteId)
                    ? new($"{a.Paciente} · {era} · {a.Profissional}", $"nome parecido com “{trecho}”, não igual: confira se é a pessoa", Ok: false)
                    : new($"{a.Paciente} · {era} · {a.Profissional}", candidatos.Count == 1 ? $"o horário marcado de “{trecho}”" : $"escolhido entre {candidatos.Count} horários"),
            };
            string rotulo;
            if (remarcar)
            {
                ConferirQuando(c, itens);
                if (c.Dia is { } dia && c.Hora is { } hora)
                {
                    var livres = (await agenda.LivresDoDiaAsync(a.ProfissionalId, dia, null, ct).ConfigureAwait(false)).Horarios;
                    if (!livres.Contains(hora)) itens.Add(new($"{hora.ToString("HH:mm", PtBr)} não está livre com {a.Profissional}", "escolha outra hora ou digite como encaixe", Ok: false));
                }

                rotulo = $"{verbo} {a.Paciente} · {era} → {InterpretadorDoComandoDaAgenda.Quando(c.Dia, c.Hora, Hoje) ?? "novo horário"}";
            }
            else
            {
                rotulo = $"{verbo} {a.Paciente} · {era} · {a.Profissional}";
            }

            itens.AddRange(conferir);
            opcoes.Add(new(rotulo, remarcar ? a.Profissional : null,
                new PreenchimentoDoComando(c.Intencao, null, a.Paciente, null, a.ProfissionalId, remarcar ? c.Dia : null, remarcar ? c.Hora : null, false, a.Id, a.Data, itens)));
        }

        return new ComandoResolvido(c.Intencao, entendido, opcoes, problemas);
    }

    // ───────────────────────── profissional ─────────────────────────

    /// <summary>
    /// O profissional da frase: pelo nome parecido ("Lia" acha "Dra. Lia Moraes"); sem nome que case, pela especialidade
    /// ("dermatologia", "dermato"). Um só: preenchido. Vários ou nenhum: em branco, com a frase do porquê.
    /// </summary>
    private async Task<(Guid? Id, string? Nome)> ProfissionalAsync(ComandoEntendido c, List<ConferenciaDoComando> conferir, CancellationToken ct)
    {
        var pedido = c.Profissional ?? c.Especialidade;
        if (pedido is null)
        {
            if (c.Intencao is IntencaoDoComando.Marcar or IntencaoDoComando.Encaixar) conferir.Add(new("Profissional em branco", "escolha no pop-out", Ok: false));
            return (null, null);
        }

        var trecho = (c.Trecho(CampoDoComando.Profissional) ?? c.Trecho(CampoDoComando.Especialidade))?.Trecho ?? pedido;
        var ativos = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Ativo), ct).ConfigureAwait(false);
        // "com Dra Lia dermatologia": a palavra que é especialidade de alguém sai do nome e vale como especialidade (v115, revisão).
        var (nome, especialidade) = SepararEspecialidade(c.Profissional, c.Especialidade, ativos.Select(x => x.Especialidade).OfType<string>().Distinct().ToList());
        var achados = nome is null ? [] : NomesParecidos.Achar(ativos, x => x.Nome, nome);
        var pelaEspecialidade = false;
        if (achados.Count == 0 && especialidade is not null)
        {
            // v115, revisão: a especialidade da frase vale também quando o nome não casa (antes comparava o NOME com a especialidade).
            achados = ativos.Where(x => x.Especialidade is { } e && MesmaEspecialidade(e, especialidade)).ToList();
            pelaEspecialidade = achados.Count > 0;
        }
        else if (achados.Count > 1 && especialidade is not null)
        {
            // Duas "Lia": a especialidade da frase separa (v115, revisão: ela era ignorada com o nome).
            var daEspecialidade = achados.Where(x => x.Especialidade is { } e && MesmaEspecialidade(e, especialidade)).ToList();
            if (daEspecialidade.Count > 0) achados = daEspecialidade;
        }

        if (achados.Count == 1)
        {
            var p = achados[0];
            conferir.Add(new($"Profissional: {p.Nome}", pelaEspecialidade ? $"pela especialidade “{trecho}”" : $"de “{trecho}”"));
            if (!pelaEspecialidade && nome is not null && especialidade is not null && !(p.Especialidade is { } esp && MesmaEspecialidade(esp, especialidade)))
            {
                var pedida = ativos.Select(x => x.Especialidade).OfType<string>().FirstOrDefault(e => MesmaEspecialidade(e, especialidade)) ?? especialidade;
                conferir.Add(new($"{p.Nome} não é de {pedida}",
                    p.Especialidade is { } cadastrada ? $"no cadastro: {cadastrada}. Confira o profissional" : "sem especialidade no cadastro. Confira o profissional", Ok: false));
            }

            return (p.Id, p.Nome);
        }

        conferir.Add(achados.Count == 0
            ? new($"Profissional em branco: ninguém com “{trecho}”", "escolha no pop-out", Ok: false)
            : new($"Profissional em branco: {achados.Count} com “{trecho}”", string.Join(" · ", achados.Select(a => a.Nome).Order(StringComparer.Create(PtBr, true)).Take(4)), Ok: false));
        return (null, null);
    }

    /// <summary>"dermatologia", "dermato" e "dermatologista" são a mesma: as 6 primeiras letras (a palavra digitada tem 5 ou mais), sem acento.</summary>
    public static bool MesmaEspecialidade(string cadastrada, string digitada)
    {
        var doCadastro = InterpretadorDePerguntas.Limpar(cadastrada).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 5).ToList();
        var pedidas = InterpretadorDePerguntas.Limpar(digitada).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= 5).ToList();
        return pedidas.Count > 0 && pedidas.All(p => doCadastro.Any(w => Radical(w) == Radical(p)));

        static string Radical(string palavra) => palavra[..Math.Min(6, palavra.Length)];
    }

    /// <summary>
    /// Tira do nome do profissional as palavras que são especialidade de alguém da clínica ("lia dermatologia" → "lia" e
    /// "dermatologia"); somam-se à especialidade que veio solta na frase. Sem nome que sobre, fica só a especialidade.
    /// </summary>
    public static (string? Nome, string? Especialidade) SepararEspecialidade(string? nome, string? especialidade, IReadOnlyList<string> especialidades)
    {
        ArgumentNullException.ThrowIfNull(especialidades);
        if (nome is null) return (null, especialidade);
        var palavras = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var deEspecialidade = palavras.Where(w => w.Length >= 5 && especialidades.Any(e => MesmaEspecialidade(e, w))).ToList();
        if (deEspecialidade.Count == 0) return (nome, especialidade);
        var resto = string.Join(' ', palavras.Except(deEspecialidade));
        var junta = string.Join(' ', new[] { especialidade }.OfType<string>().Concat(deEspecialidade));
        return (resto.Length == 0 ? null : resto, junta);
    }

    /// <summary>O paciente entre vários: o nome igual ou que contém o trecho; o parecido (uma letra trocada) vai com o aviso.</summary>
    private static ConferenciaDoComando ConferirPaciente(PacienteNaLista x, string trecho, int quantos) => x.Parecido
        ? new($"Paciente: {x.Nome}", $"nome parecido com “{trecho}”, não igual: confira se é a pessoa", Ok: false)
        : new($"Paciente: {x.Nome}", $"escolhido entre {quantos} com “{trecho}”");

    /// <summary>
    /// O encaixe fora do horário da clínica (Configuração › Horário da clínica): o dia em que ela não abre, ou a hora antes de abrir ou
    /// depois de fechar. Nulo: dentro do horário.
    /// </summary>
    private async Task<string?> ForaDoExpedienteAsync(DateOnly dia, TimeOnly? hora, CancellationToken ct)
    {
        var horario = await GradeDaClinica.HorarioAsync(Dados, ct).ConfigureAwait(false);
        if (!horario.Abre(dia.DayOfWeek)) return $"A clínica não abre {dia.ToString("dddd", PtBr)}";
        if (hora is { } h && (h < horario.AbreAs || h >= horario.FechaAs))
            return $"{h.ToString("HH:mm", PtBr)} está fora do horário da clínica ({horario.AbreAs.ToString("HH:mm", PtBr)} às {horario.FechaAs.ToString("HH:mm", PtBr)})";
        return null;
    }

    /// <summary>A busca de sempre também traz o nome parecido (uma letra trocada); com algum nome que casa de verdade, o parecido não entra.</summary>
    private static List<PacienteNaLista> SemOsParecidos(IReadOnlyList<PacienteNaLista> achados) =>
        achados.Any(a => !a.Parecido) ? [.. achados.Where(a => !a.Parecido)] : [.. achados];

    /// <summary>Entre vários com o mesmo nome, o que separa um do outro: o nascimento e o telefone, como na busca do Ctrl K.</summary>
    private static string? QualDeles(PacienteNaLista p) =>
        string.Join(" · ", new[] { Nascimento(p), p.Telefone }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } t ? t : null;

    private static string? Nascimento(PacienteNaLista p) => p.DataDeNascimento is { } n ? $"nasc. {n.ToString("dd/MM/yyyy", PtBr)}" : null;
}
