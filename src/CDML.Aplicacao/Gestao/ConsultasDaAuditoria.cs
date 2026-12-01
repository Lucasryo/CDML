using System.Linq.Expressions;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Gestao;

/// <summary>
/// A auditoria (Gestão › Auditoria, dono 25/11/2026): uma linha do tempo só com as três trilhas que o sistema já grava, a das
/// ações (<see cref="RegistroDeAuditoria"/>, de ~60 serviços), a de quem leu o prontuário (<see cref="LeituraDoProntuario"/>) e a de
/// acesso (<see cref="EventoDeAcesso"/>). Cada trilha é filtrada, ordenada e cortada NO BANCO (índice por data em cada uma); a
/// página junta só o topo de cada uma (no máximo página × tamanho linhas por trilha) e corta. Os nomes e o paciente de cada linha
/// vêm depois, só para as linhas da página. O texto sai sem conteúdo clínico (<see cref="RegrasDaAuditoria.TextoSemDadoClinico"/>).
/// </summary>
public sealed class ConsultasDaAuditoria(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IConsultasDaAuditoria
{
    public const int PeriodoMaximoEmDias = 366;
    public const int MaximoNaExportacao = 5000;
    public const int PorPaginaMaximo = 200;

    /// <summary>Até onde se pagina (página × tamanho): mais fundo que isso, o filtro precisa ser mais estreito.</summary>
    public const int ProfundidadeMaxima = 10_000;

    public async Task<PaginaDaAuditoria> ListarAsync(FiltroDaAuditoria filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeitura(PermissoesDaGestao.VerAuditoria);
        var porPagina = Math.Clamp(filtro.PorPagina, 10, PorPaginaMaximo);
        var pagina = Math.Max(1, filtro.Pagina);
        var topo = pagina * porPagina;
        if (topo > ProfundidadeMaxima)
        {
            throw new RegraVioladaException($"A lista vai até {ProfundidadeMaxima:N0} linhas. Estreite o período ou escolha a pessoa, a área ou o paciente.", "pagina");
        }

        var (total, brutas) = await LerAsync(filtro, topo, contar: true, ct).ConfigureAwait(false);
        var daPagina = brutas.Skip((pagina - 1) * porPagina).Take(porPagina).ToList();
        return new PaginaDaAuditoria(await CompletarAsync(daPagina, ct).ConfigureAwait(false), total, pagina, porPagina);
    }

    public async Task<IReadOnlyList<LinhaDaAuditoria>> ExportarAsync(FiltroDaAuditoria filtro, string formato, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeitura(PermissoesDaGestao.VerAuditoria);
        var (_, brutas) = await LerAsync(filtro, MaximoNaExportacao, contar: false, ct).ConfigureAwait(false);
        var linhas = await CompletarAsync(brutas.Take(MaximoNaExportacao).ToList(), ct).ConfigureAwait(false);

        // Exportar a auditoria também fica na trilha: quem, quando, em que formato e com qual recorte.
        var recorte = new List<string> { $"{filtro.De:dd/MM/yyyy} a {filtro.Ate:dd/MM/yyyy}" };
        if (filtro.Area is { } a) recorte.Add(RegrasDaAuditoria.Rotulo(a));
        if (filtro.UsuarioId is not null) recorte.Add("uma pessoa");
        if (filtro.PacienteId is not null) recorte.Add("um paciente");
        if (!string.IsNullOrWhiteSpace(filtro.Busca)) recorte.Add("com busca");
        Auditar("gestao.auditoria-exportada", "Auditoria", null, $"Auditoria exportada em {formato}: {linhas.Count} linhas ({string.Join(", ", recorte)})");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return linhas;
    }

    public async Task<IReadOnlyList<PessoaDaAuditoria>> PessoasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaGestao.VerAuditoria);
        return (await Dados.ListarAsync(Dados.Ler<Usuario>().OrderBy(u => u.Nome).Select(u => new { u.Id, u.Nome, u.Ativo }), ct).ConfigureAwait(false))
            .Select(u => new PessoaDaAuditoria(u.Id, u.Nome, u.Ativo)).ToList();
    }

    public async Task<IReadOnlyList<PessoaDaAuditoria>> PacientesAsync(string termo, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaGestao.VerAuditoria);
        if (string.IsNullOrWhiteSpace(termo) || termo.Trim().Length < 2) return [];
        var padrao = BuscaSemAcento.Padrao(termo.Trim());
        return (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente && Regex.IsMatch(c.Nome, padrao, RegexOptions.IgnoreCase))
                .OrderBy(c => c.Nome).Take(20).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false))
            .Select(c => new PessoaDaAuditoria(c.Id, c.Nome, true)).ToList();
    }

    /// <summary>As três trilhas com o filtro; de cada uma, as <paramref name="topo"/> mais novas; juntas, da mais nova à mais antiga.</summary>
    private async Task<(int Total, List<Bruta> Linhas)> LerAsync(FiltroDaAuditoria filtro, int topo, bool contar, CancellationToken ct)
    {
        if (filtro.Ate < filtro.De || filtro.Ate.DayNumber - filtro.De.DayNumber > PeriodoMaximoEmDias)
        {
            throw new RegraVioladaException($"Escolha um período de até {PeriodoMaximoEmDias} dias, com o início antes do fim.", "periodo");
        }

        var de = new DateTimeOffset(filtro.De.ToDateTime(TimeOnly.MinValue), Agora.Offset).ToUniversalTime();
        var ate = new DateTimeOffset(filtro.Ate.AddDays(1).ToDateTime(TimeOnly.MinValue), Agora.Offset).ToUniversalTime();
        var padrao = string.IsNullOrWhiteSpace(filtro.Busca) ? null : BuscaSemAcento.Padrao(filtro.Busca.Trim());
        var total = 0;
        var linhas = new List<Bruta>();
        // Em sequência (um DbContext só): contar e ler cada trilha.
        foreach (var consulta in Trilhas(filtro, de, ate, padrao))
        {
            if (contar) total += await Dados.ContarAsync(consulta, ct).ConfigureAwait(false);
            linhas.AddRange(await Dados.ListarAsync(consulta.OrderByDescending(b => b.Quando).Take(topo), ct).ConfigureAwait(false));
        }

        return (total, linhas.OrderByDescending(b => b.Quando).ThenBy(b => b.Fonte).ThenByDescending(b => b.Numero).ToList());
    }

    private IEnumerable<IQueryable<Bruta>> Trilhas(FiltroDaAuditoria f, DateTimeOffset de, DateTimeOffset ate, string? padrao)
    {
        var area = f.Area;
        var u = f.UsuarioId;
        var p = f.PacienteId;

        // 1) As ações.
        if (area is not (AreaDaAuditoria.Acesso))
        {
            var q = Dados.Ler<RegistroDeAuditoria>().Where(r => r.Momento >= de && r.Momento < ate);
            if (area is { } a) q = q.Where(DaArea(a));
            if (u is { } usuarioId) q = q.Where(r => r.UsuarioId == usuarioId);
            if (p is { } pacienteId)
            {
                var agendamentos = Dados.Ler<Agendamento>().Where(x => x.PacienteId == pacienteId).Select(x => (Guid?)x.Id);
                var atendimentos = Dados.Ler<AtendimentoClinico>().Where(x => x.PacienteId == pacienteId).Select(x => (Guid?)x.Id);
                var carteirinhas = Dados.Ler<CarteirinhaDoPaciente>().Where(x => x.PacienteId == pacienteId).Select(x => (Guid?)x.Id);
                var pacotes = Dados.Ler<PacoteDoPaciente>().Where(x => x.PacienteId == pacienteId).Select(x => (Guid?)x.Id);
                q = q.Where(r => r.EntidadeId == pacienteId
                    || (r.Entidade == nameof(Agendamento) && agendamentos.Contains(r.EntidadeId))
                    || (r.Entidade == nameof(AtendimentoClinico) && atendimentos.Contains(r.EntidadeId))
                    || (r.Entidade == nameof(CarteirinhaDoPaciente) && carteirinhas.Contains(r.EntidadeId))
                    || (r.Entidade == nameof(PacoteDoPaciente) && pacotes.Contains(r.EntidadeId)));
            }

            if (padrao is not null)
            {
                // O texto das ações que podem dizer algo clínico não entra na busca (só a pessoa e o código).
                var neutras = RegrasDaAuditoria.TextoNeutro.Keys.ToList();
                q = q.Where(r => (!neutras.Contains(r.Acao) && Regex.IsMatch(r.Resumo, padrao, RegexOptions.IgnoreCase))
                    || Regex.IsMatch(r.UsuarioNome, padrao, RegexOptions.IgnoreCase)
                    || (r.Motivo != null && Regex.IsMatch(r.Motivo, padrao, RegexOptions.IgnoreCase)));
            }

            yield return q.Select(r => new Bruta
            {
                Fonte = FonteDaAuditoria.Acao, Numero = r.Id, Quando = r.Momento, UsuarioId = r.UsuarioId, Nome = r.UsuarioNome, Acao = r.Acao, Texto = r.Resumo,
                Entidade = r.Entidade, EntidadeId = r.EntidadeId, Motivo = r.Motivo,
            });
        }

        // 2) As leituras do prontuário.
        if (area is null or AreaDaAuditoria.Prontuario)
        {
            var q = Dados.Ler<LeituraDoProntuario>().Where(l => l.Em >= de && l.Em < ate);
            if (u is { } usuarioId) q = q.Where(l => l.UsuarioId == usuarioId);
            if (p is { } pacienteId) q = q.Where(l => l.PacienteId == pacienteId);
            if (padrao is not null)
            {
                q = q.Where(l => Regex.IsMatch(l.UsuarioNome, padrao, RegexOptions.IgnoreCase) || (l.Detalhe != null && Regex.IsMatch(l.Detalhe, padrao, RegexOptions.IgnoreCase)));
            }

            yield return q.Select(l => new Bruta
            {
                Fonte = FonteDaAuditoria.LeituraDoProntuario, Guid = l.Id, Quando = l.Em, UsuarioId = l.UsuarioId, Nome = l.UsuarioNome, Onde = l.Onde,
                Texto = l.Detalhe, EntidadeId = l.ReferenciaId, PacienteId = l.PacienteId,
            });
        }

        // 3) O acesso: entrar, sair, senha, usuários e perfis. Não tem paciente.
        if (area is null or AreaDaAuditoria.Acesso && p is null)
        {
            var q = Dados.Ler<EventoDeAcesso>().Where(e => e.Quando >= de && e.Quando < ate);
            if (u is { } usuarioId) q = q.Where(e => e.UsuarioId == usuarioId || e.AutorId == usuarioId);
            if (padrao is not null)
            {
                q = q.Where(e => Regex.IsMatch(e.Detalhe, padrao, RegexOptions.IgnoreCase) || Regex.IsMatch(e.Email, padrao, RegexOptions.IgnoreCase));
            }

            yield return q.Select(e => new Bruta
            {
                Fonte = FonteDaAuditoria.Acesso, Numero = e.Id, Quando = e.Quando, UsuarioId = e.AutorId ?? e.UsuarioId, AlvoId = e.UsuarioId, Nome = e.Email,
                Evento = e.Tipo, Texto = e.Detalhe, Origem = e.Origem,
            });
        }
    }

    /// <summary>A área no banco: o começo do código da ação (LIKE 'agenda.%'); estorno em qualquer área; Outros, o que não é de nenhuma.</summary>
    private static Expression<Func<RegistroDeAuditoria, bool>> DaArea(AreaDaAuditoria area)
    {
        var r = Expression.Parameter(typeof(RegistroDeAuditoria), "r");
        var acao = Expression.Property(r, nameof(RegistroDeAuditoria.Acao));
        var comeca = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
        var contem = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;
        Expression Algum(IEnumerable<string> prefixos) => prefixos.Aggregate((Expression)Expression.Constant(false),
            (e, x) => Expression.OrElse(e, Expression.Call(acao, comeca, Expression.Constant(x + "."))));
        var estorno = Expression.Call(acao, contem, Expression.Constant("estorn"));
        Expression corpo = area switch
        {
            AreaDaAuditoria.Estornos => estorno,
            AreaDaAuditoria.Outros => Expression.Not(Expression.OrElse(estorno, Algum(RegrasDaAuditoria.Prefixos.Values.SelectMany(x => x)))),
            _ when RegrasDaAuditoria.Prefixos.TryGetValue(area, out var prefixos) => Expression.AndAlso(Expression.Not(estorno), Algum(prefixos)),
            _ => Expression.Constant(false),
        };
        return Expression.Lambda<Func<RegistroDeAuditoria, bool>>(corpo, r);
    }

    /// <summary>Os nomes (de quem fez, no acesso) e o paciente de cada linha da página, numa leitura por tipo.</summary>
    private async Task<IReadOnlyList<LinhaDaAuditoria>> CompletarAsync(List<Bruta> brutas, CancellationToken ct)
    {
        Guid[] Ids(string entidade) => brutas.Where(b => b.Fonte == FonteDaAuditoria.Acao && b.Entidade == entidade && b.EntidadeId is not null)
            .Select(b => b.EntidadeId!.Value).Distinct().ToArray();
        var pacienteDe = new Dictionary<Guid, Guid>();
        var agendamentos = Ids(nameof(Agendamento));
        if (agendamentos.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => agendamentos.Contains(a.Id)).Select(a => new { a.Id, a.PacienteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.PacienteId;
        }

        var atendimentos = Ids(nameof(AtendimentoClinico));
        if (atendimentos.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<AtendimentoClinico>().Where(a => atendimentos.Contains(a.Id)).Select(a => new { a.Id, a.PacienteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.PacienteId;
        }

        var carteirinhas = Ids(nameof(CarteirinhaDoPaciente));
        if (carteirinhas.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(a => carteirinhas.Contains(a.Id)).Select(a => new { a.Id, a.PacienteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.PacienteId;
        }

        // Documentos profissionais (26/11/2026): "documento.emitido-em-nome" e "documento.cancelado-pelo-assinante" apontam para a central.
        var documentos = Ids(nameof(DocumentoNaCentralDeDocumentos));
        if (documentos.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(a => documentos.Contains(a.Id)).Select(a => new { a.Id, a.PacienteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.PacienteId;
        }

        var pacotes = Ids(nameof(PacoteDoPaciente));
        if (pacotes.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<PacoteDoPaciente>().Where(a => pacotes.Contains(a.Id)).Select(a => new { a.Id, a.PacienteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.PacienteId;
        }

        // F2 (teste de uso do Master, 01/12/2026): o recebimento da conta da paciente (movimento.baixa, na conta) saía com Paciente "—".
        // A conta, o movimento e o recebimento do balcão dizem de quem são; só vira nome quando a contraparte é paciente (o nome
        // abaixo só lê pacientes), então conta de fornecedor continua sem paciente.
        var titulos = Ids(nameof(Titulo));
        if (titulos.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id)).Select(t => new { t.Id, t.ContraparteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.ContraparteId;
        }

        var movimentos = Ids(nameof(Movimento));
        if (movimentos.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => movimentos.Contains(m.Id) && m.ContraparteId != null)
                         .Select(m => new { m.Id, m.ContraparteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.ContraparteId!.Value;
        }

        var recebimentos = Ids(nameof(RecebimentoNoBalcao));
        if (recebimentos.Length > 0)
        {
            foreach (var x in await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => recebimentos.Contains(r.Id)).Select(r => new { r.Id, r.PacienteId }), ct).ConfigureAwait(false))
                pacienteDe[x.Id] = x.PacienteId;
        }

        Guid? PacienteDa(Bruta b) => b.PacienteId ?? (b.EntidadeId is { } id
            ? b.Entidade is nameof(Contraparte) or nameof(Paciente) ? id : pacienteDe.TryGetValue(id, out var p) ? p : null
            : null);
        var candidatos = brutas.Select(PacienteDa).Where(x => x is not null).Select(x => x!.Value).Distinct().ToArray();
        var nomes = candidatos.Length == 0 ? new Dictionary<Guid, string>()
            : (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => candidatos.Contains(c.Id) && c.Tipo == TipoDeContraparte.Paciente).Select(c => new { c.Id, c.Nome }), ct)
                .ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);

        var doAcesso = brutas.Where(b => b.Fonte == FonteDaAuditoria.Acesso).SelectMany(b => new[] { b.UsuarioId, b.AlvoId }).Where(x => x is not null)
            .Select(x => x!.Value).Distinct().ToArray();
        var usuarios = doAcesso.Length == 0 ? new Dictionary<Guid, string>()
            : (await Dados.ListarAsync(Dados.Ler<Usuario>().Where(x => doAcesso.Contains(x.Id)).Select(x => new { x.Id, x.Nome }), ct).ConfigureAwait(false))
                .ToDictionary(x => x.Id, x => x.Nome);

        return brutas.Select(b =>
        {
            var pacienteId = PacienteDa(b) is { } pid && nomes.ContainsKey(pid) ? pid : (Guid?)null;
            var paciente = pacienteId is { } x ? nomes[x] : null;
            switch (b.Fonte)
            {
                case FonteDaAuditoria.LeituraDoProntuario:
                {
                    var texto = RegrasDaAuditoria.Leitura(b.Onde) + (b.Texto is { Length: > 0 } d ? $" · {d}" : string.Empty);
                    return new LinhaDaAuditoria($"L{b.Guid}", b.Fonte, b.Quando, b.Nome ?? "Sem nome", b.UsuarioId, AreaDaAuditoria.Prontuario, "prontuario.leitura", texto,
                        "Prontuário", b.EntidadeId, pacienteId, paciente, null, null, null, null);
                }

                case FonteDaAuditoria.Acesso:
                {
                    var quem = b.UsuarioId is { } q && usuarios.TryGetValue(q, out var nq) ? nq : b.Nome is { Length: > 0 } email ? email : "Sistema";
                    var conta = b.AlvoId is { } alvo && alvo != b.UsuarioId ? usuarios.GetValueOrDefault(alvo) ?? b.Nome : null;
                    var tipo = b.Evento;
                    var texto = RegrasDaAuditoria.Evento(tipo) + (conta is { Length: > 0 } c ? $" · conta de {c}" : string.Empty)
                        + (b.Texto is { Length: > 0 } d ? $" · {d}" : string.Empty);
                    return new LinhaDaAuditoria($"E{b.Numero}", b.Fonte, b.Quando, quem, b.UsuarioId, AreaDaAuditoria.Acesso, $"acesso.{tipo}", texto, "Acesso",
                        b.AlvoId, null, null, null, null, null, b.Origem);
                }

                default:
                {
                    var acao = b.Acao ?? string.Empty;
                    var texto = RegrasDaAuditoria.TextoSemDadoClinico(acao, b.Texto ?? string.Empty);
                    var (antes, depois) = RegrasDaAuditoria.AntesEDepois(texto);
                    return new LinhaDaAuditoria($"A{b.Numero}", b.Fonte, b.Quando, b.Nome ?? "Sem nome", b.UsuarioId, RegrasDaAuditoria.Area(b.Fonte, acao), acao, texto,
                        b.Entidade, b.EntidadeId, pacienteId, paciente, b.Motivo, antes, depois, null);
                }
            }
        }).ToList();
    }

    /// <summary>Uma linha de qualquer trilha, como o banco devolve (a projeção de cada trilha preenche o que tem).</summary>
    private sealed class Bruta
    {
        public FonteDaAuditoria Fonte { get; init; }

        public long Numero { get; init; }

        public Guid Guid { get; init; }

        public DateTimeOffset Quando { get; init; }

        public Guid? UsuarioId { get; init; }

        public Guid? AlvoId { get; init; }

        public string? Nome { get; init; }

        public string? Acao { get; init; }

        public OndeFoiLido Onde { get; init; }

        public TipoDeEventoDeAcesso Evento { get; init; }

        public string? Texto { get; init; }

        public string? Entidade { get; init; }

        public Guid? EntidadeId { get; init; }

        public Guid? PacienteId { get; init; }

        public string? Motivo { get; init; }

        public string? Origem { get; init; }
    }
}
