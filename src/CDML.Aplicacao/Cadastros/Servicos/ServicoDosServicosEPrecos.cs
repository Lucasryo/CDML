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
/// v93 (dono, 29/11/2026): Serviços e preços. Lê e grava os cadastros de sempre, sem tabela nova. v95 (dono: "sem isso de
/// especialidade"; "retira isso de retorno grátis"): toda linha é um <see cref="TipoDeAtendimentoDaAgenda"/> de nome livre
/// (consulta, retorno, exame, procedimento ou sessão), com preço pelo tipo; o pacote é o <see cref="PacoteDoCatalogo"/>. Os preços
/// são <see cref="PrecoDoParticular"/>, um por coluna (ConvenioId nulo = Particular), com vigência: o novo fecha o anterior na véspera.
/// O preço que vale num atendimento sai de <c>ContaDoAgendamento.PrecoPeloCatalogoAsync</c>. Nenhum profissional é exigido; o preço
/// de um profissional é só uma exceção dentro do tipo.
/// </summary>
public sealed partial class ServicoDosServicosEPrecos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDaMarcacao marcacao)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicosEPrecos
{
    private const string DoPreco = PermissoesDoParticular.ConfigurarTabelaDoParticular;
    private const string DoCadastro = PermissoesDasEspecialidades.Configurar;

    /// <summary>A duração sugerida do serviço novo (a mesma do importador).</summary>
    public const int DuracaoPadrao = 30;

    /// <summary>A validade sugerida do pacote novo (Chefe, 29/11/2026).</summary>
    public const int ValidadePadraoDoPacote = 90;

    /// <summary>O nome limpo para guardar (espaços das pontas e repetidos fora); nulo se vazio.</summary>
    public static string? Limpar(string? nome) =>
        string.IsNullOrWhiteSpace(nome) ? null : string.Join(' ', nome.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>O mesmo nome, sem diferença de maiúscula nem de espaço.</summary>
    public static bool MesmoNome(string? a, string? b) =>
        Limpar(a) is { } x && Limpar(b) is { } y && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

    // ───────────── Leitura ─────────────

    private sealed record Cadastro(
        List<ColunaDePreco> Colunas,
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
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Local != LocalDoAtendimento.EmParceria), ct).ConfigureAwait(false);
        var pacotes = await Dados.ListarAsync(Dados.Ler<PacoteDoCatalogo>(), ct).ConfigureAwait(false);
        var hoje = Hoje;
        var precos = todosOsPrecos
            ? await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>(), ct).ConfigureAwait(false)
            : await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.VigenteDe <= hoje && (p.VigenteAte == null || p.VigenteAte >= hoje)), ct).ConfigureAwait(false);
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false);
        return new Cadastro([new ColunaDePreco(null, "Particular", false), .. convenios], tipos, pacotes, precos,
            profissionais.ToDictionary(p => p.Id, p => p.Nome));
    }

    private void ExigirLeituraDaTela()
    {
        if (!Usuario.Pode(DoPreco) && !Usuario.Pode(DoCadastro))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(DoPreco));
        }
    }

    /// <summary>A natureza do tipo de atendimento de cada tipo de serviço (nula: pacote).</summary>
    public static TipoDeAgendamento? NaturezaDe(TipoDeServico tipo) => tipo switch
    {
        TipoDeServico.Consulta => TipoDeAgendamento.Consulta,
        TipoDeServico.Retorno => TipoDeAgendamento.Retorno,
        TipoDeServico.Exame => TipoDeAgendamento.Exame,
        TipoDeServico.Sessao => TipoDeAgendamento.Sessao,
        _ => null,
    };

    private static TipoDeServico TipoDoServico(TipoDeAgendamento natureza) => natureza switch
    {
        TipoDeAgendamento.Retorno => TipoDeServico.Retorno,
        TipoDeAgendamento.Exame => TipoDeServico.Exame,
        TipoDeAgendamento.Sessao => TipoDeServico.Sessao,
        _ => TipoDeServico.Consulta,
    };

    /// <summary>O preço é da linha (sem código), com a chave do serviço; as exceções de profissional também (a célula conta à parte).</summary>
    private static bool DaLinha(PrecoDoParticular p, ChaveDoServico chave) => chave.Tipo switch
    {
        TipoDeServico.Geral => chave.TipoDoGeral == p.Tipo && p.Especialidade == null && p.TipoDeAtendimentoId == null && p.CodigoDoProcedimento == null,
        _ => NaturezaDe(chave.Tipo) is { } natureza && p.Tipo == natureza && p.TipoDeAtendimentoId == chave.Id && p.CodigoDoProcedimento == null,
    };

    private static List<PrecoNaCelula> Celulas(Cadastro c, IReadOnlyList<PrecoDoParticular> daLinha, DateOnly hoje) =>
        c.Colunas.Select(col =>
        {
            var vigente = daLinha.Where(p => p.ConvenioId == col.ConvenioId && p.ProfissionalId == null && p.VigenteEm(hoje))
                .OrderByDescending(p => p.Especificidade).ThenByDescending(p => p.VigenteDe).FirstOrDefault();
            var excecoes = daLinha.Count(p => p.ConvenioId == col.ConvenioId && p.ProfissionalId != null && p.VigenteEm(hoje));
            return new PrecoNaCelula(col.ConvenioId, vigente?.Valor, vigente?.VigenteDe, excecoes, PrecoId: vigente?.Id);
        }).ToList();

    /// <summary>O nome da linha geral de cada tipo.</summary>
    public static string NomeDoGeral(TipoDeAgendamento tipo) => tipo switch
    {
        TipoDeAgendamento.Consulta => "Consulta (qualquer)",
        TipoDeAgendamento.Retorno => "Retorno (qualquer)",
        TipoDeAgendamento.Exame => "Exame (qualquer)",
        _ => "Procedimento ou sessão (qualquer)",
    };

    private static IEnumerable<(ChaveDoServico Chave, string Nome)> LinhasGerais(IReadOnlySet<TipoDeAgendamento> comPreco) =>
        new[] { TipoDeAgendamento.Consulta, TipoDeAgendamento.Retorno, TipoDeAgendamento.Exame, TipoDeAgendamento.Sessao }
            .Where(comPreco.Contains).Select(t => (ChaveDoServico.Geral(t), NomeDoGeral(t)));

    /// <summary>Os tipos com preço geral (sem tipo de atendimento nem código), em qualquer data: a linha não some quando o preço acaba.</summary>
    private async Task<IReadOnlySet<TipoDeAgendamento>> GeraisComPrecoAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.Especialidade == null && p.TipoDeAtendimentoId == null && p.CodigoDoProcedimento == null)
            .Select(p => p.Tipo).Distinct(), ct).ConfigureAwait(false)).ToHashSet();

    private static List<ServicoNaLista> Linhas(Cadastro c, IReadOnlySet<TipoDeAgendamento> geraisComPreco, DateOnly hoje)
    {
        var linhas = new List<ServicoNaLista>();
        foreach (var t in c.Tipos)
        {
            var chave = new ChaveDoServico(TipoDoServico(t.Natureza), t.Id);
            var daLinha = c.Precos.Where(p => DaLinha(p, chave)).ToList();
            linhas.Add(new ServicoNaLista(chave, t.Nome, t.DuracaoEmMinutos, Celulas(c, daLinha, hoje), t.Ativo));
        }

        foreach (var (chave, nome) in LinhasGerais(geraisComPreco))
        {
            var daLinha = c.Precos.Where(p => DaLinha(p, chave)).ToList();
            linhas.Add(new ServicoNaLista(chave, nome, null, Celulas(c, daLinha, hoje), true));
        }

        var nomesDosTipos = c.Tipos.ToDictionary(t => t.Id);
        foreach (var p in c.Pacotes)
        {
            var sessao = p.TipoDeAtendimentoId is { } s ? nomesDosTipos.GetValueOrDefault(s) : null;
            var precos = c.Colunas.Select(col => col.ConvenioId is null
                ? new PrecoNaCelula(null, p.Preco, DateOnly.FromDateTime(p.CriadoEm.Date))
                : new PrecoNaCelula(col.ConvenioId, null, null, Editavel: false)).ToList();
            linhas.Add(new ServicoNaLista(new ChaveDoServico(TipoDeServico.Pacote, p.Id), p.Nome, sessao?.DuracaoEmMinutos, precos, p.Ativo,
                Sessoes: p.Sessoes, ValidadeEmDias: p.ValidadeEmDias));
        }

        return linhas;
    }

    private static readonly string[] Pequenas = ["de", "da", "do", "das", "dos", "e", "com", "em"];

    /// <summary>
    /// A busca: cada palavra (sem acento nem caixa; "de", "com"… não contam) aparece no tipo ou no nome, como foi digitada ou pela
    /// raiz da regra de nomes equivalentes ("cardiologista" acha "Consulta de cardiologia").
    /// </summary>
    public static bool Achou(ServicoNaLista l, string? busca)
    {
        ArgumentNullException.ThrowIfNull(l);
        var palavras = Plano(busca).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => !Pequenas.Contains(p)).ToList();
        if (palavras.Count == 0) return true;
        var texto = Plano($"{RotuloDoTipo(l.Chave.Tipo)} {l.Nome}");
        return palavras.All(p => texto.Contains(p, StringComparison.Ordinal) || (NomesEquivalentes.Chave(p) is { Length: >= 3 } raiz && texto.Contains(raiz, StringComparison.Ordinal)));
    }

    private static string Plano(string? texto) =>
        new(Planilha.SemAcento(texto ?? string.Empty).ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());

    public static string RotuloDoTipo(TipoDeServico tipo) => tipo switch
    {
        TipoDeServico.Geral => "Todo o tipo",
        TipoDeServico.Consulta => "Consulta",
        TipoDeServico.Retorno => "Retorno",
        TipoDeServico.Exame => "Exame",
        TipoDeServico.Sessao => "Procedimento ou sessão",
        _ => "Pacote",
    };

    public async Task<CatalogoDeServicosNaTela> ListarAsync(FiltroDoCatalogo filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        ExigirLeituraDaTela();
        var c = await LerCadastroAsync(todosOsPrecos: false, ct).ConfigureAwait(false);
        var gerais = await GeraisComPrecoAsync(ct).ConfigureAwait(false);
        var achados = Linhas(c, gerais, Hoje).Where(l => filtro.SoInativos ? !l.Ativo : l.Ativo || filtro.Inativos).Where(l => Achou(l, filtro.Busca)).ToList();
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
        // v95.1: só a página que vai à tela pergunta "já foi usado?" (Excluir ou Remover no menu da linha).
        var daPagina = await MarcarUsoAsync(doGrupo.Skip((pagina - 1) * tamanho).Take(tamanho).ToList(), ct).ConfigureAwait(false);
        return new CatalogoDeServicosNaTela(c.Colunas, daPagina, doGrupo.Count, contagens, pagina, tamanho);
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

        List<PrecoNoHistorico> Historico(IEnumerable<PrecoDoParticular> precos) =>
            precos.Select(p => new PrecoNoHistorico(p.Id, p.ConvenioId, Coluna(p.ConvenioId), p.ProfissionalId is { } pr ? c.Profissionais.GetValueOrDefault(pr) : null,
                p.Valor, p.VigenteDe, p.VigenteAte, p.CriadoPorNome, p.CriadoEm)).ToList();

        List<ExcecaoDeProfissional> Excecoes(IEnumerable<PrecoDoParticular> precos) =>
            precos.Where(p => p.ProfissionalId != null && p.VigenteEm(hoje))
                .Select(p => new ExcecaoDeProfissional(p.Id, p.ProfissionalId!.Value, c.Profissionais.GetValueOrDefault(p.ProfissionalId.Value) ?? "Profissional",
                    p.ConvenioId, Coluna(p.ConvenioId), p.Valor, p.VigenteDe))
                .OrderBy(x => x.Profissional, StringComparer.OrdinalIgnoreCase).ToList();

        switch (chave.Tipo)
        {
            case TipoDeServico.Consulta or TipoDeServico.Retorno or TipoDeServico.Exame or TipoDeServico.Sessao:
            {
                var t = c.Tipos.FirstOrDefault(x => x.Id == chave.Id);
                if (t is null || TipoDoServico(t.Natureza) != chave.Tipo) return null;
                var daLinha = c.Precos.Where(p => DaLinha(p, chave)).ToList();
                return new ServicoNaTela(chave, t.Nome, t.DuracaoEmMinutos, t.Ativo, c.Colunas, Celulas(c, daLinha, hoje),
                    Excecoes(daLinha), Historico(daLinha), profissionaisAtivos,
                    CodigoDoProcedimento: t.CodigoDoProcedimento, InstrucoesDePreparo: t.InstrucoesDePreparo, Mapa: MapaDe(t));
            }
            case TipoDeServico.Geral:
            {
                if (chave.TipoDoGeral is not { } tipoGeral) return null;
                var daLinha = c.Precos.Where(p => DaLinha(p, chave)).ToList();
                return new ServicoNaTela(chave, NomeDoGeral(tipoGeral), null, true, c.Colunas, Celulas(c, daLinha, hoje),
                    Excecoes(daLinha), Historico(daLinha), profissionaisAtivos);
            }
            case TipoDeServico.Pacote:
            {
                var p = c.Pacotes.FirstOrDefault(x => x.Id == chave.Id);
                if (p is null) return null;
                var sessao = p.TipoDeAtendimentoId is { } s ? c.Tipos.FirstOrDefault(x => x.Id == s) : null;
                var precos = c.Colunas.Select(col => col.ConvenioId is null ? new PrecoNaCelula(null, p.Preco, DateOnly.FromDateTime(p.CriadoEm.Date))
                    : new PrecoNaCelula(col.ConvenioId, null, null, Editavel: false)).ToList();
                // O histórico do pacote: os do catálogo com o mesmo nome (cada troca de preço é um pacote novo; quem comprou não muda).
                var mesmos = c.Pacotes.Where(x => MesmoNome(x.Nome, p.Nome)).OrderBy(x => x.CriadoEm)
                    .Select(x => new PrecoNoHistorico(x.Id, null, "Particular", null, x.Preco, DateOnly.FromDateTime(x.CriadoEm.Date),
                        x.EncerradoEm is { } fim ? DateOnly.FromDateTime(fim.Date) : null, x.CriadoPorNome, x.CriadoEm)).ToList();
                return new ServicoNaTela(chave, p.Nome, sessao?.DuracaoEmMinutos, p.Ativo, c.Colunas, precos, [], mesmos, profissionaisAtivos,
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

    // ───────────── Novo serviço ─────────────

    public Task<Resultado<ChaveDoServico>> CriarAsync(NovoServico novo, CancellationToken ct = default) =>
        ExecutarAsync(DoCadastro, async () =>
        {
            ArgumentNullException.ThrowIfNull(novo);
            var precos = (novo.Precos ?? []).Where(p => p.Valor is not null).ToList();
            if (precos.Count > 0)
            {
                Exigir(DoPreco);
            }

            await ConferirConveniosAsync(precos.Select(p => p.ConvenioId), ct).ConfigureAwait(false);
            var nome = Limpar(novo.Nome);
            ChaveDoServico chave;
            switch (novo.Tipo)
            {
                case TipoDeServico.Consulta or TipoDeServico.Retorno or TipoDeServico.Exame or TipoDeServico.Sessao:
                {
                    // v95: nome livre em todos ("Consulta cardiológica", "Colocação de DIU", "Retorno"); sem especialidade.
                    var natureza = NaturezaDe(novo.Tipo)!.Value;
                    if (nome is null) throw new RegraVioladaException(TipoDeAtendimentoDaAgenda.FraseDoNomeVazio(natureza), "nome");
                    await ConferirNomeDoTipoAsync(nome, null, ct).ConfigureAwait(false);
                    var t = TipoDeAtendimentoDaAgenda.Criar(nome, natureza, Duracao(novo.DuracaoEmMinutos), null, null, null, Autor, Agora);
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
                    if (ativos.Any(a => MesmoNome(a, nome)))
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
                        // Sem sessão escolhida: cria a sessão com o nome do pacote (como o importador), com a duração dada.
                        await ConferirNomeDoTipoAsync(nome, null, ct).ConfigureAwait(false);
                        sessao = TipoDeAtendimentoDaAgenda.Criar(nome, TipoDeAgendamento.Sessao, Duracao(novo.DuracaoEmMinutos), null, null, null, Autor, Agora);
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
                    throw new RegraVioladaException("Escolha o que é: consulta, retorno, exame, procedimento ou sessão, ou pacote.", "tipo");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return chave;
        }, ct);

    private static int Duracao(int? informada) => informada ?? DuracaoPadrao;

    private static string ResumoDosPrecos(IReadOnlyList<PrecoInicial> precos) =>
        precos.Count == 0 ? ", sem preço" : "; " + string.Join(", ", precos.Select(p => $"{(p.ConvenioId is null ? "particular" : "convênio")} {Moeda(p.Valor!.Value)}"));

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

            var (tipo, especialidade, tipoId, descricao) = await ChaveDoPrecoAsync(preco.Servico, ct).ConfigureAwait(false);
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

    /// <summary>A chave do preço da linha (v95: sem especialidade; o preço novo do tipo fecha o vigente da mesma chave).</summary>
    private async Task<(TipoDeAgendamento Tipo, string? Especialidade, Guid? TipoId, string Descricao)> ChaveDoPrecoAsync(ChaveDoServico chave, CancellationToken ct)
    {
        if (chave.Tipo == TipoDeServico.Geral)
        {
            if (chave.TipoDoGeral is not { } tipoGeral) throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
            return (tipoGeral, null, null, NomeDoGeral(tipoGeral));
        }

        var t = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
        if (NaturezaDe(chave.Tipo) is not { } natureza || t.Natureza != natureza) throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
        return (natureza, null, t.Id, t.Nome);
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
            case TipoDeServico.Pacote:
                return await ExecutarAsync(DoPreco, async () =>
                {
                    var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoCatalogo>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
                        ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
                    if (!p.Ativo) throw new RegraVioladaException("Este pacote saiu do catálogo: crie outro.", "nome");
                    var nome = Limpar(dados.Nome) ?? p.Nome;
                    var (sessoes, validade) = (dados.Sessoes ?? p.Sessoes, dados.ValidadeEmDias ?? p.ValidadeEmDias);
                    if (nome == p.Nome && sessoes == p.Sessoes && validade == p.ValidadeEmDias) return;
                    await TrocarPacoteAsync(p, nome, sessoes, p.Preco, validade, ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
            default:
            {
                var t = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false);
                if (t is null) return Resultado.Falha("Serviço não encontrado: recarregue a tela.", null, MotivoDaFalha.NaoEncontrado);
                // O cadastro do tipo é o de sempre (a mesma regra de nome único), pelo serviço da agenda. O texto antigo fica como está (a limpeza tira).
                return await marcacao.AlterarTipoAsync(t.Id, new DadosDoTipoDeAtendimento(
                    dados.Nome ?? t.Nome, t.Natureza, dados.DuracaoEmMinutos ?? t.DuracaoEmMinutos,
                    t.Especialidade,
                    dados.CodigoDoProcedimento is null ? t.CodigoDoProcedimento : dados.CodigoDoProcedimento.Length == 0 ? null : dados.CodigoDoProcedimento,
                    dados.InstrucoesDePreparo is null ? t.InstrucoesDePreparo : dados.InstrucoesDePreparo.Length == 0 ? null : dados.InstrucoesDePreparo,
                    dados.Mapa), ct).ConfigureAwait(false);
            }
        }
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
