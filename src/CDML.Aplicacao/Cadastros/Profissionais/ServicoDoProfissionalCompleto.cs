using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <summary>
/// O cadastro do profissional completo (rodada v88). Não tem regra própria de gravação: chama os serviços de sempre (cadastro do
/// faturamento, grade da agenda, convite de Usuários e acessos, valores do Financeiro), cada um com a permissão e a auditoria dele,
/// dentro de UMA transação do banco. Um passo recusado desfaz os anteriores: nada fica pela metade (CLAUDE.md, UX 7).
/// </summary>
/// <param name="acessos">O serviço do convite de Usuários e acessos; sem ele (ferramenta de linha de comando), "Criar o acesso agora" recusa.</param>
/// <param name="valores">O passo do Financeiro; sem ele, os valores ficam em Repasses e na Tabela do particular.</param>
public sealed class ServicoDoProfissionalCompleto(
    IDadosDoFinanceiro dados,
    IUsuarioAtual usuario,
    IRelogio relogio,
    IServicoDeCadastrosDoFaturamento cadastros,
    IServicoDaAgenda agenda,
    ITransacaoDoBanco transacao,
    ServicoDeUsuarios? acessos = null,
    IGravacaoDosValoresDoProfissional? valores = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDoProfissionalCompleto
{
    public const string FraseSemAcesso = "Criar o acesso é de quem administra os acessos (o Master), em Usuários e acessos.";

    public async Task<IReadOnlyDictionary<Guid, FaltaNoProfissional>> FaltasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).Select(p => p.Id), ct).ConfigureAwait(false);
        return await FaltasDeAsync(profissionais, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MembroDaEquipe>> EquipeAsync(bool incluirInativos = false, CancellationToken ct = default)
    {
        var master = Usuario.Pode(PermissoesDoAcesso.Gerenciar);
        if (!master) ExigirLeitura(PermissoesDoFaturamento.Ver);
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => incluirInativos || p.Ativo), ct).ConfigureAwait(false);
        var ids = profissionais.Select(p => p.Id).ToList();
        var ligados = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => ids.Contains(a.Id) && a.UsuarioId != null)
            .Select(a => new { a.Id, Usuario = a.UsuarioId!.Value }), ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Usuario);
        var usuarios = await Dados.ListarAsync(
            from u in Dados.Ler<Usuario>()
            join pf in Dados.Ler<Perfil>() on u.PerfilId equals pf.Id
            where incluirInativos || u.Ativo
            select new { u.Id, u.Nome, u.Email, Perfil = pf.Nome, u.Ativo }, ct).ConfigureAwait(false);
        var porId = usuarios.ToDictionary(u => u.Id);
        var faltas = await FaltasDeAsync(profissionais.Where(p => p.Ativo).Select(p => p.Id).ToList(), ct).ConfigureAwait(false);
        var lista = profissionais.Select(p =>
        {
            var u = ligados.TryGetValue(p.Id, out var uid) ? porId.GetValueOrDefault(uid) : null;
            var apoio = string.Join(" · ", new[] { $"{p.Conselho} {p.NumeroNoConselho}/{p.UfDoConselho}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            return new MembroDaEquipe(p.Id, ligados.TryGetValue(p.Id, out var l) ? l : null, p.Nome, apoio, master ? u?.Email : null, master ? u?.Perfil : null, p.Ativo,
                faltas.TryGetValue(p.Id, out var f) ? f : null);
        }).ToList();
        if (master)
        {
            var comProfissional = ligados.Values.ToHashSet();
            lista.AddRange(usuarios.Where(u => !comProfissional.Contains(u.Id)).Select(u => new MembroDaEquipe(null, u.Id, u.Nome, u.Email, u.Email, u.Perfil, u.Ativo, null)));
        }

        var ordem = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true);
        return lista.OrderByDescending(x => x.Ativo).ThenBy(x => x.Nome, ordem).ToList();
    }

    public async Task<ProfissionalParaEditar?> LerAsync(Guid profissionalId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var p = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == profissionalId), ct).ConfigureAwait(false);
        if (p is null) return null;
        var a = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(x => x.Id == profissionalId), ct).ConfigureAwait(false);
        var nome = a?.UsuarioId is { } u ? await Dados.PrimeiroAsync(Dados.Ler<Usuario>().Where(x => x.Id == u).Select(x => x.Nome), ct).ConfigureAwait(false) : null;
        var falta = (await FaltasDeAsync([p.Id], ct).ConfigureAwait(false)).GetValueOrDefault(p.Id);
        return new ProfissionalParaEditar(p.Id, new DadosDoProfissional(p.Nome, p.Conselho, p.NumeroNoConselho, p.UfDoConselho, p.Cbo, p.Especialidade, p.ContraparteId),
            p.Ativo, a is { Turnos.Count: > 0 } ? Informada(a) : null, a?.UsuarioId, nome, falta, []); // v95: sem especialidades ligadas
    }

    public async Task<IReadOnlyList<GradeParaCopiar>> GradesParaCopiarAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var lista = await Dados.ListarAsync(
            from a in Dados.Ler<AgendaDoProfissional>()
            join p in Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo) on a.Id equals p.Id
            select new { Agenda = a, p.Nome, p.Cbo }, ct).ConfigureAwait(false);
        return lista.Where(x => x.Agenda.Turnos.Count > 0)
            .OrderBy(x => x.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
            .Select(x => new GradeParaCopiar(x.Agenda.Id, x.Nome, null, x.Cbo, Informada(x.Agenda))).ToList();
    }

    public async Task<OpcoesDoAcesso?> OpcoesDoAcessoAsync(CancellationToken ct = default)
    {
        if (acessos is null || !Usuario.Pode(PermissoesDoAcesso.Gerenciar)) return null;
        var perfis = (await acessos.PerfisAsync(ct).ConfigureAwait(false))
            .Select(p => new PerfilParaOAcesso(p.Id, p.Nome, p.Partida == PerfilDePartida.Profissional, p.Partida, p.TodasAsPermissoes, p.OQueVe)).ToList();
        var usuarios = await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => u.Ativo).Select(u => new { u.Id, u.Nome }), ct).ConfigureAwait(false);
        var ligados = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId != null).Select(a => a.UsuarioId!.Value), ct).ConfigureAwait(false)).ToHashSet();
        var gestao = (await Dados.ListarAsync(GestaoNaoAssina.UsuariosDaGestao(Dados), ct).ConfigureAwait(false)).ToHashSet();
        var livres = usuarios.Where(u => !ligados.Contains(u.Id) && !gestao.Contains(u.Id))
            .OrderBy(u => u.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true))
            .Select(u => new UsuarioParaLigar(u.Id, u.Nome, null)).ToList();
        return new OpcoesDoAcesso(perfis, livres);
    }

    public async Task<Resultado<AcessoCriado>> CriarAcessoAsync(string nome, string? email, Guid? perfilId, CancellationToken ct = default)
    {
        if (acessos is null || !acessos.PodeGerenciar) return Resultado.Falha<AcessoCriado>(FraseSemAcesso, "email", MotivoDaFalha.SemPermissao);
        if (perfilId is not { } perfil) return Resultado.Falha<AcessoCriado>("Escolha o que a pessoa faz.", "perfil");
        var r = await acessos.CriarAsync(nome, email ?? string.Empty, perfil, ct).ConfigureAwait(false);
        if (!r.Ok)
        {
            var frase = r.Frase ?? "O acesso não foi criado.";
            return Resultado.Falha<AcessoCriado>(frase, frase.Contains("nome", StringComparison.OrdinalIgnoreCase) ? "nome" : "email");
        }

        return Resultado.Ok(new AcessoCriado(nome.Trim(), CDML.Dominio.Acesso.Usuario.NormalizarEmail(email ?? string.Empty), r.SegredoParaMostrarUmaVez));
    }

    public async Task<Resultado<ProfissionalCompletoGravado>> SalvarAsync(DadosDoProfissionalCompleto dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(dados.Quem);
        await using var t = await transacao.AbrirAsync(ct).ConfigureAwait(false);

        // 1. Quem é (o cadastro do faturamento: o que vai na guia).
        Guid id;
        AgendaDoProfissional? agendaAntes = null;
        if (dados.ProfissionalId is { } existente)
        {
            var antes = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == existente), ct).ConfigureAwait(false);
            if (antes is null) return Falhou(PassoDoProfissional.QuemE, Resultado.Falha("Profissional não encontrado: recarregue a tela.", null, MotivoDaFalha.NaoEncontrado));
            if (!MesmoQuem(antes, dados.Quem))
            {
                var r = await cadastros.AlterarProfissionalAsync(existente, dados.Quem, ct).ConfigureAwait(false);
                if (!r.Sucesso) return Falhou(PassoDoProfissional.QuemE, r);
            }

            id = existente;
            agendaAntes = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(x => x.Id == existente), ct).ConfigureAwait(false);
        }
        else
        {
            // v111: o cadastro parecido com um que já existe só entra se quem cadastra disse que é outra pessoa (fica na trilha).
            var outraPessoa = dados.NaoEOMesmoQue ?? [];
            var existentes = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.JuntadoEmId == null), ct).ConfigureAwait(false);
            var parecidos = existentes.Where(x => ProfissionaisParecidos.Comparar(dados.Quem.Nome, dados.Quem.Conselho, dados.Quem.NumeroNoConselho, dados.Quem.UfDoConselho, x)
                == SemelhancaDeProfissional.Parecido).ToList();
            if (parecidos.FirstOrDefault(x => !outraPessoa.Contains(x.Id)) is { } parecido)
            {
                return Falhou(PassoDoProfissional.QuemE, Resultado.Falha(
                    $"Já existe um cadastro parecido: {parecido.Nome} ({ServicoDeProfissionaisDuplicados.Registro(parecido)}). Use esse cadastro ou diga que é outra pessoa.", "nome"));
            }

            var r = await cadastros.CriarProfissionalAsync(dados.Quem, ct).ConfigureAwait(false);
            if (!r.Sucesso) return Falhou(PassoDoProfissional.QuemE, r);
            id = r.Valor;
            if (parecidos.Count > 0 && await Dados.PrimeiroAsync(Dados.Consultar<ProfissionalDaClinica>().Where(x => x.Id == id), ct).ConfigureAwait(false) is { } novo)
            {
                var ids = parecidos.Select(x => x.Id).ToList();
                foreach (var outro in await Dados.ListarAsync(Dados.Consultar<ProfissionalDaClinica>().Where(x => ids.Contains(x.Id)), ct).ConfigureAwait(false))
                {
                    novo.MarcarDiferenteDe(outro.Id);
                    outro.MarcarDiferenteDe(novo.Id);
                    Auditar("profissional.outra-pessoa", nameof(ProfissionalDaClinica), novo.Id,
                        $"{novo.Nome} cadastrado apesar do parecido {outro.Nome} ({ServicoDeProfissionaisDuplicados.Registro(outro)}): é outra pessoa");
                }

                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
        }

        // 2. Acesso: o mesmo serviço do convite de Usuários e acessos (só o Master; senha provisória de 72 h, mostrada uma vez).
        var ligadoAntes = agendaAntes?.UsuarioId;
        var ligar = ligadoAntes;
        string? senha = null, email = null;
        switch (dados.Acesso)
        {
            case { Como: ComoDarAcesso.CriarAgora } acesso:
            {
                if (acessos is null || !acessos.PodeGerenciar)
                    return Falhou(PassoDoProfissional.Acesso, Resultado.Falha(FraseSemAcesso, "email", MotivoDaFalha.SemPermissao));
                if (acesso.PerfilId is not { } perfil) return Falhou(PassoDoProfissional.Acesso, Resultado.Falha("Escolha o perfil do acesso.", "perfil"));
                var r = await acessos.CriarAsync(dados.Quem.Nome, acesso.Email ?? string.Empty, perfil, ct).ConfigureAwait(false);
                if (!r.Ok) return Falhou(PassoDoProfissional.Acesso, Resultado.Falha(r.Frase ?? "O acesso não foi criado.", "email"));
                var normalizado = CDML.Dominio.Acesso.Usuario.NormalizarEmail(acesso.Email ?? string.Empty);
                email = normalizado;
                ligar = await Dados.PrimeiroAsync(Dados.Ler<Usuario>().Where(u => u.Email == normalizado).Select(u => (Guid?)u.Id), ct).ConfigureAwait(false);
                senha = r.SegredoParaMostrarUmaVez;
                break;
            }

            case { Como: ComoDarAcesso.UsuarioExistente } acesso:
                if (acesso.UsuarioId is not { } u) return Falhou(PassoDoProfissional.Acesso, Resultado.Falha("Escolha o usuário que é este profissional.", "usuario"));
                ligar = u;
                break;
        }

        // 3. Agenda (a grade da Agenda) e a ligação do usuário, no mesmo ato da grade quando ela muda.
        if (dados.Agenda is { } grade && !(RegrasDoProfissionalCompleto.MesmaAgenda(grade, agendaAntes) && ligar == ligadoAntes))
        {
            var r = await agenda.DefinirGradeAsync(new DadosDaGrade(id, grade.DuracaoEmMinutos, grade.Turnos, grade.ProcedimentoDaConsulta, ligar), ct).ConfigureAwait(false);
            if (!r.Sucesso) return Falhou(r.Campo == "usuario" ? PassoDoProfissional.Acesso : PassoDoProfissional.Agenda, r);
        }
        else if (ligar != ligadoAntes)
        {
            var r = await agenda.LigarUsuarioAsync(id, ligar, ct).ConfigureAwait(false);
            if (!r.Sucesso) return Falhou(PassoDoProfissional.Acesso, r.Campo is null ? Resultado.Falha(r.Mensagem ?? "A ligação não foi feita.", "usuario", r.Motivo ?? MotivoDaFalha.Regra) : r);
        }

        // F4: a escolha "sem acesso de propósito" fica no cadastro (o selo deixa de cobrar acesso). No novo, vale o que o guia escolheu;
        // no existente, só dar acesso a desfaz (editar sem mexer no acesso não apaga a escolha).
        if (await Dados.PrimeiroAsync(Dados.Consultar<ProfissionalDaClinica>().Where(x => x.Id == id), ct).ConfigureAwait(false) is { } cadastro)
        {
            var semAcesso = ligar is null && (dados.ProfissionalId is null ? dados.SemAcessoDeProposito : cadastro.SemAcessoDeProposito);
            if (cadastro.SemAcessoDeProposito != semAcesso)
            {
                cadastro.DefinirSemAcessoDeProposito(semAcesso);
                Auditar("profissional.sem-acesso", nameof(ProfissionalDaClinica), id,
                    semAcesso ? $"{cadastro.Nome}: cadastrado sem acesso ao sistema, de propósito" : $"{cadastro.Nome}: ganhou acesso ao sistema");
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
        }

        // 4. Valores e repasse (o passo do Financeiro), dentro da mesma transação.
        if (dados.Valores is { } v && valores is not null)
        {
            var r = await valores.GravarAsync(id, dados.Quem.Especialidade, v, ct).ConfigureAwait(false);
            if (!r.Sucesso) return Falhou(PassoDoProfissional.Valores, r);
        }

        await t.ConfirmarAsync(ct).ConfigureAwait(false);
        var falta = (await FaltasDeAsync([id], ct).ConfigureAwait(false)).GetValueOrDefault(id);
        return Resultado.Ok(new ProfissionalCompletoGravado(id, dados.Quem.Nome.Trim(), email, senha, falta));
    }

    /// <summary>O campo leva o passo na frente ("agenda/turnos"): a tela abre o passo e marca o campo.</summary>
    public static string CampoDoPasso(PassoDoProfissional passo, string? campo) => $"{Nome(passo)}/{campo}";

    public static string Nome(PassoDoProfissional passo) => passo switch
    {
        PassoDoProfissional.QuemE => "quem",
        PassoDoProfissional.Agenda => "agenda",
        PassoDoProfissional.Acesso => "acesso",
        _ => "valores",
    };

    private static Resultado<ProfissionalCompletoGravado> Falhou(PassoDoProfissional passo, Resultado r)
    {
        if (r.Erros.Count > 0)
            return Resultado.Falha<ProfissionalCompletoGravado>(r.Erros.Select(e => new ErroDeCampo(CampoDoPasso(passo, e.Campo), e.Frase)).ToList());
        return Resultado.Falha<ProfissionalCompletoGravado>(r.Mensagem ?? "Nada foi gravado.", CampoDoPasso(passo, r.Campo), r.Motivo ?? MotivoDaFalha.Regra);
    }

    private static bool MesmoQuem(ProfissionalDaClinica p, DadosDoProfissional d) =>
        p.Nome == d.Nome.Trim() && string.Equals(p.Conselho, d.Conselho.Trim(), StringComparison.OrdinalIgnoreCase) && p.NumeroNoConselho == d.NumeroNoConselho.Trim()
        && string.Equals(p.UfDoConselho, d.UfDoConselho.Trim(), StringComparison.OrdinalIgnoreCase) && p.Cbo == d.Cbo.Trim()
        && string.Equals(p.Especialidade, string.IsNullOrWhiteSpace(d.Especialidade) ? null : d.Especialidade.Trim(), StringComparison.Ordinal) && p.ContraparteId == d.ContraparteId;

    private static AgendaInformada Informada(AgendaDoProfissional a) =>
        new(a.DuracaoEmMinutos, a.Turnos.Select(t => new TurnoInformado(t.Dia, t.Inicio, t.Fim, t.PausaDe, t.PausaAte)).ToList(), a.ProcedimentoDaConsulta);

    /// <summary>O selo de cada um, numa leitura só por tabela (agendas, preços vigentes, regras de repasse vigentes).</summary>
    private async Task<Dictionary<Guid, FaltaNoProfissional>> FaltasDeAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var hoje = Hoje;
        var agendas = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.VigenteDe <= hoje && (p.VigenteAte == null || p.VigenteAte >= hoje)), ct).ConfigureAwait(false);
        var comRepasse = (await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>()
            .Where(r => ids.Contains(r.ProfissionalId) && r.VigenteDe <= hoje && (r.VigenteAte == null || r.VigenteAte >= hoje)).Select(r => r.ProfissionalId), ct).ConfigureAwait(false)).ToHashSet();
        var semAcesso = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id) && p.SemAcessoDeProposito).Select(p => p.Id), ct)
            .ConfigureAwait(false)).ToHashSet();
        // v95 (dono, 29/11: "Retirar todo vínculo de especialidade"): tem preço quando algum preço do particular vigente serve a ele (o geral,
        // o de um tipo de atendimento ou o só dele), sem olhar especialidade.
        return ids.Distinct().ToDictionary(id => id, id =>
        {
            agendas.TryGetValue(id, out var a);
            var preco = precos.Any(x => x.ConvenioId == null && (x.ProfissionalId == null || x.ProfissionalId == id));
            return RegrasDoProfissionalCompleto.Falta(a?.UsuarioId is not null || semAcesso.Contains(id), preco, comRepasse.Contains(id));
        });
    }
}
