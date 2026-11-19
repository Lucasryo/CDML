using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// Recados, retornos devidos e documentos para entregar (docs/decisoes/recepcao-recados-retornos-documentos.md). As regras
/// moram no domínio (<see cref="Recado"/>, <see cref="RegrasDosRecados"/>, <see cref="RetornoDevido"/>, <see cref="RegrasDoRetorno"/>,
/// <see cref="DocumentoParaEntregar"/>, <see cref="RegrasDosDocumentos"/>); aqui se confere quem pode, se lê o que a regra precisa e
/// se grava com a trilha no mesmo salvamento. A trilha nunca leva o assunto nem o texto do recado (LGPD).
/// </summary>
public sealed partial class ServicoDasPendencias(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDasPendencias
{
    /// <summary>Quantos dias o recado resolvido continua na lista (depois, só na trilha).</summary>
    public const int DiasDosResolvidos = 7;

    // ───────────── Quem é quem ─────────────

    private Guid? _meuProfissional;
    private bool _profissionalLido;

    /// <summary>O profissional ligado ao usuário que entrou (pela agenda dele); nulo se não há vínculo ou se ele não atende.</summary>
    private async Task<Guid?> MeuProfissionalAsync(CancellationToken ct)
    {
        if (_profissionalLido) return _meuProfissional;
        // Só quem tem a permissão da própria agenda (o perfil de quem atende) recebe pelo vínculo: a recepcionista ligada por
        // engano a uma agenda não passa a ler o recado de saúde do profissional.
        // Segurança: a gestão (Master e Gerente) nunca é "o profissional", nem com ligação antiga gravada (GestaoNaoAssina).
        _meuProfissional = Usuario.Id is { } id && Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda)
                           && !await Dados.ExisteAsync(CDML.Aplicacao.Acesso.GestaoNaoAssina.UsuariosDaGestao(Dados).Where(g => g == id), ct).ConfigureAwait(false)
            ? await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId == id).Select(a => (Guid?)a.Id), ct).ConfigureAwait(false)
            : null;
        _profissionalLido = true;
        return _meuProfissional;
    }

    /// <summary>As áreas pelas quais quem entrou recebe recado, pelas permissões dele.</summary>
    private AreasDoRecado MinhasAreas()
    {
        var areas = AreasDoRecado.Nenhuma;
        if (Usuario.Pode(PermissoesDasPendencias.Recados)) areas |= AreasDoRecado.Recepcao;
        if (Usuario.Pode(PermissoesDasPendencias.DaGerencia)) areas |= AreasDoRecado.Gerencia;
        if (Usuario.Pode(PermissoesDasPendencias.ResponderOsMeus) && Usuario.Pode(PermissoesDoFaturamento.Ver)) areas |= AreasDoRecado.Faturamento;
        if (Usuario.Pode(PermissoesDasPendencias.ResponderOsMeus) && Usuario.Pode(PermissoesDoFinanceiro.Ver)) areas |= AreasDoRecado.Financeiro;
        return areas;
    }

    private bool PodeResponderAlgum => Usuario.Pode(PermissoesDasPendencias.Recados) || Usuario.Pode(PermissoesDasPendencias.ResponderOsMeus)
        || Usuario.Pode(PermissoesDasPendencias.DaGerencia) || Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda);

    /// <summary>A permissão com que o ato de quem recebe passa pela porta (a conferência fina é se o recado é para ele).</summary>
    private string PermissaoDeQuemRecebe() =>
        new[] { PermissoesDasPendencias.Recados, PermissoesDasPendencias.ResponderOsMeus, PermissoesDasPendencias.DaGerencia, PermissoesDaRecepcao.VerPropriaAgenda }
            .FirstOrDefault(Usuario.Pode) ?? PermissoesDasPendencias.ResponderOsMeus;

    private async Task<Dictionary<Guid, (string Nome, string? Telefone)>> PessoasAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];
        var pessoas = await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => lista.Contains(c.Id)).Select(c => new { c.Id, c.Nome, c.Telefone }), ct).ConfigureAwait(false);
        var sociais = await Dados.ListarAsync(Dados.Ler<Paciente>().Where(p => lista.Contains(p.Id)).Select(p => new { p.Id, p.NomeSocial }), ct).ConfigureAwait(false);
        var social = sociais.ToDictionary(s => s.Id, s => s.NomeSocial);
        return pessoas.ToDictionary(p => p.Id, p => (Paciente.NomeParaChamar(p.Nome, social.GetValueOrDefault(p.Id)), p.Telefone));
    }

    private async Task<Dictionary<Guid, (string Nome, string? Especialidade)>> ProfissionaisPorIdAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome, p.Especialidade }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => (p.Nome, p.Especialidade));

    public async Task<IReadOnlyList<ProfissionalDestinatario>> ProfissionaisAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDasPendencias.Recados) && !Usuario.Pode(PermissoesDasPendencias.Documentos) && !Usuario.Pode(PermissoesDasPendencias.RetornosDevidos)
            && !Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda))
        {
            ExigirLeitura(PermissoesDasPendencias.Recados);
        }

        var lista = await Dados.ListarAsync(
            from p in Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo)
            join a in Dados.Ler<AgendaDoProfissional>() on p.Id equals a.Id into agendas
            from a in agendas.DefaultIfEmpty()
            select new { p.Id, p.Nome, p.Especialidade, TemUsuario = a != null && a.UsuarioId != null }, ct).ConfigureAwait(false);
        return lista.OrderBy(p => p.Nome, StringComparer.Create(PtBr, true)).Select(p => new ProfissionalDestinatario(p.Id, p.Nome, p.Especialidade, p.TemUsuario)).ToList();
    }

    // ───────────── Recados ─────────────

    public async Task<IReadOnlyList<RecadoNaTela>> RecadosAsync(bool soOsMeus, CancellationToken ct = default)
    {
        if (!soOsMeus) ExigirLeitura(PermissoesDasPendencias.Recados);
        else if (!PodeResponderAlgum) ExigirLeitura(PermissoesDasPendencias.ResponderOsMeus);
        var desde = Agora.AddDays(-DiasDosResolvidos);
        var recados = await Dados.ListarAsync(Dados.Ler<Recado>().Where(r => r.Situacao != SituacaoDoRecado.Resolvido || r.ResolvidoEm >= desde), ct).ConfigureAwait(false);
        return await NaTelaAsync(recados, soOsMeus, ct).ConfigureAwait(false);
    }

    public async Task<ListaFiltrada<RecadoNaTela>> RecadosAsync(bool soOsMeus, FiltroDosRecados filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var todos = await RecadosAsync(soOsMeus, ct).ConfigureAwait(false);
        var hoje = Hoje;
        var offset = Agora.Offset;
        return ListaFiltrada.De(todos.ToList(), r => filtro.Aceita(r, hoje, em => DateOnly.FromDateTime(em.ToOffset(offset).DateTime)));
    }

    private async Task<List<RecadoNaTela>> NaTelaAsync(List<Recado> recados, bool soOsMeus, CancellationToken ct)
    {
        var meu = await MeuProfissionalAsync(ct).ConfigureAwait(false);
        var areas = MinhasAreas();
        // "Os meus": o que é para mim ou para a minha área; o recado para a própria recepção fica na tela da recepção.
        var visiveis = recados.Where(r => !soOsMeus || (r.Destino != DestinoDoRecado.Recepcao && RegrasDosRecados.Recebe(r, meu, areas))).ToList();
        if (visiveis.Count == 0) return [];
        var ids = visiveis.Select(r => r.Id).ToList();
        var andamentos = (await Dados.ListarAsync(Dados.Ler<AndamentoDoRecado>().Where(a => ids.Contains(a.RecadoId)), ct).ConfigureAwait(false)).ToLookup(a => a.RecadoId);
        var pessoas = await PessoasAsync(visiveis.Where(r => r.PacienteId is not null).Select(r => r.PacienteId!.Value), ct).ConfigureAwait(false);
        var profissionais = await ProfissionaisPorIdAsync(ct).ConfigureAwait(false);
        return visiveis
            .OrderBy(r => r.Situacao == SituacaoDoRecado.Resolvido)
            .ThenByDescending(r => r.Urgencia)
            .ThenBy(r => r.Prazo)
            .Select(r =>
            {
                var paraMim = RegrasDosRecados.Recebe(r, meu, areas);
                var le = RegrasDosRecados.LeOConteudo(r, Usuario.Id, r.Destino == DestinoDoRecado.Profissional && paraMim);
                var pessoa = r.PacienteId is { } p ? pessoas.GetValueOrDefault(p) : default;
                var deQuem = r.PacienteId is null ? r.DeQuem! : r.DeQuem is { } quem ? $"{quem} (por {pessoa.Nome})" : pessoa.Nome ?? "Paciente";
                var para = r.Destino == DestinoDoRecado.Profissional && r.ProfissionalId is { } pr ? profissionais.GetValueOrDefault(pr).Nome ?? "Profissional" : RegrasDosRecados.Rotulo(r.Destino);
                return new RecadoNaTela(r.Id, r.PacienteId, deQuem, r.Telefone ?? pessoa.Telefone, le ? r.Assunto : RegrasDosRecados.AssuntoReservado, le ? r.Texto : null,
                    r.SobreSaude, !le, r.Destino, r.ProfissionalId, para, r.Urgencia, r.Prazo, RegrasDosRecados.Atrasado(r, Agora), r.Situacao, r.AnotadoEm, r.AnotadoPorNome,
                    paraMim, r.Desfecho, r.ResolvidoEm,
                    andamentos[r.Id].OrderBy(a => a.Em).Select(a => new AndamentoDoRecadoNaTela(a.Tipo, a.Texto, a.Meio, a.Em, a.PorNome)).ToList());
            })
            .ToList();
    }

    public Task<Resultado<Guid>> AnotarRecadoAsync(DadosDoRecado dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.Recados, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (dados.PacienteId is { } paciente)
            {
                await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == paciente && c.Tipo == TipoDeContraparte.Paciente),
                    "Paciente não encontrado: busque de novo.", "paciente", ct).ConfigureAwait(false);
            }

            string para = RegrasDosRecados.Rotulo(dados.Destino);
            if (dados.Destino == DestinoDoRecado.Profissional && dados.ProfissionalId is { } prof)
            {
                para = (await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == prof && p.Ativo), "Escolha um profissional ativo.", "profissional", ct)
                    .ConfigureAwait(false)).Nome;
            }

            var r = Recado.Anotar(dados, Autor, Agora);
            Dados.Adicionar(r);
            Auditar("recepcao.recado", nameof(Recado), r.Id,
                $"Recado anotado para {para}{(r.Urgencia == UrgenciaDoRecado.Urgente ? " (urgente)" : string.Empty)}{(r.SobreSaude ? ", assunto de saúde" : string.Empty)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return r.Id;
        }, ct);

    public Task<Resultado> ResponderRecadoAsync(Guid recadoId, string? resposta, CancellationToken ct = default) =>
        ExecutarAsync(PermissaoDeQuemRecebe(), async () =>
        {
            var r = await RecadoParaMimAsync(recadoId, ct).ConfigureAwait(false);
            Dados.Adicionar(r.Responder(resposta, Autor, Agora));
            Auditar("recepcao.recado-respondido", nameof(Recado), r.Id, "Recado respondido: volta para a recepção dar o retorno");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarRetornoDoRecadoAsync(Guid recadoId, MeioDeContato meio, bool falou, string? resumo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.Recados, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<Recado>().Where(x => x.Id == recadoId), "Recado não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            Dados.Adicionar(r.RegistrarRetorno(meio, falou, resumo, Autor, Agora));
            if (r.PacienteId is { } paciente)
            {
                // O contato também vai para a ficha; o recado de saúde não leva o assunto para lá.
                var texto = $"Retorno de recado{(r.SobreSaude ? string.Empty : $" ({r.Assunto})")}: {(falou ? "falou com a pessoa" : "não conseguiu falar")}";
                Dados.Adicionar(ContatoComPaciente.Registrar(paciente, meio, texto.Length > ContatoComPaciente.ResumoMaximo ? texto[..ContatoComPaciente.ResumoMaximo] : texto, Autor, Agora));
            }

            Auditar("recepcao.recado-retorno", nameof(Recado), r.Id, falou ? "Retorno dado a quem ligou; recado resolvido" : "Tentou dar o retorno e não conseguiu falar");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> ResolverRecadoAsync(Guid recadoId, string? desfecho, CancellationToken ct = default) =>
        ExecutarAsync(PermissaoDeQuemRecebe(), async () =>
        {
            var r = Usuario.Pode(PermissoesDasPendencias.Recados)
                ? await ObterAsync(Dados.Consultar<Recado>().Where(x => x.Id == recadoId), "Recado não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false)
                : await RecadoParaMimAsync(recadoId, ct).ConfigureAwait(false);
            Dados.Adicionar(r.Resolver(desfecho, Autor, Agora));
            Auditar("recepcao.recado-resolvido", nameof(Recado), r.Id, "Recado resolvido");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<Recado> RecadoParaMimAsync(Guid recadoId, CancellationToken ct)
    {
        var r = await ObterAsync(Dados.Consultar<Recado>().Where(x => x.Id == recadoId), "Recado não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
        var meu = await MeuProfissionalAsync(ct).ConfigureAwait(false);
        return RegrasDosRecados.Recebe(r, meu, MinhasAreas()) ? r : throw new SemPermissaoException("Este recado não é para você.");
    }

    // ───────────── Avisos e o que é de um paciente ─────────────

    public async Task<AvisosDasPendencias> AvisosAsync(CancellationToken ct = default)
    {
        var agora = Agora;
        var meu = await MeuProfissionalAsync(ct).ConfigureAwait(false);
        var areas = MinhasAreas();
        int paraMim = 0, atrasados = 0, paraRetorno = 0, retornos = 0, parados = 0, pedidos = 0;
        if (PodeResponderAlgum || areas != AreasDoRecado.Nenhuma)
        {
            var abertos = await Dados.ListarAsync(Dados.Ler<Recado>().Where(r => r.Situacao != SituacaoDoRecado.Resolvido), ct).ConfigureAwait(false);
            paraMim = abertos.Count(r => r.Situacao == SituacaoDoRecado.Aberto && r.Destino != DestinoDoRecado.Recepcao && RegrasDosRecados.Recebe(r, meu, areas));
            if (Usuario.Pode(PermissoesDasPendencias.Recados))
            {
                atrasados = abertos.Count(r => RegrasDosRecados.Atrasado(r, agora));
                paraRetorno = abertos.Count(r => r.Situacao == SituacaoDoRecado.Respondido || (r.Destino == DestinoDoRecado.Recepcao && r.Situacao == SituacaoDoRecado.Aberto));
            }
        }

        if (Usuario.Pode(PermissoesDasPendencias.RetornosDevidos))
        {
            retornos = (await RetornosLidosAsync(null, ct).ConfigureAwait(false)).Count(r => r.Estado is EstadoDoRetorno.Vencendo);
        }

        if (Usuario.Pode(PermissoesDasPendencias.Documentos))
        {
            var abertos = await Dados.ListarAsync(Dados.Ler<DocumentoParaEntregar>().Where(d => d.Situacao != SituacaoDoDocumento.Entregue && d.Situacao != SituacaoDoDocumento.Cancelado), ct)
                .ConfigureAwait(false);
            parados = abertos.Count(d => RegrasDosDocumentos.Parado(d, Hoje) is not null);
        }

        if (meu is { } p && Usuario.Pode(PermissoesDaRecepcao.VerPropriaAgenda))
        {
            pedidos = await Dados.ContarAsync(Dados.Ler<DocumentoParaEntregar>().Where(d => d.ProfissionalId == p && d.Situacao == SituacaoDoDocumento.PedidoAoProfissional), ct)
                .ConfigureAwait(false);
        }

        return new AvisosDasPendencias(paraMim, atrasados, paraRetorno, retornos, parados, pedidos);
    }

    public async Task<PendenciasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var recados = Usuario.Pode(PermissoesDasPendencias.Recados)
            ? await NaTelaAsync(await Dados.ListarAsync(Dados.Ler<Recado>().Where(r => r.PacienteId == pacienteId && r.Situacao != SituacaoDoRecado.Resolvido), ct).ConfigureAwait(false),
                false, ct).ConfigureAwait(false)
            : [];
        var retornos = Usuario.Pode(PermissoesDasPendencias.RetornosDevidos)
            ? (await RetornosLidosAsync(pacienteId, ct).ConfigureAwait(false)).Where(r => r.Estado is not (EstadoDoRetorno.Marcado or EstadoDoRetorno.Dispensado)).ToList()
            : [];
        var documentos = Usuario.Pode(PermissoesDasPendencias.Documentos)
            ? await DocumentosNaTelaAsync(await Dados.ListarAsync(Dados.Ler<DocumentoParaEntregar>()
                .Where(d => d.PacienteId == pacienteId && d.Situacao != SituacaoDoDocumento.Entregue && d.Situacao != SituacaoDoDocumento.Cancelado), ct).ConfigureAwait(false), ct)
                .ConfigureAwait(false)
            : [];
        return new PendenciasDoPaciente(recados, retornos, documentos);
    }
}
