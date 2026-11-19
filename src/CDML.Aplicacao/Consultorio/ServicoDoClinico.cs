using CDML.Aplicacao.Consultorio.Portas;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Consultorio;

/// <summary>Os atos do núcleo clínico: alergias e problemas, 2ª via e cancelamento de documento. A trilha nunca leva conteúdo clínico.</summary>
public sealed class ServicoDoClinico(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDoClinico
{
    public Task<Resultado<Guid>> AdicionarProblemaAsync(Guid pacienteId, AlergiaOuProblemaInformado informado, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(informado);
            await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId), "Paciente não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            var p = ProblemaDoPaciente.Registrar(pacienteId, informado.Tipo, informado.Descricao, informado.Gravidade, Autor, Agora);
            Dados.Adicionar(p);
            Auditar("consultorio.problema", nameof(Contraparte), pacienteId, informado.Tipo == TipoDeProblema.Alergia ? "Alergia registrada" : "Problema registrado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return p.Id;
        }, ct);

    public Task<Resultado> ResolverProblemaAsync(Guid problemaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var p = await ProblemaAsync(problemaId, ct).ConfigureAwait(false);
            p.Resolver(Autor, Agora);
            Auditar("consultorio.problema-resolvido", nameof(Contraparte), p.PacienteId, p.Tipo == TipoDeProblema.Alergia ? "Alergia marcada como resolvida" : "Problema resolvido");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> MarcarEnganoAsync(Guid problemaId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var p = await ProblemaAsync(problemaId, ct).ConfigureAwait(false);
            p.MarcarEngano(motivo, Autor, Agora);
            Auditar("consultorio.problema-engano", nameof(Contraparte), p.PacienteId, "Item da lista de alergias e problemas registrado por engano", p.MotivoDoEngano);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<SegundaVia>> SegundaViaAsync(Guid documentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.VerProntuario, async () =>
        {
            await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var d = await ObterAsync(Dados.Consultar<DocumentoNaCentralDeDocumentos>().Where(x => x.Id == documentoId), "Documento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);
            d.ContarSegundaVia();
            RegistrarLeitura(d.PacienteId, OndeFoiLido.Documento, d.Id, $"2ª via {d.Titulo} {d.Numero}");
            Auditar("consultorio.segunda-via", nameof(DocumentoNaCentralDeDocumentos), d.Id, $"2ª via do documento {d.Numero} ({d.Codigo})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            var (paciente, _) = await PacienteAsync(d.PacienteId, ct).ConfigureAwait(false);
            return new SegundaVia(ConsultasDoClinico.NaTela(d, paciente), d.Conteudo + "\n\n2ª via · documento nº " + d.Numero + " · código " + d.Codigo);
        }, ct);

    public Task<Resultado> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var d = await ObterAsync(Dados.Consultar<DocumentoNaCentralDeDocumentos>().Where(x => x.Id == documentoId), "Documento não encontrado: recarregue a tela.", null, ct)
                .ConfigureAwait(false);

            // Cancela quem emitiu; a gestão (que vê as leituras do prontuário) também pode, para corrigir o que ficou para trás.
            if (d.EmitidoPorId != Usuario.Id && !Usuario.Pode(PermissoesDoConsultorio.VerLeiturasDoProntuario))
            {
                throw new SemPermissaoException("Só quem emitiu o documento (ou a gestão) cancela.");
            }

            d.Cancelar(motivo, Autor, Agora);
            Auditar("consultorio.documento-cancelado", nameof(DocumentoNaCentralDeDocumentos), d.Id, $"Documento {d.Numero} ({d.Codigo}) cancelado", d.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<ProblemaDoPaciente> ProblemaAsync(Guid id, CancellationToken ct)
    {
        await ExigirProfissionalAsync(ct).ConfigureAwait(false);
        return await ObterAsync(Dados.Consultar<ProblemaDoPaciente>().Where(x => x.Id == id), "Item não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
    }
}

/// <summary>As leituras do núcleo clínico. Ler o prontuário fica registrado (LGPD).</summary>
public sealed class ConsultasDoClinico(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICatalogoDeMedicamentos medicamentos)
    : BaseDoConsultorio(dados, usuario, relogio), IConsultasDoClinico
{
    private const int PeriodoMaximoEmDias = 92;

    public async Task<IReadOnlyList<AlergiaOuProblemaNaTela>> ProblemasAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return [];
        }

        var lista = await Dados.ListarAsync(Dados.Ler<ProblemaDoPaciente>().Where(p => p.PacienteId == pacienteId), ct).ConfigureAwait(false);
        RegistrarLeitura(pacienteId, OndeFoiLido.AlergiasEProblemas, null, "Alergias e problemas");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return lista.OrderBy(p => p.Situacao).ThenBy(p => p.Tipo).ThenByDescending(p => p.RegistradoEm)
            .Select(p => new AlergiaOuProblemaNaTela(p.Id, p.Tipo, p.Descricao, p.Gravidade, p.Situacao, p.RegistradoPorNome, p.RegistradoEm, p.AlteradoPorNome, p.AlteradoEm, p.MotivoDoEngano))
            .ToList();
    }

    public async Task<IReadOnlyList<AlertaDeAlergia>> AlertasDeAlergiaAsync(Guid pacienteId, IReadOnlyList<string> itens, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(itens);
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) || await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is null)
        {
            return [];
        }

        return await AlergiasQueBatemAsync(Dados, pacienteId, itens, ct).ConfigureAwait(false);
    }

    /// <summary>A regra do alerta sobre o banco, num lugar só (a receita e a tela usam esta).</summary>
    public static async Task<IReadOnlyList<AlertaDeAlergia>> AlergiasQueBatemAsync(IDadosDoFinanceiro dados, Guid pacienteId, IReadOnlyList<string> itens, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(itens);
        var alergias = await dados.ListarAsync(dados.Ler<ProblemaDoPaciente>()
            .Where(p => p.PacienteId == pacienteId && p.Tipo == TipoDeProblema.Alergia && p.Situacao == SituacaoDoProblema.Ativo), ct).ConfigureAwait(false);
        return itens.SelectMany((item, i) => alergias.Where(a => RegrasDaAlergia.Bate(item, a.Descricao))
            .Select(a => new AlertaDeAlergia(i, item, a.Id, a.Descricao, a.Gravidade))).ToList();
    }

    public Task<IReadOnlyList<MedicamentoNaBusca>> BuscarMedicamentosAsync(string? termo, int limite = 10, CancellationToken ct = default) =>
        Task.FromResult(Usuario.Pode(PermissoesDoConsultorio.Atender) ? medicamentos.Buscar(termo ?? string.Empty, limite) : (IReadOnlyList<MedicamentoNaBusca>)[]);

    public async Task<IReadOnlyList<DocumentoNaCentral>> DocumentosAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return [];
        }

        var lista = await Dados.ListarAsync(Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(d => d.PacienteId == pacienteId).OrderByDescending(d => d.EmitidoEm), ct)
            .ConfigureAwait(false);
        var (paciente, _) = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
        return lista.Select(d => NaTela(d, paciente)).ToList();
    }

    public async Task<ConferenciaDoDocumento?> ConferirAsync(string? codigo, CancellationToken ct = default)
    {
        if (DocumentoNaCentralDeDocumentos.CodigoLimpo(codigo) is not { } c)
        {
            return null;
        }

        var d = await Dados.PrimeiroAsync(Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(x => x.Codigo == c), ct).ConfigureAwait(false);
        if (d is null)
        {
            return null;
        }

        var nome = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(x => x.Id == d.PacienteId).Select(x => x.Nome), ct).ConfigureAwait(false) ?? string.Empty;
        return new ConferenciaDoDocumento(d.Tipo, d.Titulo, d.Numero, DateOnly.FromDateTime(d.EmitidoEm.DateTime), d.ProfissionalNome,
            DocumentoNaCentralDeDocumentos.Iniciais(nome), d.Situacao, d.CanceladoEm is { } x ? DateOnly.FromDateTime(x.DateTime) : null);
    }

    public async Task<IReadOnlyList<LeituraDoProntuarioNaTela>> LeiturasAsync(FiltroDeLeituras filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeitura(PermissoesDoConsultorio.VerLeiturasDoProntuario);
        if (filtro.Ate < filtro.De || filtro.Ate.DayNumber - filtro.De.DayNumber > PeriodoMaximoEmDias)
        {
            throw new Dominio.Financeiro.RegraVioladaException($"Escolha um período de até {PeriodoMaximoEmDias} dias.", "periodo");
        }

        var de = new DateTimeOffset(filtro.De.ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var ate = new DateTimeOffset(filtro.Ate.AddDays(1).ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var q = Dados.Ler<LeituraDoProntuario>().Where(l => l.Em >= de && l.Em < ate);
        if (filtro.PacienteId is { } p)
        {
            q = q.Where(l => l.PacienteId == p);
        }

        if (filtro.UsuarioId is { } u)
        {
            q = q.Where(l => l.UsuarioId == u);
        }

        var linhas = await Dados.ListarAsync(
            from l in q
            join c in Dados.Ler<Contraparte>() on l.PacienteId equals c.Id
            orderby l.Em descending
            select new { L = l, c.Nome }, ct).ConfigureAwait(false);
        return linhas.Select(x => new LeituraDoProntuarioNaTela(x.L.Id, x.L.Em, x.L.UsuarioId, x.L.UsuarioNome, x.L.PacienteId, x.Nome, x.L.Onde, x.L.Detalhe)).ToList();
    }

    internal static DocumentoNaCentral NaTela(DocumentoNaCentralDeDocumentos d, string paciente) =>
        new(d.Id, d.Tipo, d.Titulo, d.Numero, d.Codigo, d.PacienteId, paciente, d.ProfissionalNome, d.EmitidoEm, d.Situacao, d.CanceladoEm, d.CanceladoPorNome,
            d.MotivoDoCancelamento, d.SegundasVias);
}
