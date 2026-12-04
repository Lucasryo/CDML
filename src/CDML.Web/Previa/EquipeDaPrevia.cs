using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// A Equipe da prévia (rodada v88): sobre os profissionais fictícios da prévia do faturamento, a grade, o acesso e os valores em
/// memória. Nada pela metade, como no motor: tudo é conferido antes e só então gravado.
/// </summary>
public sealed class EquipeDaPrevia
{
    internal object Trava { get; } = new();

    internal Dictionary<Guid, AgendaInformada> Agendas { get; } = [];

    internal Dictionary<Guid, Guid> Ligados { get; } = [];

    internal HashSet<Guid> ComPreco { get; } = [];

    internal HashSet<Guid> ComRepasse { get; } = [];

    /// <summary>F4: cadastrados sem acesso ao sistema de propósito (o selo não cobra acesso), como no motor.</summary>
    internal HashSet<Guid> SemAcessoDeProposito { get; } = [];

    internal List<(Guid Id, string Nome, string Email, Guid Perfil, bool Ativo)> Usuarios { get; } =
    [
        (Guid.Parse("7a000000-0000-0000-0000-000000000001"), "Joana Recepção", "joana@exemplo.com.br", PerfilRecepcao, true),
        (Guid.Parse("7a000000-0000-0000-0000-000000000002"), "Camila Financeiro", "camila@exemplo.com.br", PerfilFinanceiro, true),
        (Guid.Parse("7a000000-0000-0000-0000-000000000003"), "Helena Prado", "helena@exemplo.com.br", PerfilConsultorio, true),
    ];

    internal static readonly Guid PerfilRecepcao = Guid.Parse("7b000000-0000-0000-0000-000000000001");
    internal static readonly Guid PerfilFinanceiro = Guid.Parse("7b000000-0000-0000-0000-000000000002");
    internal static readonly Guid PerfilConsultorio = Guid.Parse("7b000000-0000-0000-0000-000000000003");

    internal static readonly Guid PerfilGerente = Guid.Parse("7b000000-0000-0000-0000-000000000004");
    internal static readonly Guid PerfilEnfermagem = Guid.Parse("7b000000-0000-0000-0000-000000000005");
    internal static readonly Guid PerfilPainel = Guid.Parse("7b000000-0000-0000-0000-000000000006");
    internal static readonly Guid PerfilMaster = Guid.Parse("7b000000-0000-0000-0000-000000000007");

    internal static readonly IReadOnlyList<PerfilParaOAcesso> Perfis =
    [
        new(PerfilConsultorio, "Consultório", true, PerfilDePartida.Profissional, OQueVe: PerfisDoSistema.OQueVe(PerfilDePartida.Profissional, false)),
        new(PerfilRecepcao, "Recepção", false, PerfilDePartida.Recepcao, OQueVe: PerfisDoSistema.OQueVe(PerfilDePartida.Recepcao, false)),
        new(PerfilFinanceiro, "Financeiro", false, PerfilDePartida.Financeiro, OQueVe: PerfisDoSistema.OQueVe(PerfilDePartida.Financeiro, false)),
        new(PerfilGerente, "Gerente", false, PerfilDePartida.Gerente, OQueVe: PerfisDoSistema.OQueVe(PerfilDePartida.Gerente, false)),
        new(PerfilEnfermagem, "Enfermagem", false, PerfilDePartida.Enfermagem, OQueVe: PerfisDoSistema.OQueVe(PerfilDePartida.Enfermagem, false)),
        new(PerfilPainel, "Painel de chamada", false, PerfilDePartida.PainelDeChamada, OQueVe: PerfisDoSistema.OQueVe(PerfilDePartida.PainelDeChamada, false)),
        new(PerfilMaster, "Master", false, PerfilDePartida.Nenhum, true, PerfisDoSistema.OQueVe(PerfilDePartida.Nenhum, true)),
    ];

    /// <summary>v111: o cadastro juntado em outro (o que sai → o que fica).</summary>
    internal Dictionary<Guid, Guid> Juntados { get; } = [];

    /// <summary>v111: os pares que o Master disse serem pessoas diferentes (o aviso não volta).</summary>
    internal HashSet<(Guid, Guid)> Diferentes { get; } = [];

    internal bool Semeada { get; set; }
}

/// <summary>O contrato da Equipe na prévia: os profissionais vêm de <see cref="IProfissionaisDaClinica"/> da prévia.</summary>
public sealed class ProfissionalCompletoDaPrevia(EquipeDaPrevia e, IProfissionaisDaClinica profissionais, IUsuarioAtual usuario, IServiceProvider servicos) : IProfissionalCompletoNaTela
{
    private bool Master => usuario.Pode(PermissoesDoAcesso.Gerenciar);

    public async Task<IReadOnlyList<MembroDaEquipe>> EquipeAsync(bool incluirInativos, CancellationToken ct = default)
    {
        var lista = await ListaAsync(incluirInativos, ct);
        lock (e.Trava)
        {
            var pessoas = lista.Select(p =>
            {
                var u = e.Ligados.TryGetValue(p.ProfissionalId, out var uid) ? e.Usuarios.FirstOrDefault(x => x.Id == uid) : default;
                var apoio = string.Join(" · ", new[] { $"{p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
                return new MembroDaEquipe(p.ProfissionalId, u.Id == Guid.Empty ? null : u.Id, p.Nome, apoio, Master && u.Id != Guid.Empty ? u.Email : null,
                    Master && u.Id != Guid.Empty ? NomeDoPerfil(u.Perfil) : null, p.Ativo, p.Ativo ? Falta(p.ProfissionalId) : null);
            }).ToList();
            if (Master)
            {
                var ligados = e.Ligados.Values.ToHashSet();
                pessoas.AddRange(e.Usuarios.Where(u => !ligados.Contains(u.Id) && (incluirInativos || u.Ativo))
                    .Select(u => new MembroDaEquipe(null, u.Id, u.Nome, u.Email, u.Email, NomeDoPerfil(u.Perfil), u.Ativo, null)));
            }

            return pessoas.OrderByDescending(p => p.Ativo).ThenBy(p => p.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList();
        }
    }

    public async Task<ProfissionalParaEditar?> LerAsync(Guid profissionalId, CancellationToken ct = default)
    {
        var p = (await ListaAsync(true, ct)).FirstOrDefault(x => x.ProfissionalId == profissionalId);
        if (p is null) return null;
        lock (e.Trava)
        {
            var u = e.Ligados.TryGetValue(p.ProfissionalId, out var uid) ? e.Usuarios.FirstOrDefault(x => x.Id == uid) : default;
            return new ProfissionalParaEditar(p.ProfissionalId, new DadosDoProfissional(p.Nome, p.Conselho, p.NumeroNoConselho, p.UfDoConselho, p.Cbo, p.Especialidade, p.ContraparteId),
                p.Ativo, e.Agendas.GetValueOrDefault(p.ProfissionalId), u.Id == Guid.Empty ? null : u.Id, u.Id == Guid.Empty ? null : u.Nome, Falta(p.ProfissionalId));
        }
    }

    public async Task<IReadOnlyList<GradeParaCopiar>> GradesParaCopiarAsync(CancellationToken ct = default)
    {
        var lista = await ListaAsync(false, ct);
        lock (e.Trava)
        {
            return lista.Where(p => e.Agendas.ContainsKey(p.ProfissionalId))
                .Select(p => new GradeParaCopiar(p.ProfissionalId, p.Nome, p.Especialidade, p.Cbo, e.Agendas[p.ProfissionalId])).ToList();
        }
    }

    public async Task<OpcoesDoAcesso?> OpcoesDoAcessoAsync(CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (!Master) return null;
        lock (e.Trava)
        {
            var ligados = e.Ligados.Values.ToHashSet();
            return new OpcoesDoAcesso(EquipeDaPrevia.Perfis,
                e.Usuarios.Where(u => u.Ativo && !ligados.Contains(u.Id) && u.Perfil != EquipeDaPrevia.PerfilFinanceiro).Select(u => new UsuarioParaLigar(u.Id, u.Nome, null)).ToList());
        }
    }

    public async Task<(ResultadoDaAcao Acao, AcessoCriado? Criado)> CriarAcessoAsync(string nome, string? email, Guid? perfilId, CancellationToken ct = default)
    {
        await Espera.Curta(ct);
        if (!Master) return (ResultadoDaAcao.Recusado(ServicoDoProfissionalCompleto.FraseSemAcesso), null);
        if (string.IsNullOrWhiteSpace(nome)) return (ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Nome"] = "Escreva o nome da pessoa." }), null);
        var normalizado = CDML.Dominio.Acesso.Usuario.NormalizarEmail(email ?? string.Empty);
        if (!normalizado.Contains('@', StringComparison.Ordinal) || normalizado.Length < 6)
            return (ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Email"] = "Escreva um e-mail válido, como nome@clinica.com.br." }), null);
        if (perfilId is not { } perfil) return (ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Perfil"] = "Escolha o que a pessoa faz." }), null);
        lock (e.Trava)
        {
            if (e.Usuarios.Any(u => u.Email == normalizado))
                return (ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Email"] = "Já existe um usuário com esse e-mail." }), null);
        }

        var (ok, frase, senha) = await CriarDeVerdadeAsync(nome.Trim(), normalizado, perfil, ct);
        if (!ok) return (ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Email"] = frase ?? "O acesso não foi criado." }), null);
        lock (e.Trava)
        {
            var id = Guid.NewGuid();
            e.Usuarios.Add((id, nome.Trim(), normalizado, perfil, true));
            return (ResultadoDaAcao.Feito($"Acesso criado para {nome.Trim()}."), new AcessoCriado(nome.Trim(), normalizado, senha ?? "Previa-Senha-" + id.ToString("N")[..6]));
        }
    }

    public async Task<CadastroDoProfissionalGravado> SalvarAsync(DadosDoProfissionalCompleto dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        // Nada pela metade: confere a agenda e o acesso ANTES de gravar quem é.
        if (dados.Agenda is { } g && RegrasDoProfissionalCompleto.Previa(g.DuracaoEmMinutos, g.Turnos).Erro is { } erroDaGrade)
            return Recusa("agenda", g.DuracaoEmMinutos is < 5 or > 240 || g.DuracaoEmMinutos % 5 != 0 ? "duracao" : "turnos", erroDaGrade);
        string? email = null;
        if (dados.Acesso is { Como: ComoDarAcesso.CriarAgora } novo)
        {
            if (!Master) return Recusa("acesso", "email", ServicoDoProfissionalCompleto.FraseSemAcesso);
            email = CDML.Dominio.Acesso.Usuario.NormalizarEmail(novo.Email ?? string.Empty);
            if (!email.Contains('@', StringComparison.Ordinal) || email.Length < 6) return Recusa("acesso", "email", "Escreva um e-mail válido, como nome@clinica.com.br.");
            lock (e.Trava)
                if (e.Usuarios.Any(u => u.Email == email)) return Recusa("acesso", "email", "Já existe um usuário com esse e-mail.");
            if (novo.PerfilId is null) return Recusa("acesso", "perfil", "Escolha o perfil do acesso.");
        }
        else if (dados.Acesso is { Como: ComoDarAcesso.UsuarioExistente, UsuarioId: null })
        {
            return Recusa("acesso", "usuario", "Escolha o usuário que é este profissional.");
        }

        // v111, como no motor: o parecido só entra se quem cadastra disse que é outra pessoa.
        List<Guid> parecidos = [];
        if (dados.ProfissionalId is null)
        {
            var existentes = await ListaAsync(true, ct);
            lock (e.Trava)
            {
                var achados = existentes.Where(x => !e.Juntados.ContainsKey(x.ProfissionalId) && CDML.Dominio.Faturamento.ProfissionaisParecidos.Comparar(dados.Quem.Nome, dados.Quem.Conselho,
                    dados.Quem.NumeroNoConselho, dados.Quem.UfDoConselho, x.Nome, x.Conselho, x.NumeroNoConselho, x.UfDoConselho) == CDML.Dominio.Faturamento.SemelhancaDeProfissional.Parecido).ToList();
                if (achados.FirstOrDefault(x => dados.NaoEOMesmoQue?.Contains(x.ProfissionalId) != true) is { } parecido)
                    return Recusa("quem", "nome", $"Já existe um cadastro parecido: {parecido.Nome} ({parecido.Conselho} {parecido.NumeroNoConselho}/{parecido.UfDoConselho}). Use esse cadastro ou diga que é outra pessoa.");
                parecidos = achados.Select(x => x.ProfissionalId).ToList();
            }
        }

        var r = await profissionais.SalvarAsync(dados.ProfissionalId, dados.Quem, ct);
        if (!r.Ok) return new(r, null, PassoDoProfissional.QuemE);
        var id = dados.ProfissionalId ?? (await ListaAsync(true, ct)).First(p => p.NumeroNoConselho == dados.Quem.NumeroNoConselho.Trim()
            && string.Equals(p.Conselho, dados.Quem.Conselho.Trim(), StringComparison.OrdinalIgnoreCase)).ProfissionalId;
        string? senha = null;
        if (dados.Acesso is { Como: ComoDarAcesso.CriarAgora } novoAcesso && email is not null)
        {
            var (ok, frase, real) = await CriarDeVerdadeAsync(dados.Quem.Nome.Trim(), email, novoAcesso.PerfilId ?? EquipeDaPrevia.PerfilConsultorio, ct);
            if (!ok) return Recusa("acesso", "email", frase ?? "O acesso não foi criado.");
            senha = real;
        }

        lock (e.Trava)
        {
            parecidos.ForEach(x => e.Diferentes.Add(ProfissionaisDuplicadosDaPrevia.Par(id, x)));
            if (dados.Agenda is { } agenda) e.Agendas[id] = agenda;
            if (dados.Acesso is { Como: ComoDarAcesso.CriarAgora } a && email is not null)
            {
                var uid = Guid.NewGuid();
                e.Usuarios.Add((uid, dados.Quem.Nome.Trim(), email, a.PerfilId ?? EquipeDaPrevia.PerfilConsultorio, true));
                e.Ligados[id] = uid;
                senha ??= "Previa-Senha-" + uid.ToString("N")[..6];
            }
            else if (dados.Acesso is { Como: ComoDarAcesso.UsuarioExistente, UsuarioId: { } existente })
            {
                e.Ligados[id] = existente;
            }

            if (e.Ligados.ContainsKey(id)) e.SemAcessoDeProposito.Remove(id);
            else if (dados.ProfissionalId is null && dados.SemAcessoDeProposito) e.SemAcessoDeProposito.Add(id);

            if (dados.Valores is { } v)
            {
                if (v.PrecoDaConsulta is > 0) e.ComPreco.Add(id);
                if (v.TipoDoRepasse is not null && v.ValorDoRepasse is > 0) e.ComRepasse.Add(id);
            }

            var gravado = new ProfissionalCompletoGravado(id, dados.Quem.Nome.Trim(), email, senha, Falta(id));
            return new(ResultadoDaAcao.Feito(dados.ProfissionalId is null ? $"{gravado.Nome} cadastrado." : $"{gravado.Nome}: cadastro salvo.", id), gravado, null);
        }
    }

    /// <summary>
    /// O acesso de verdade: na prévia, os usuários são os do banco da prévia (a mesma tela de Usuários e acessos), então quem ganha
    /// acesso aqui entra de verdade (o robô faz o primeiro acesso com a senha provisória). Sem a entrada registrada (bUnit), fica só na memória.
    /// </summary>
    private async Task<(bool Ok, string? Frase, string? Senha)> CriarDeVerdadeAsync(string nome, string email, Guid perfilDaPrevia, CancellationToken ct)
    {
        if (servicos.GetService(typeof(CDML.Web.Entrada.Sessao.EscopoDeOperacao)) is not CDML.Web.Entrada.Sessao.EscopoDeOperacao operacao) return (true, null, null);
        await using var escopo = operacao.Abrir();
        var acessos = escopo.ServiceProvider.GetRequiredService<ServicoDeUsuarios>();
        var nomeDoPerfil = EquipeDaPrevia.Perfis.First(p => p.PerfilId == perfilDaPrevia).Nome;
        var perfil = (await acessos.PerfisAsync(ct)).FirstOrDefault(p => string.Equals(p.Nome, nomeDoPerfil, StringComparison.OrdinalIgnoreCase)
            || (nomeDoPerfil == "Consultório" && p.Partida == PerfilDePartida.Profissional));
        if (perfil is null) return (true, null, null);
        var r = await acessos.CriarAsync(nome, email, perfil.Id, ct);
        return (r.Ok, r.Frase, r.SegredoParaMostrarUmaVez);
    }

    private static CadastroDoProfissionalGravado Recusa(string passo, string campo, string frase) =>
        CDML.Web.Ligacoes.ProfissionalCompletoSobreOMotor.Recusa(frase, $"{passo}/{campo}", []);

    private FaltaNoProfissional Falta(Guid id) =>
        RegrasDoProfissionalCompleto.Falta(e.Ligados.ContainsKey(id) || e.SemAcessoDeProposito.Contains(id), e.ComPreco.Contains(id), e.ComRepasse.Contains(id));

    private static string NomeDoPerfil(Guid perfil) => EquipeDaPrevia.Perfis.FirstOrDefault(p => p.PerfilId == perfil)?.Nome ?? "—";

    /// <summary>Os profissionais da prévia; na primeira leitura, a Dra. Helena ganha grade, acesso, preço e repasse (o exemplo completo).</summary>
    private async Task<IReadOnlyList<ItemDeProfissional>> ListaAsync(bool inativos, CancellationToken ct)
    {
        var lista = await profissionais.ListarAsync(true, ct);
        lock (e.Trava)
        {
            if (!e.Semeada)
            {
                e.Semeada = true;
                if (lista.FirstOrDefault(p => p.Nome.Contains("Helena", StringComparison.Ordinal)) is { } helena)
                {
                    e.Agendas[helena.ProfissionalId] = new AgendaInformada(30, RegrasDoProfissionalCompleto.ManhaETarde());
                    e.Ligados[helena.ProfissionalId] = e.Usuarios.First(u => u.Nome == "Helena Prado").Id;
                    e.ComPreco.Add(helena.ProfissionalId);
                    e.ComRepasse.Add(helena.ProfissionalId);
                }

                if (lista.FirstOrDefault(p => p.Nome.Contains("Rafael", StringComparison.Ordinal)) is { } rafael)
                {
                    e.Agendas[rafael.ProfissionalId] = new AgendaInformada(20, [new TurnoInformado(DayOfWeek.Tuesday, new TimeOnly(13, 0), new TimeOnly(18, 0)),
                        new TurnoInformado(DayOfWeek.Thursday, new TimeOnly(13, 0), new TimeOnly(18, 0))]);
                    e.ComPreco.Add(rafael.ProfissionalId);
                }
            }
        }

        return lista.Where(p => inativos || p.Ativo).ToList();
    }
}
