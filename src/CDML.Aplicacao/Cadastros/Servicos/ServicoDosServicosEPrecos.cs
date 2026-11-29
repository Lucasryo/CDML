using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Servicos;

/// <summary>
/// v93 (dono, 29/11/2026): Serviços e preços. Lê e grava os cadastros de sempre, sem tabela nova: a consulta é a especialidade
/// (<see cref="EspecialidadeDaClinica"/>, preço por Especialidade sem tipo de atendimento); tipo de consulta, exame e sessão são
/// <see cref="TipoDeAtendimentoDaAgenda"/> (preço pelo tipo); o pacote é o <see cref="PacoteDoCatalogo"/>. Os preços são
/// <see cref="PrecoDoParticular"/>, um por coluna (ConvenioId nulo = Particular), com vigência: o novo fecha o anterior na véspera.
/// O preço que vale num atendimento continua saindo de <see cref="TabelaDoParticular.PrecoPara"/>. Nenhum profissional é exigido.
/// </summary>
public sealed class ServicoDosServicosEPrecos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio,
    IServicoDeEspecialidades especialidades, IServicoDaMarcacao marcacao)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicosEPrecos
{
    private const string DoPreco = PermissoesDoParticular.ConfigurarTabelaDoParticular;
    private const string DoCadastro = PermissoesDasEspecialidades.Configurar;

    /// <summary>A duração sugerida do serviço novo (a mesma do importador).</summary>
    public const int DuracaoPadrao = 30;

    /// <summary>A validade sugerida do pacote novo (Chefe, 29/11/2026).</summary>
    public const int ValidadePadraoDoPacote = 90;

    // ───────────── Leitura ─────────────

    private sealed record Cadastro(
        List<ColunaDePreco> Colunas,
        List<EspecialidadeDaClinica> Especialidades,
        List<TipoDeAtendimentoDaAgenda> Tipos,
        List<PacoteDoCatalogo> Pacotes,
        List<PrecoDoParticular> Precos,
        Dictionary<Guid, string> Profissionais);

    private async Task<Cadastro> LerCadastroAsync(bool todosOsPrecos, CancellationToken ct)
    {
        // Leituras em sequência (o mesmo DbContext), nunca em paralelo.
        var convenios = await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Situacao != SituacaoDoConvenio.Encerrado)
            join cp in Dados.Ler<Contraparte>() on cv.ContraparteId equals cp.Id
            orderby cp.Nome
            select new ColunaDePreco(cv.Id, cp.Nome, cv.EhOperadoraAns), ct).ConfigureAwait(false);
        var especialidades = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>(), ct).ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Local != LocalDoAtendimento.EmParceria), ct).ConfigureAwait(false);
        var pacotes = await Dados.ListarAsync(Dados.Ler<PacoteDoCatalogo>(), ct).ConfigureAwait(false);
        var hoje = Hoje;
        var precos = todosOsPrecos
            ? await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>(), ct).ConfigureAwait(false)
            : await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.VigenteDe <= hoje && (p.VigenteAte == null || p.VigenteAte >= hoje)), ct).ConfigureAwait(false);
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false);
        return new Cadastro([new ColunaDePreco(null, "Particular", false), .. convenios], especialidades, tipos, pacotes, precos,
            profissionais.ToDictionary(p => p.Id, p => p.Nome));
    }

    private void ExigirLeituraDaTela()
    {
        if (!Usuario.Pode(DoPreco) && !Usuario.Pode(DoCadastro))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(DoPreco));
        }
    }

    /// <summary>O preço é da linha (sem profissional nem código), com a chave do serviço.</summary>
    private static bool DaLinha(PrecoDoParticular p, ChaveDoServico chave, string? especialidade, bool retorno = false) => chave.Tipo switch
    {
        TipoDeServico.Consulta => p.Tipo == (retorno ? TipoDeAgendamento.Retorno : TipoDeAgendamento.Consulta) && p.TipoDeAtendimentoId == null
            && p.CodigoDoProcedimento == null && EspecialidadeDaClinica.MesmoNome(p.Especialidade, especialidade),
        TipoDeServico.TipoDeConsulta => p.Tipo == TipoDeAgendamento.Consulta && p.TipoDeAtendimentoId == chave.Id && p.CodigoDoProcedimento == null,
        TipoDeServico.Exame => p.Tipo == TipoDeAgendamento.Exame && p.TipoDeAtendimentoId == chave.Id && p.CodigoDoProcedimento == null,
        TipoDeServico.Sessao => p.Tipo == TipoDeAgendamento.Sessao && p.TipoDeAtendimentoId == chave.Id && p.CodigoDoProcedimento == null,
        TipoDeServico.Geral => chave.TipoDoGeral == p.Tipo && p.Especialidade == null && p.TipoDeAtendimentoId == null && p.CodigoDoProcedimento == null,
        _ => false,
    };

    private static List<PrecoNaCelula> Celulas(Cadastro c, IReadOnlyList<PrecoDoParticular> daLinha, DateOnly hoje) =>
        c.Colunas.Select(col =>
        {
            var vigente = daLinha.Where(p => p.ConvenioId == col.ConvenioId && p.ProfissionalId == null && p.VigenteEm(hoje))
                .OrderByDescending(p => p.VigenteDe).FirstOrDefault();
            var excecoes = daLinha.Count(p => p.ConvenioId == col.ConvenioId && p.ProfissionalId != null && p.VigenteEm(hoje));
            return new PrecoNaCelula(col.ConvenioId, vigente?.Valor, vigente?.VigenteDe, excecoes);
        }).ToList();

    /// <summary>O tipo de consulta que dá a duração da consulta da especialidade: o ativo dela sem preço próprio, pelo nome.</summary>
    private static TipoDeAtendimentoDaAgenda? TipoDaConsulta(Cadastro c, string especialidade, HashSet<Guid> comPrecoProprio) =>
        c.Tipos.Where(t => t.Ativo && t.Natureza == TipoDeAgendamento.Consulta && EspecialidadeDaClinica.MesmoNome(t.Especialidade, especialidade)
                && !comPrecoProprio.Contains(t.Id))
            .OrderBy(t => t.Nome, StringComparer.OrdinalIgnoreCase).FirstOrDefault();

    /// <summary>O nome da linha geral de cada tipo.</summary>
    public static string NomeDoGeral(TipoDeAgendamento tipo) => tipo switch
    {
        TipoDeAgendamento.Consulta => "Consulta (qualquer especialidade)",
        TipoDeAgendamento.Retorno => "Retorno (qualquer especialidade)",
        TipoDeAgendamento.Exame => "Exame (qualquer)",
        _ => "Procedimento ou sessão (qualquer)",
    };

    private static IEnumerable<(ChaveDoServico Chave, string Nome)> LinhasGerais(IReadOnlySet<TipoDeAgendamento> comPreco) =>
        new[] { TipoDeAgendamento.Consulta, TipoDeAgendamento.Retorno, TipoDeAgendamento.Exame, TipoDeAgendamento.Sessao }
            .Where(comPreco.Contains).Select(t => (ChaveDoServico.Geral(t), NomeDoGeral(t)));

    /// <summary>Os tipos com preço geral (sem especialidade, atendimento nem código), em qualquer data: a linha não some quando o preço acaba.</summary>
    private async Task<IReadOnlySet<TipoDeAgendamento>> GeraisComPrecoAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.Especialidade == null && p.TipoDeAtendimentoId == null && p.CodigoDoProcedimento == null)
            .Select(p => p.Tipo).Distinct(), ct).ConfigureAwait(false)).ToHashSet();

    public static string FraseDoRetorno(int dias) => dias <= 0 ? "Retorno cobrado" : $"Retorno grátis em {dias} dias";

    private List<ServicoNaLista> Linhas(Cadastro c, HashSet<Guid> tiposDeConsulta, IReadOnlySet<TipoDeAgendamento> geraisComPreco)
    {
        var hoje = Hoje;
        var linhas = new List<ServicoNaLista>();
        foreach (var e in c.Especialidades)
        {
            var chave = new ChaveDoServico(TipoDeServico.Consulta, e.Id);
            var daLinha = c.Precos.Where(p => DaLinha(p, chave, e.Nome)).ToList();
            var tipo = TipoDaConsulta(c, e.Nome, tiposDeConsulta);
            linhas.Add(new ServicoNaLista(chave, e.Nome, e.Nome, tipo?.DuracaoEmMinutos, Celulas(c, daLinha, hoje), e.Ativa, FraseDoRetorno(e.RetornoGratisEmDias)));
        }

        foreach (var t in c.Tipos.Where(t => t.Natureza is TipoDeAgendamento.Exame or TipoDeAgendamento.Sessao || tiposDeConsulta.Contains(t.Id)))
        {
            var tipo = t.Natureza switch
            {
                TipoDeAgendamento.Exame => TipoDeServico.Exame,
                TipoDeAgendamento.Sessao => TipoDeServico.Sessao,
                _ => TipoDeServico.TipoDeConsulta,
            };
            var chave = new ChaveDoServico(tipo, t.Id);
            var daLinha = c.Precos.Where(p => DaLinha(p, chave, null)).ToList();
            linhas.Add(new ServicoNaLista(chave, t.Nome, t.Especialidade, t.DuracaoEmMinutos, Celulas(c, daLinha, hoje), t.Ativo));
        }

        foreach (var (chave, nome) in LinhasGerais(geraisComPreco))
        {
            var daLinha = c.Precos.Where(p => DaLinha(p, chave, null)).ToList();
            linhas.Add(new ServicoNaLista(chave, nome, null, null, Celulas(c, daLinha, hoje), true));
        }

        var nomesDosTipos = c.Tipos.ToDictionary(t => t.Id);
        foreach (var p in c.Pacotes)
        {
            var sessao = p.TipoDeAtendimentoId is { } s ? nomesDosTipos.GetValueOrDefault(s) : null;
            var precos = c.Colunas.Select(col => col.ConvenioId is null
                ? new PrecoNaCelula(null, p.Preco, DateOnly.FromDateTime(p.CriadoEm.Date))
                : new PrecoNaCelula(col.ConvenioId, null, null, Editavel: false)).ToList();
            linhas.Add(new ServicoNaLista(new ChaveDoServico(TipoDeServico.Pacote, p.Id), p.Nome, sessao?.Especialidade, sessao?.DuracaoEmMinutos, precos, p.Ativo,
                Sessoes: p.Sessoes, ValidadeEmDias: p.ValidadeEmDias));
        }

        return linhas;
    }

    private static readonly string[] Pequenas = ["de", "da", "do", "das", "dos", "e", "com", "em"];

    /// <summary>
    /// A busca: cada palavra (sem acento nem caixa; "de", "com"… não contam) aparece no tipo, no nome ou na especialidade, como foi
    /// digitada ou pela raiz da regra de nomes equivalentes ("cardiologista" acha "Cardiologia").
    /// </summary>
    public static bool Achou(ServicoNaLista l, string? busca)
    {
        ArgumentNullException.ThrowIfNull(l);
        var palavras = Plano(busca).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !Pequenas.Contains(p)).ToList();
        if (palavras.Count == 0) return true;
        var texto = Plano($"{RotuloDoTipo(l.Chave.Tipo)} {l.Nome} {l.Especialidade}");
        return palavras.All(p => texto.Contains(p, StringComparison.Ordinal) || (NomesEquivalentes.Chave(p) is { Length: >= 3 } raiz && texto.Contains(raiz, StringComparison.Ordinal)));
    }

    private static string Plano(string? texto) =>
        new(Planilha.SemAcento(texto ?? string.Empty).ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());

    public static string RotuloDoTipo(TipoDeServico tipo) => tipo switch
    {
        TipoDeServico.Geral => "Todo o tipo",
        TipoDeServico.Consulta or TipoDeServico.TipoDeConsulta => "Consulta",
        TipoDeServico.Exame => "Exame",
        TipoDeServico.Sessao => "Procedimento ou sessão",
        _ => "Pacote",
    };

    public async Task<CatalogoDeServicosNaTela> ListarAsync(FiltroDoCatalogo filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeituraDaTela();
        var c = await LerCadastroAsync(todosOsPrecos: false, ct).ConfigureAwait(false);
        var tiposDeConsulta = await TiposDeConsultaComLinhaAsync(c, ct).ConfigureAwait(false);
        var gerais = await GeraisComPrecoAsync(ct).ConfigureAwait(false);
        var achados = Linhas(c, tiposDeConsulta, gerais).Where(l => l.Ativo || filtro.Inativos).Where(l => Achou(l, filtro.Busca)).ToList();
        var contagens = new Dictionary<GrupoDeServicos, int>
        {
            [GrupoDeServicos.Todos] = achados.Count,
            [GrupoDeServicos.Consultas] = achados.Count(l => l.Grupo == GrupoDeServicos.Consultas),
            [GrupoDeServicos.Exames] = achados.Count(l => l.Grupo == GrupoDeServicos.Exames),
            [GrupoDeServicos.Sessoes] = achados.Count(l => l.Grupo == GrupoDeServicos.Sessoes),
            [GrupoDeServicos.Pacotes] = achados.Count(l => l.Grupo == GrupoDeServicos.Pacotes),
        };
        var doGrupo = achados.Where(l => filtro.Grupo == GrupoDeServicos.Todos || l.Grupo == filtro.Grupo)
            .OrderBy(l => l.Grupo).ThenByDescending(l => l.Ativo).ThenBy(l => l.Nome, StringComparer.OrdinalIgnoreCase).ToList();
        var tamanho = Math.Clamp(filtro.TamanhoDaPagina, 10, 200);
        var paginas = Math.Max(1, (int)Math.Ceiling(doGrupo.Count / (double)tamanho));
        var pagina = Math.Clamp(filtro.Pagina, 1, paginas);
        return new CatalogoDeServicosNaTela(c.Colunas, doGrupo.Skip((pagina - 1) * tamanho).Take(tamanho).ToList(), doGrupo.Count, contagens, pagina, tamanho);
    }

    private async Task<HashSet<Guid>> TiposDeConsultaComLinhaAsync(Cadastro c, CancellationToken ct)
    {
        // Preço próprio de tipo de consulta em qualquer data (o histórico também conta: a linha não some quando o preço acaba).
        var comPreco = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>()
            .Where(p => p.Tipo == TipoDeAgendamento.Consulta && p.TipoDeAtendimentoId != null).Select(p => p.TipoDeAtendimentoId!.Value).Distinct(), ct).ConfigureAwait(false);
        var ids = comPreco.ToHashSet();
        return c.Tipos.Where(t => t.Natureza == TipoDeAgendamento.Consulta && (ids.Contains(t.Id) || t.Especialidade is null)).Select(t => t.Id).ToHashSet();
    }

    public async Task<ServicoNaTela?> AbrirAsync(ChaveDoServico chave, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chave);
        ExigirLeituraDaTela();
        var c = await LerCadastroAsync(todosOsPrecos: true, ct).ConfigureAwait(false);
        var hoje = Hoje;
        var colunas = c.Colunas.ToDictionary(x => x.ConvenioId ?? Guid.Empty, x => x.Nome);
        string Coluna(Guid? id) => colunas.GetValueOrDefault(id ?? Guid.Empty) ?? "Convênio encerrado";
        var profissionaisAtivos = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).OrderBy(p => p.Nome)
            .Select(p => new OpcaoDeLista(p.Id, p.Nome, null)), ct).ConfigureAwait(false);

        List<PrecoNoHistorico> Historico(IEnumerable<PrecoDoParticular> precos, bool retorno) =>
            precos.Select(p => new PrecoNoHistorico(p.Id, p.ConvenioId, Coluna(p.ConvenioId), p.ProfissionalId is { } pr ? c.Profissionais.GetValueOrDefault(pr) : null,
                p.Valor, p.VigenteDe, p.VigenteAte, p.CriadoPorNome, p.CriadoEm, retorno)).ToList();

        List<ExcecaoDeProfissional> Excecoes(IEnumerable<PrecoDoParticular> precos) =>
            precos.Where(p => p.ProfissionalId != null && p.VigenteEm(hoje))
                .Select(p => new ExcecaoDeProfissional(p.Id, p.ProfissionalId!.Value, c.Profissionais.GetValueOrDefault(p.ProfissionalId.Value) ?? "Profissional",
                    p.ConvenioId, Coluna(p.ConvenioId), p.Valor, p.VigenteDe))
                .OrderBy(x => x.Profissional, StringComparer.OrdinalIgnoreCase).ToList();

        switch (chave.Tipo)
        {
            case TipoDeServico.Consulta:
            {
                var e = c.Especialidades.FirstOrDefault(x => x.Id == chave.Id);
                if (e is null) return null;
                var daLinha = c.Precos.Where(p => DaLinha(p, chave, e.Nome)).ToList();
                var doRetorno = c.Precos.Where(p => DaLinha(p, chave, e.Nome, retorno: true)).ToList();
                var tiposDeConsulta = await TiposDeConsultaComLinhaAsync(c, ct).ConfigureAwait(false);
                var tipo = TipoDaConsulta(c, e.Nome, tiposDeConsulta);
                IReadOnlyList<Guid>? quemAtende = null;
                if (Usuario.Pode(DoCadastro))
                {
                    quemAtende = (await especialidades.ListarAsync(true, ct).ConfigureAwait(false)).FirstOrDefault(x => x.EspecialidadeId == e.Id)?.QuemAtende;
                }

                return new ServicoNaTela(chave, e.Nome, e.Nome, tipo?.DuracaoEmMinutos, e.Ativa, c.Colunas, Celulas(c, daLinha, hoje),
                    Excecoes(daLinha), [.. Historico(daLinha, false), .. Historico(doRetorno, true)], profissionaisAtivos,
                    RetornoGratisEmDias: e.RetornoGratisEmDias, PrecosDoRetorno: Celulas(c, doRetorno, hoje), TituloDoProfissional: e.TituloDoProfissional,
                    QuemAtende: quemAtende ?? []);
            }
            case TipoDeServico.TipoDeConsulta or TipoDeServico.Exame or TipoDeServico.Sessao:
            {
                var t = c.Tipos.FirstOrDefault(x => x.Id == chave.Id);
                if (t is null || TipoDoServico(t.Natureza) is not { } esperado || (esperado != chave.Tipo && !(esperado == TipoDeServico.TipoDeConsulta && chave.Tipo == TipoDeServico.TipoDeConsulta)))
                {
                    return null;
                }

                var daLinha = c.Precos.Where(p => DaLinha(p, chave, null)).ToList();
                return new ServicoNaTela(chave, t.Nome, t.Especialidade, t.DuracaoEmMinutos, t.Ativo, c.Colunas, Celulas(c, daLinha, hoje),
                    Excecoes(daLinha), Historico(daLinha, false), profissionaisAtivos,
                    CodigoDoProcedimento: t.CodigoDoProcedimento, InstrucoesDePreparo: t.InstrucoesDePreparo, Mapa: MapaDe(t));
            }
            case TipoDeServico.Geral:
            {
                if (chave.TipoDoGeral is not { } tipoGeral) return null;
                var daLinha = c.Precos.Where(p => DaLinha(p, chave, null)).ToList();
                return new ServicoNaTela(chave, NomeDoGeral(tipoGeral), null, null, true, c.Colunas, Celulas(c, daLinha, hoje),
                    Excecoes(daLinha), Historico(daLinha, false), profissionaisAtivos);
            }
            case TipoDeServico.Pacote:
            {
                var p = c.Pacotes.FirstOrDefault(x => x.Id == chave.Id);
                if (p is null) return null;
                var sessao = p.TipoDeAtendimentoId is { } s ? c.Tipos.FirstOrDefault(x => x.Id == s) : null;
                var precos = c.Colunas.Select(col => col.ConvenioId is null ? new PrecoNaCelula(null, p.Preco, DateOnly.FromDateTime(p.CriadoEm.Date))
                    : new PrecoNaCelula(col.ConvenioId, null, null, Editavel: false)).ToList();
                // O histórico do pacote: os do catálogo com o mesmo nome (cada troca de preço é um pacote novo; quem comprou não muda).
                var mesmos = c.Pacotes.Where(x => EspecialidadeDaClinica.MesmoNome(x.Nome, p.Nome)).OrderBy(x => x.CriadoEm)
                    .Select(x => new PrecoNoHistorico(x.Id, null, "Particular", null, x.Preco, DateOnly.FromDateTime(x.CriadoEm.Date),
                        x.EncerradoEm is { } fim ? DateOnly.FromDateTime(fim.Date) : null, x.CriadoPorNome, x.CriadoEm)).ToList();
                return new ServicoNaTela(chave, p.Nome, sessao?.Especialidade, sessao?.DuracaoEmMinutos, p.Ativo, c.Colunas, precos, [], mesmos, profissionaisAtivos,
                    Sessoes: p.Sessoes, ValidadeEmDias: p.ValidadeEmDias,
                    SessaoDoPacote: sessao is null ? null : new ChaveDoServico(TipoDeServico.Sessao, sessao.Id), NomeDaSessaoDoPacote: sessao?.Nome);
            }
            default:
                return null;
        }
    }

    private static ExameNoMapaDoCorpo? MapaDe(TipoDeAtendimentoDaAgenda t) =>
        t.Natureza == TipoDeAgendamento.Exame && t.RegiaoDoCorpo is not null
            ? new ExameNoMapaDoCorpo(t.RegiaoDoCorpo, t.MedidaDaSerie, t.UnidadeDaSerie, t.ReferenciaDaSerie, t.ReferenciaEhMinima)
            : null;

    private static TipoDeServico? TipoDoServico(TipoDeAgendamento natureza) => natureza switch
    {
        TipoDeAgendamento.Consulta => TipoDeServico.TipoDeConsulta,
        TipoDeAgendamento.Exame => TipoDeServico.Exame,
        TipoDeAgendamento.Sessao => TipoDeServico.Sessao,
        _ => null,
    };

    // ───────────── Novo serviço ─────────────

    public Task<Resultado<ChaveDoServico>> CriarAsync(NovoServico novo, CancellationToken ct = default) =>
        ExecutarAsync(DoCadastro, async () =>
        {
            ArgumentNullException.ThrowIfNull(novo);
            var precos = (novo.Precos ?? []).Where(p => p.Valor is not null).ToList();
            var doRetorno = (novo.PrecosDoRetorno ?? []).Where(p => p.Valor is not null).ToList();
            if (precos.Count + doRetorno.Count > 0)
            {
                Exigir(DoPreco);
            }

            await ConferirConveniosAsync(precos.Concat(doRetorno).Select(p => p.ConvenioId), ct).ConfigureAwait(false);
            var nome = EspecialidadeDaClinica.Limpar(novo.Nome);
            ChaveDoServico chave;
            switch (novo.Tipo)
            {
                case TipoDeServico.Consulta:
                {
                    if (nome is null) throw new RegraVioladaException("Escolha a especialidade ou digite uma nova (por exemplo: Cardiologia).", "nome");
                    var existentes = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Where(e => e.Ativa).Select(e => e.Nome), ct).ConfigureAwait(false);
                    if (existentes.FirstOrDefault(e => EspecialidadeDaClinica.MesmoNome(e, nome)) is { } ja)
                    {
                        throw new RegraVioladaException($"A consulta de {ja} já está na lista: abra a linha dela para mudar preço ou retorno.", "nome");
                    }

                    var e = await CatalogoDeEspecialidades.GarantirAsync(Dados, nome, Autor, Agora, ct).ConfigureAwait(false);
                    e.DefinirRetorno(novo.RetornoGratisEmDias ?? EspecialidadeDaClinica.RetornoGratisPadrao, Autor, Agora);
                    var duracao = Duracao(novo.DuracaoEmMinutos);
                    var tipo = await TipoDaConsultaParaGravarAsync(e.Nome, ct).ConfigureAwait(false);
                    if (tipo is null)
                    {
                        var nomeDoTipo = $"Consulta de {char.ToLowerInvariant(e.Nome[0])}{e.Nome[1..]}";
                        await ConferirNomeDoTipoAsync(nomeDoTipo, null, ct).ConfigureAwait(false);
                        tipo = TipoDeAtendimentoDaAgenda.Criar(nomeDoTipo, TipoDeAgendamento.Consulta, duracao, e.Nome, null, null, Autor, Agora);
                        Dados.Adicionar(tipo);
                        Auditar("agenda.tipo-criado", nameof(TipoDeAtendimentoDaAgenda), tipo.Id, $"Tipo de atendimento {tipo.Nome}: {tipo.DuracaoEmMinutos} min");
                    }
                    else if (tipo.DuracaoEmMinutos != duracao)
                    {
                        tipo.Alterar(tipo.Nome, tipo.Natureza, duracao, tipo.Especialidade, tipo.CodigoDoProcedimento, tipo.InstrucoesDePreparo, Autor, Agora);
                    }

                    chave = new ChaveDoServico(TipoDeServico.Consulta, e.Id);
                    foreach (var p in precos) await NovoPrecoAsync(TipoDeAgendamento.Consulta, e.Nome, null, p.ConvenioId, null, p.Valor!.Value, Hoje, $"Consulta de {e.Nome}", ct).ConfigureAwait(false);
                    foreach (var p in doRetorno) await NovoPrecoAsync(TipoDeAgendamento.Retorno, e.Nome, null, p.ConvenioId, null, p.Valor!.Value, Hoje, $"Retorno de {e.Nome}", ct).ConfigureAwait(false);
                    Auditar("servicos.criado", nameof(EspecialidadeDaClinica), e.Id,
                        $"Novo serviço: consulta de {e.Nome}, {duracao} min, {FraseDoRetorno(e.RetornoGratisEmDias).ToLowerInvariant()}{ResumoDosPrecos(precos)}");
                    break;
                }
                case TipoDeServico.Exame or TipoDeServico.Sessao:
                {
                    var natureza = novo.Tipo == TipoDeServico.Exame ? TipoDeAgendamento.Exame : TipoDeAgendamento.Sessao;
                    if (nome is null) throw new RegraVioladaException(TipoDeAtendimentoDaAgenda.FraseDoNomeVazio(natureza), "nome");
                    await ConferirNomeDoTipoAsync(nome, null, ct).ConfigureAwait(false);
                    var especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, novo.Especialidade, null, ct).ConfigureAwait(false);
                    var t = TipoDeAtendimentoDaAgenda.Criar(nome, natureza, Duracao(novo.DuracaoEmMinutos), especialidade, null, null, Autor, Agora);
                    Dados.Adicionar(t);
                    chave = new ChaveDoServico(novo.Tipo, t.Id);
                    foreach (var p in precos) await NovoPrecoAsync(natureza, null, t.Id, p.ConvenioId, null, p.Valor!.Value, Hoje, t.Nome, ct).ConfigureAwait(false);
                    Auditar("servicos.criado", nameof(TipoDeAtendimentoDaAgenda), t.Id,
                        $"Novo serviço: {RotuloDoTipo(novo.Tipo).ToLowerInvariant()} {t.Nome}, {t.DuracaoEmMinutos} min{ResumoDosPrecos(precos)}");
                    break;
                }
                case TipoDeServico.Pacote:
                {
                    if (nome is null) throw new RegraVioladaException("Dê um nome ao pacote (por exemplo: Fisioterapia · 10 sessões).", "nome");
                    var particular = precos.FirstOrDefault(p => p.ConvenioId is null || p.ConvenioId == Guid.Empty)?.Valor;
                    if (precos.Any(p => p.ConvenioId is { } g && g != Guid.Empty))
                        throw new RegraVioladaException("Pacote é do particular: deixe os convênios em branco.", "preco");
                    if (particular is not > 0) throw new RegraVioladaException("Informe o preço do pacote (o total das sessões).", "preco");
                    if (novo.Sessoes is not { } sessoes) throw new RegraVioladaException($"Diga quantas sessões (de 2 a {PacoteDoCatalogo.SessoesMaximas}).", "sessoes");
                    var ativos = await Dados.ListarAsync(Dados.Ler<PacoteDoCatalogo>().Where(p => p.EncerradoEm == null).Select(p => p.Nome), ct).ConfigureAwait(false);
                    if (ativos.Any(a => EspecialidadeDaClinica.MesmoNome(a, nome)))
                        throw new RegraVioladaException("Já há um pacote com este nome no catálogo: abra a linha dele para mudar o preço.", "nome");

                    TipoDeAtendimentoDaAgenda sessao;
                    if (novo.SessaoDoPacote is { } escolhida)
                    {
                        sessao = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == escolhida.Id && t.Ativo), ct).ConfigureAwait(false)
                            ?? throw new RegraVioladaException("Escolha de novo a sessão do pacote.", "sessaoDoPacote");
                        if (sessao.Natureza != TipoDeAgendamento.Sessao)
                            throw new RegraVioladaException("O pacote consome um procedimento ou sessão: escolha um da lista.", "sessaoDoPacote");
                    }
                    else
                    {
                        // Sem sessão escolhida: a carga cria a sessão com o nome do pacote (como o importador), com a especialidade e a duração dadas.
                        await ConferirNomeDoTipoAsync(nome, null, ct).ConfigureAwait(false);
                        var especialidade = await EscolhaDeEspecialidade.ConferirAsync(Dados, novo.Especialidade, null, ct).ConfigureAwait(false);
                        sessao = TipoDeAtendimentoDaAgenda.Criar(nome, TipoDeAgendamento.Sessao, Duracao(novo.DuracaoEmMinutos), especialidade, null, null, Autor, Agora);
                        Dados.Adicionar(sessao);
                        Auditar("agenda.tipo-criado", nameof(TipoDeAtendimentoDaAgenda), sessao.Id, $"Procedimento ou sessão {sessao.Nome}: {sessao.DuracaoEmMinutos} min");
                    }

                    var pacote = PacoteDoCatalogo.Criar(nome, TipoDeAgendamento.Sessao, null, sessoes, particular.Value, novo.ValidadeEmDias ?? ValidadePadraoDoPacote, Autor, Agora, sessao.Id);
                    Dados.Adicionar(pacote);
                    chave = new ChaveDoServico(TipoDeServico.Pacote, pacote.Id);
                    Auditar("pacote.catalogo.incluido", nameof(PacoteDoCatalogo), pacote.Id,
                        $"Novo serviço: pacote {pacote.Nome}, {pacote.Sessoes} sessões de {sessao.Nome} por {Moeda(pacote.Preco)}, validade {pacote.ValidadeEmDias} dias");
                    break;
                }
                default:
                    throw new RegraVioladaException("Escolha o que é: consulta, exame, procedimento ou sessão, ou pacote.", "tipo");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return chave;
        }, ct);

    private static int Duracao(int? informada) => informada ?? DuracaoPadrao;

    private static string ResumoDosPrecos(IReadOnlyList<PrecoInicial> precos) =>
        precos.Count == 0 ? ", sem preço" : "; " + string.Join(", ", precos.Select(p => $"{(p.ConvenioId is null ? "particular" : "convênio")} {Moeda(p.Valor!.Value)}"));

    private async Task<TipoDeAtendimentoDaAgenda?> TipoDaConsultaParaGravarAsync(string especialidade, CancellationToken ct)
    {
        var comPreco = (await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>()
            .Where(p => p.Tipo == TipoDeAgendamento.Consulta && p.TipoDeAtendimentoId != null).Select(p => p.TipoDeAtendimentoId!.Value).Distinct(), ct).ConfigureAwait(false)).ToHashSet();
        var tipos = await Dados.ListarAsync(Dados.Consultar<TipoDeAtendimentoDaAgenda>()
            .Where(t => t.Ativo && t.Natureza == TipoDeAgendamento.Consulta && t.Especialidade != null), ct).ConfigureAwait(false);
        return tipos.Where(t => EspecialidadeDaClinica.MesmoNome(t.Especialidade, especialidade) && !comPreco.Contains(t.Id))
            .OrderBy(t => t.Nome, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    private async Task ConferirNomeDoTipoAsync(string nome, Guid? exceto, CancellationToken ct)
    {
        var ativos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo && t.Id != exceto).Select(t => t.Nome), ct).ConfigureAwait(false);
        if (ativos.Any(a => string.Equals(a.Trim(), nome.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new RegraVioladaException($"Já há um serviço ativo chamado {nome.Trim()}: abra a linha dele, ou dê outro nome.", "nome");
        }
    }

    private async Task ConferirConveniosAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var pedidos = ids.Where(i => i is { } g && g != Guid.Empty).Select(i => i!.Value).Distinct().ToList();
        if (pedidos.Count == 0) return;
        var ativos = await Dados.ListarAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => pedidos.Contains(c.Id) && c.Situacao != SituacaoDoConvenio.Encerrado).Select(c => c.Id), ct)
            .ConfigureAwait(false);
        if (ativos.Count != pedidos.Count)
        {
            throw new RegraVioladaException("Um dos convênios foi encerrado: recarregue a tela.", "preco");
        }
    }

    /// <summary>
    /// O preço novo da chave: o vigente fecha na véspera (vai ao histórico). O que começou no mesmo dia é corrigido (não chegou a valer
    /// um dia inteiro: fica no histórico como corrigido). Preço futuro já marcado: o novo não começa antes dele.
    /// </summary>
    private async Task NovoPrecoAsync(TipoDeAgendamento tipo, string? especialidade, Guid? tipoDeAtendimentoId, Guid? convenioId, Guid? profissionalId, decimal valor,
        DateOnly desde, string descricao, CancellationToken ct)
    {
        convenioId = convenioId == Guid.Empty ? null : convenioId;
        profissionalId = profissionalId == Guid.Empty ? null : profissionalId;
        var novo = PrecoDoParticular.Criar(tipo, null, profissionalId, descricao, valor, desde, Autor, Agora, especialidade, tipoDeAtendimentoId, convenioId);
        var abertos = (await Dados.ListarAsync(Dados.Consultar<PrecoDoParticular>().Where(p => p.Tipo == tipo && p.CodigoDoProcedimento == null
                && p.ProfissionalId == profissionalId && p.TipoDeAtendimentoId == tipoDeAtendimentoId && p.ConvenioId == convenioId
                && (p.VigenteAte == null || p.VigenteAte >= desde)), ct).ConfigureAwait(false))
            .Where(p => p.MesmaChave(tipo, null, profissionalId, especialidade, tipoDeAtendimentoId, convenioId))
            .ToList();
        foreach (var aberto in abertos)
        {
            if (aberto.VigenteDe == desde) aberto.CorrigirNoMesmoDia(Autor, Agora);
            else aberto.EncerrarAntesDe(desde, Autor, Agora);
        }

        Dados.Adicionar(novo);
        Auditar("particular.preco-incluido", nameof(PrecoDoParticular), novo.Id,
            $"Preço {(convenioId is null ? "do particular" : "do convênio")}: {novo.Descricao}, {Moeda(novo.Valor)} a partir de {novo.VigenteDe:dd/MM/yyyy}"
            + (abertos.Count > 0 ? $" (o anterior, de {Moeda(abertos[0].Valor)}, {(abertos[0].VigenteDe == desde ? "foi corrigido" : $"vale até {desde.AddDays(-1):dd/MM/yyyy}")})" : string.Empty));
    }

    // ───────────── Preço (a célula e o pop-out) ─────────────

    public Task<Resultado> DefinirPrecoAsync(DefinicaoDePreco preco, CancellationToken ct = default) =>
        ExecutarAsync(DoPreco, async () =>
        {
            ArgumentNullException.ThrowIfNull(preco);
            var convenioId = preco.ConvenioId == Guid.Empty ? null : preco.ConvenioId;
            var profissionalId = preco.ProfissionalId == Guid.Empty ? null : preco.ProfissionalId;
            await ConferirConveniosAsync([convenioId], ct).ConfigureAwait(false);
            if (profissionalId is { } prof && !await Dados.ExisteAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == prof), ct).ConfigureAwait(false))
                throw new RegraVioladaException("Profissional não encontrado: escolha de novo.", "profissional");
            var desde = preco.Desde ?? Hoje;
            if (preco.Valor is { } v && (v < 0 || !Dinheiro.TemDuasCasas(v)))
                throw new RegraVioladaException("Informe o preço (zero ou mais, duas casas).", "preco");

            if (preco.Servico.Tipo == TipoDeServico.Pacote)
            {
                await TrocarPrecoDoPacoteAsync(preco, convenioId, ct).ConfigureAwait(false);
                return;
            }

            var (tipo, especialidade, tipoId, descricao) = await ChaveDoPrecoAsync(preco.Servico, preco.Retorno, ct).ConfigureAwait(false);
            var vigentes = (await Dados.ListarAsync(Dados.Consultar<PrecoDoParticular>().Where(p => p.Tipo == tipo && p.CodigoDoProcedimento == null
                    && p.ProfissionalId == profissionalId && p.TipoDeAtendimentoId == tipoId && p.ConvenioId == convenioId && p.VigenteAte == null), ct).ConfigureAwait(false))
                .Where(p => p.MesmaChave(tipo, null, profissionalId, especialidade, tipoId, convenioId)).ToList();
            var vigente = vigentes.Where(p => p.VigenteEm(desde)).OrderByDescending(p => p.VigenteDe).FirstOrDefault();

            if (preco.Valor is null)
            {
                // Tirar o preço: o vigente deixa de valer na véspera (ou, se começou hoje, é corrigido). A célula volta a "—".
                if (vigentes.Count == 0) return;
                foreach (var p in vigentes)
                {
                    if (p.VigenteDe >= desde) p.CorrigirNoMesmoDia(Autor, Agora);
                    else p.Encerrar(desde.AddDays(-1), Autor, Agora);
                    Auditar("particular.preco-encerrado", nameof(PrecoDoParticular), p.Id, $"Preço {p.Descricao} ({Moeda(p.Valor)}) tirado: vale até {desde.AddDays(-1):dd/MM/yyyy}");
                }

                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return;
            }

            if (vigente is not null && vigente.Valor == preco.Valor && vigentes.Count == 1)
            {
                return; // O mesmo preço: nada muda (nem vigência nova, nem trilha).
            }

            await NovoPrecoAsync(tipo, especialidade, tipoId, convenioId, profissionalId, preco.Valor.Value, desde, descricao, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<(TipoDeAgendamento Tipo, string? Especialidade, Guid? TipoId, string Descricao)> ChaveDoPrecoAsync(ChaveDoServico chave, bool retorno, CancellationToken ct)
    {
        if (chave.Tipo == TipoDeServico.Consulta)
        {
            var e = await Dados.PrimeiroAsync(Dados.Ler<EspecialidadeDaClinica>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
            return retorno ? (TipoDeAgendamento.Retorno, e.Nome, null, $"Retorno de {e.Nome}") : (TipoDeAgendamento.Consulta, e.Nome, null, $"Consulta de {e.Nome}");
        }

        if (chave.Tipo == TipoDeServico.Geral)
        {
            if (retorno || chave.TipoDoGeral is not { } tipoGeral) throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
            return (tipoGeral, null, null, NomeDoGeral(tipoGeral));
        }

        if (retorno) throw new RegraVioladaException("O preço do retorno é da consulta da especialidade.", "precoDoRetorno");
        var t = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
        var natureza = chave.Tipo switch
        {
            TipoDeServico.Exame => TipoDeAgendamento.Exame,
            TipoDeServico.Sessao => TipoDeAgendamento.Sessao,
            _ => TipoDeAgendamento.Consulta,
        };
        if (t.Natureza != natureza) throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
        // O tipo de consulta leva a especialidade dele no preço (o mesmo que o Agendar passa); exame e sessão, não.
        return (natureza, natureza == TipoDeAgendamento.Consulta ? t.Especialidade : null, t.Id, t.Nome);
    }

    private async Task TrocarPrecoDoPacoteAsync(DefinicaoDePreco preco, Guid? convenioId, CancellationToken ct)
    {
        if (convenioId is not null) throw new RegraVioladaException("Pacote é do particular: não tem preço de convênio.", "preco");
        if (preco.ProfissionalId is { } pr && pr != Guid.Empty) throw new RegraVioladaException("O pacote tem um preço só, para todos os profissionais.", "profissional");
        if (preco.Valor is not > 0) throw new RegraVioladaException("O pacote precisa de preço. Para parar de vender, tire-o do catálogo.", "preco");
        var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoCatalogo>().Where(x => x.Id == preco.Servico.Id), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
        if (!p.Ativo) throw new RegraVioladaException("Este pacote saiu do catálogo: crie outro com o preço novo.", "preco");
        if (p.Preco == preco.Valor) return;
        await TrocarPacoteAsync(p, p.Nome, p.Sessoes, preco.Valor.Value, p.ValidadeEmDias, ct).ConfigureAwait(false);
    }

    /// <summary>O pacote do catálogo não muda (quem comprou leva o que comprou): sai e entra outro igual com o que mudou, no mesmo salvamento.</summary>
    private async Task TrocarPacoteAsync(PacoteDoCatalogo antigo, string nome, int sessoes, decimal preco, int validade, CancellationToken ct)
    {
        var novo = PacoteDoCatalogo.Criar(nome, antigo.Tipo, antigo.CodigoDoProcedimento, sessoes, preco, validade, Autor, Agora, antigo.TipoDeAtendimentoId);
        antigo.Encerrar(Autor, Agora);
        Dados.Adicionar(novo);
        Auditar("pacote.catalogo.trocado", nameof(PacoteDoCatalogo), novo.Id,
            $"Pacote {antigo.Nome} ({antigo.Sessoes} sessões por {Moeda(antigo.Preco)}, {antigo.ValidadeEmDias} dias) passa a {novo.Nome}: {novo.Sessoes} sessões por {Moeda(novo.Preco)}, {novo.ValidadeEmDias} dias");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
    }

    // ───────────── Alterar, desativar, reativar ─────────────

    public async Task<Resultado> AlterarAsync(ChaveDoServico chave, DadosDoServico dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chave);
        ArgumentNullException.ThrowIfNull(dados);
        switch (chave.Tipo)
        {
            case TipoDeServico.Geral:
                return Resultado.Falha("Esta linha é só o preço que vale para todo o tipo: mude o preço; não há cadastro para mudar.", "nome", MotivoDaFalha.Regra);
            case TipoDeServico.Consulta:
                return await AlterarConsultaAsync(chave, dados, ct).ConfigureAwait(false);
            case TipoDeServico.Pacote:
                return await ExecutarAsync(DoPreco, async () =>
                {
                    var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoCatalogo>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
                        ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
                    if (!p.Ativo) throw new RegraVioladaException("Este pacote saiu do catálogo: crie outro.", "nome");
                    var nome = EspecialidadeDaClinica.Limpar(dados.Nome) ?? p.Nome;
                    var (sessoes, validade) = (dados.Sessoes ?? p.Sessoes, dados.ValidadeEmDias ?? p.ValidadeEmDias);
                    if (nome == p.Nome && sessoes == p.Sessoes && validade == p.ValidadeEmDias) return;
                    await TrocarPacoteAsync(p, nome, sessoes, p.Preco, validade, ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
            default:
            {
                var t = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false);
                if (t is null) return Resultado.Falha("Serviço não encontrado: recarregue a tela.", null, MotivoDaFalha.NaoEncontrado);
                // O cadastro do tipo é o de sempre (a mesma regra de nome único e de especialidade do cadastro), pelo serviço da agenda.
                return await marcacao.AlterarTipoAsync(t.Id, new DadosDoTipoDeAtendimento(
                    dados.Nome ?? t.Nome, t.Natureza, dados.DuracaoEmMinutos ?? t.DuracaoEmMinutos,
                    dados.Especialidade is null ? t.Especialidade : dados.Especialidade.Length == 0 ? null : dados.Especialidade,
                    dados.CodigoDoProcedimento is null ? t.CodigoDoProcedimento : dados.CodigoDoProcedimento.Length == 0 ? null : dados.CodigoDoProcedimento,
                    dados.InstrucoesDePreparo is null ? t.InstrucoesDePreparo : dados.InstrucoesDePreparo.Length == 0 ? null : dados.InstrucoesDePreparo,
                    dados.Mapa), ct).ConfigureAwait(false);
            }
        }
    }

    private async Task<Resultado> AlterarConsultaAsync(ChaveDoServico chave, DadosDoServico dados, CancellationToken ct)
    {
        var e = await Dados.PrimeiroAsync(Dados.Ler<EspecialidadeDaClinica>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false);
        if (e is null) return Resultado.Falha("Serviço não encontrado: recarregue a tela.", null, MotivoDaFalha.NaoEncontrado);

        // 1) Nome, quem atende e o título: o serviço das especialidades (a renomeação leva o nome novo a tudo, preços inclusive).
        if (dados.Nome is not null || dados.TituloDoProfissional is not null || dados.QuemAtende is not null)
        {
            var r = await especialidades.AlterarAsync(e.Id, new DadosDaEspecialidade(dados.Nome ?? e.Nome,
                dados.TituloDoProfissional is null ? e.TituloDoProfissional : dados.TituloDoProfissional.Length == 0 ? null : dados.TituloDoProfissional,
                e.Ordem, dados.QuemAtende), ct).ConfigureAwait(false);
            if (!r.Sucesso) return r;
        }

        // 2) O retorno e a duração da consulta, num salvamento.
        if (dados.RetornoGratisEmDias is null && dados.DuracaoEmMinutos is null) return Resultado.Ok();
        return await ExecutarAsync(DoCadastro, async () =>
        {
            var esp = await ObterAsync(Dados.Consultar<EspecialidadeDaClinica>().Where(x => x.Id == chave.Id), "Serviço não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (dados.RetornoGratisEmDias is { } dias && dias != esp.RetornoGratisEmDias)
            {
                var antes = esp.RetornoGratisEmDias;
                esp.DefinirRetorno(dias, Autor, Agora);
                Auditar("especialidade.retorno", nameof(EspecialidadeDaClinica), esp.Id, $"{esp.Nome}: de \"{FraseDoRetorno(antes)}\" para \"{FraseDoRetorno(dias)}\"");
            }

            if (dados.DuracaoEmMinutos is { } duracao)
            {
                var tipo = await TipoDaConsultaParaGravarAsync(esp.Nome, ct).ConfigureAwait(false);
                if (tipo is null)
                {
                    var nomeDoTipo = $"Consulta de {char.ToLowerInvariant(esp.Nome[0])}{esp.Nome[1..]}";
                    await ConferirNomeDoTipoAsync(nomeDoTipo, null, ct).ConfigureAwait(false);
                    tipo = TipoDeAtendimentoDaAgenda.Criar(nomeDoTipo, TipoDeAgendamento.Consulta, duracao, esp.Nome, null, null, Autor, Agora);
                    Dados.Adicionar(tipo);
                    Auditar("agenda.tipo-criado", nameof(TipoDeAtendimentoDaAgenda), tipo.Id, $"Tipo de atendimento {tipo.Nome}: {tipo.DuracaoEmMinutos} min");
                }
                else if (tipo.DuracaoEmMinutos != duracao)
                {
                    var antes = tipo.DuracaoEmMinutos;
                    tipo.Alterar(tipo.Nome, tipo.Natureza, duracao, tipo.Especialidade, tipo.CodigoDoProcedimento, tipo.InstrucoesDePreparo, Autor, Agora);
                    Auditar("agenda.tipo-alterado", nameof(TipoDeAtendimentoDaAgenda), tipo.Id, $"Tipo de atendimento {tipo.Nome}: de {antes} para {duracao} min");
                }
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    public Task<Resultado> DesativarAsync(ChaveDoServico chave, CancellationToken ct = default) => DefinirAtivoAsync(chave, false, ct);

    public Task<Resultado> ReativarAsync(ChaveDoServico chave, CancellationToken ct = default) => DefinirAtivoAsync(chave, true, ct);

    private async Task<Resultado> DefinirAtivoAsync(ChaveDoServico chave, bool ativo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chave);
        switch (chave.Tipo)
        {
            case TipoDeServico.Geral:
                return Resultado.Falha("Esta linha não se desativa: para a recepção deixar de usar este preço, tire o preço.", "nome", MotivoDaFalha.Regra);
            case TipoDeServico.Consulta:
                return await especialidades.DefinirAtivaAsync(chave.Id, ativo, ct).ConfigureAwait(false);
            case TipoDeServico.Pacote:
                return await ExecutarAsync(DoPreco, async () =>
                {
                    var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoCatalogo>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
                        ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
                    if (ativo) throw new RegraVioladaException("O pacote que saiu do catálogo não volta: crie outro igual em Novo serviço.", "pacote");
                    p.Encerrar(Autor, Agora);
                    Auditar("pacote.catalogo.encerrado", nameof(PacoteDoCatalogo), p.Id, $"Pacote saiu do catálogo: {p.Nome}");
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
            default:
                return await marcacao.AtivarTipoAsync(chave.Id, ativo, ct).ConfigureAwait(false);
        }
    }
}
