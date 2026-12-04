using System.Text.RegularExpressions;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Consultorio.Escrita;

/// <summary>Um atalho de texto do profissional na tela.</summary>
public sealed record AtalhoNaTela(Guid Id, string Atalho, string Texto);

/// <summary>
/// A conferência que rodou, para a trilha: onde (a evolução do atendimento ou o documento do paciente), as regras que avisaram,
/// as que a pessoa marcou "Está certo" e as que seguiram em aberto. Só nomes de regra: nenhum trecho do texto.
/// </summary>
public sealed record ConferenciaFeita(Guid? AtendimentoId, Guid? PacienteId, string OQue, IReadOnlyList<RegraDaConferencia> Avisos,
    IReadOnlyList<RegraDaConferencia> Dispensados, IReadOnlyList<RegraDaConferencia> EmAberto);

/// <summary>
/// A escrita no consultório (v111): os atalhos de texto do profissional, a trilha da conferência antes de assinar e a busca no
/// prontuário do paciente. Cada parte confere o próprio recurso (Configuração › Recursos) e a própria permissão.
/// </summary>
public interface IServicoDaEscrita
{
    /// <summary>Os atalhos do profissional logado, em ordem; com <paramref name="busca"/>, os que têm o termo no atalho ou no texto.</summary>
    Task<IReadOnlyList<AtalhoNaTela>> AtalhosAsync(string? busca = null, CancellationToken ct = default);

    Task<Resultado<Guid>> SalvarAtalhoAsync(Guid? id, string? atalho, string? texto, CancellationToken ct = default);

    Task<Resultado> ApagarAtalhoAsync(Guid id, CancellationToken ct = default);

    Task<Resultado> RegistrarConferenciaAsync(ConferenciaFeita feita, CancellationToken ct = default);

    /// <summary>Quem pode ter atalho: o profissional ligado a um usuário. Master e Gerente não têm (a aba some para eles).</summary>
    Task<bool> TemAtalhosAsync(CancellationToken ct = default);

    /// <summary>O termo nas evoluções e nos documentos do paciente que a pessoa pode ler; a leitura fica em "Quem leu o prontuário".</summary>
    Task<Resultado<ResultadoDaBuscaNoProntuario>> BuscarNoProntuarioAsync(Guid pacienteId, string? termo, int pagina = 1, CancellationToken ct = default);
}

public sealed class ServicoDaEscrita(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeRecursos? recursos = null)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDaEscrita
{
    public const string FraseSemLeitura =
        "A busca é do prontuário: abre para o profissional ligado a um usuário e, nas evoluções, para quem tem \"Ver e imprimir evoluções\".";

    private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

    // ─────────────────────────── Atalhos de texto ───────────────────────────

    public async Task<IReadOnlyList<AtalhoNaTela>> AtalhosAsync(string? busca = null, CancellationToken ct = default)
    {
        // Quem não atende não tem atalho: lista vazia, sem erro (como os kits).
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) || await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu) return [];
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaEscrita.AtalhosDeTexto, ct).ConfigureAwait(false)) return [];
        var todos = await Dados.ListarAsync(Dados.Ler<AtalhoDeTexto>().Where(a => a.ProfissionalId == eu.Id).OrderBy(a => a.Atalho).Take(AtalhoDeTexto.MaximoPorProfissional)
            .Select(a => new AtalhoNaTela(a.Id, a.Atalho, a.Texto)), ct).ConfigureAwait(false);
        return Filtrar(todos, busca);
    }

    public async Task<bool> TemAtalhosAsync(CancellationToken ct = default) =>
        Usuario.Pode(PermissoesDoConsultorio.Atender) && await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not null;

    /// <summary>A busca da lista de atalhos, sem acento nem caixa, no atalho e no texto.</summary>
    public static IReadOnlyList<AtalhoNaTela> Filtrar(IEnumerable<AtalhoNaTela> atalhos, string? busca)
    {
        ArgumentNullException.ThrowIfNull(atalhos);
        var termo = BuscaSemAcento.SemAcento((busca ?? string.Empty).Trim());
        return atalhos.Where(a => termo.Length == 0 || BuscaSemAcento.SemAcento(a.Atalho).Contains(termo, StringComparison.Ordinal)
            || BuscaSemAcento.SemAcento(a.Texto).Contains(termo, StringComparison.Ordinal)).OrderBy(a => a.Atalho, StringComparer.Create(PtBr, true)).ToList();
    }

    public Task<Resultado<Guid>> SalvarAtalhoAsync(Guid? id, string? atalho, string? texto, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            await ExigirRecursoAsync(RecursosDaEscrita.AtalhosDeTexto, ct).ConfigureAwait(false);
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            AtalhoDeTexto a;
            if (id is { } existente)
            {
                a = await ObterAsync(Dados.Consultar<AtalhoDeTexto>().Where(x => x.Id == existente), "Atalho não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
                if (a.ProfissionalId != eu.Id) throw new SemPermissaoException("Este atalho é de outro profissional: só quem criou edita.");
                a.Alterar(atalho, texto, Agora);
            }
            else
            {
                if (await Dados.ContarAsync(Dados.Ler<AtalhoDeTexto>().Where(x => x.ProfissionalId == eu.Id), ct).ConfigureAwait(false) >= AtalhoDeTexto.MaximoPorProfissional)
                {
                    throw new RegraVioladaException($"Você já tem {AtalhoDeTexto.MaximoPorProfissional} atalhos, que é o limite. Apague um para criar outro.", "atalho");
                }

                a = AtalhoDeTexto.Criar(eu.Id, atalho, texto, Agora);
                Dados.Adicionar(a);
            }

            var forma = a.Atalho;
            var meuId = a.Id;
            if (await Dados.ExisteAsync(Dados.Ler<AtalhoDeTexto>().Where(x => x.ProfissionalId == eu.Id && x.Atalho == forma && x.Id != meuId), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Você já tem o atalho {forma}. Escolha outro nome ou edite o que existe.", "atalho");
            }

            // Sem o texto na trilha: o atalho pode trazer frase clínica do médico.
            Auditar("consultorio.atalho-de-texto", nameof(AtalhoDeTexto), a.Id, $"Atalho de texto {a.Atalho} {(id is null ? "criado" : "alterado")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return a.Id;
        }, ct);

    public Task<Resultado> ApagarAtalhoAsync(Guid id, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var a = await ObterAsync(Dados.Consultar<AtalhoDeTexto>().Where(x => x.Id == id), "Atalho não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (a.ProfissionalId != eu.Id) throw new SemPermissaoException("Este atalho é de outro profissional: só quem criou apaga.");
            Dados.Remover(a);
            Auditar("consultorio.atalho-de-texto-apagado", nameof(AtalhoDeTexto), a.Id, $"Atalho de texto {a.Atalho} apagado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    protected override string FraseDeRepetido(string? indice) =>
        indice?.Contains("AtalhosDeTexto", StringComparison.Ordinal) == true ? "Você já tem este atalho. Escolha outro nome." : base.FraseDeRepetido(indice);

    // ─────────────────────────── Conferir antes de assinar ───────────────────────────

    public async Task<Resultado> RegistrarConferenciaAsync(ConferenciaFeita feita, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(feita);
        // Quem emite em nome (o Master, por permissão) também confere o documento que prepara.
        var permissao = Usuario.Pode(PermissoesDoConsultorio.Atender) ? PermissoesDoConsultorio.Atender : PermissoesDoConsultorio.EmitirEmNome;
        return await ExecutarAsync(permissao, async () =>
        {
            if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaEscrita.ConferirAntesDeAssinar, ct).ConfigureAwait(false)) return;
            string entidade;
            Guid id;
            if (feita.AtendimentoId is { } atendimento)
            {
                var at = await ObterAsync(Dados.Ler<AtendimentoClinico>().Where(x => x.Id == atendimento).Select(x => new { x.Id, x.ProfissionalId }),
                    "Atendimento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
                // No atendimento só confere quem escreve nele; o documento em nome (sem atendimento) segue pela permissão.
                if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu || eu.Id != at.ProfissionalId)
                {
                    throw new SemPermissaoException("Este atendimento é de outro profissional: só quem atendeu escreve nele.");
                }

                (entidade, id) = (nameof(AtendimentoClinico), at.Id);
            }
            else if (feita.PacienteId is { } paciente && await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == paciente && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false))
            {
                (entidade, id) = ("Paciente", paciente);
            }
            else
            {
                throw new NaoEncontradoException("Paciente não encontrado: recarregue a tela.");
            }

            Auditar("consultorio.conferencia-antes-de-assinar", entidade, id, Resumo(feita));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    private static readonly string[] OQueSeConfere = ["evolução", "laudo", "atestado", "encaminhamento", "termo"];

    /// <summary>A frase da trilha: o que foi conferido, quantos avisos e de que regras, o que foi dispensado e o que seguiu em aberto.</summary>
    public static string Resumo(ConferenciaFeita feita)
    {
        ArgumentNullException.ThrowIfNull(feita);
        // Só o que a conferência confere, de uma lista fixa: texto livre de quem chama não entra na trilha.
        var dito = (feita.OQue ?? string.Empty).Trim();
        var oQue = OQueSeConfere.FirstOrDefault(o => dito.StartsWith(o, StringComparison.OrdinalIgnoreCase)) ?? "texto";
        if (feita.Avisos.Count == 0) return $"Conferência antes de assinar ({oQue}): rodou, sem avisos";
        static string Nomes(IReadOnlyList<RegraDaConferencia> rs) => string.Join(", ", rs.Distinct().OrderBy(r => r).Select(ConferenciaAntesDeAssinar.Rotulo));
        var frase = $"Conferência antes de assinar ({oQue}): {(feita.Avisos.Count == 1 ? "1 aviso" : $"{feita.Avisos.Count} avisos")} ({Nomes(feita.Avisos)})";
        if (feita.Dispensados.Count > 0) frase += $"; dispensados com \"Está certo\": {Nomes(feita.Dispensados)}";
        if (feita.EmAberto.Count > 0) frase += $"; seguiu com aviso em aberto: {Nomes(feita.EmAberto)}";
        return frase;
    }

    // ─────────────────────────── Buscar no prontuário ───────────────────────────

    public async Task<Resultado<ResultadoDaBuscaNoProntuario>> BuscarNoProntuarioAsync(Guid pacienteId, string? termo, int pagina = 1, CancellationToken ct = default)
    {
        var permissao = Usuario.Pode(PermissoesDoConsultorio.VerProntuario) ? PermissoesDoConsultorio.VerProntuario : PermissoesDoConsultorio.VerEImprimirEvolucoes;
        return await ExecutarAsync(permissao, async () =>
        {
            await ExigirRecursoAsync(RecursosDaEscrita.BuscarNoProntuario, ct).ConfigureAwait(false);
            // As mesmas regras de leitura do prontuário: o profissional ligado (ou quem vê o de todos) lê tudo; quem só tem
            // "Ver e imprimir evoluções" (a recepção) busca só nas evoluções, nunca nos documentos.
            var prontuario = await LeProntuarioInternoAsync(ct).ConfigureAwait(false);
            if (!prontuario && !Usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes)) throw new SemPermissaoException(FraseSemLeitura);
            if (!await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false))
            {
                throw new NaoEncontradoException("Paciente não encontrado: recarregue a tela.");
            }

            var limpo = RegrasDaBuscaNoProntuario.Termo(termo)
                ?? throw new RegraVioladaException($"Escreva ao menos {RegrasDaBuscaNoProntuario.TermoMinimo} letras para buscar.", "termo");
            var padrao = BuscaSemAcento.Padrao(limpo);
            var achados = new List<AchadoNoProntuario>();
            var total = await EvolucoesComAsync(pacienteId, limpo, padrao, prontuario, achados, ct).ConfigureAwait(false);
            if (prontuario) total += await DocumentosComAsync(pacienteId, limpo, padrao, achados, ct).ConfigureAwait(false);
            var resultado = RegrasDaBuscaNoProntuario.Paginar(limpo, achados, total, pagina, soEvolucoes: !prontuario);
            // LGPD: a busca mostra trechos do prontuário, então é leitura. O detalhe não leva o termo (pode ser clínico).
            RegistrarLeitura(pacienteId, prontuario ? OndeFoiLido.Historico : OndeFoiLido.Evolucoes, null,
                $"Busca no prontuário: {RegrasDaBuscaNoProntuario.Contagem(resultado).ToLower(PtBr)}{(resultado.Pagina > 1 ? $", página {resultado.Pagina}" : string.Empty)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return resultado;
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// As evoluções finalizadas (feitas aqui e importadas) com o termo na queixa, no texto ou num adendo, e na anamnese só para
    /// quem lê o prontuário: quem só tem "Ver e imprimir evoluções" (a recepção) busca nos campos que a lista de evoluções
    /// (ServicoDasEvolucoes) mostra a ela, e a anamnese não é um deles.
    /// </summary>
    private async Task<int> EvolucoesComAsync(Guid pacienteId, string termo, string padrao, bool comAnamnese, List<AchadoNoProntuario> achados, CancellationToken ct)
    {
        const RegexOptions SemCaixa = RegexOptions.IgnoreCase;
        var todosOsAdendos = Dados.Ler<AdendoDaEvolucao>();
        var doPaciente = Dados.Ler<AtendimentoClinico>().Where(x => x.PacienteId == pacienteId && x.Situacao == SituacaoDoAtendimentoClinico.Finalizado);
        var comOTermo = doPaciente.Where(x => (x.Evolucao != null && Regex.IsMatch(x.Evolucao, padrao, SemCaixa))
            || (x.Queixa != null && Regex.IsMatch(x.Queixa, padrao, SemCaixa)) || (comAnamnese && x.Anamnese != null && Regex.IsMatch(x.Anamnese, padrao, SemCaixa))
            || todosOsAdendos.Any(d => d.AtendimentoId == x.Id && Regex.IsMatch(d.Texto, padrao, SemCaixa)));
        var total = await Dados.ContarAsync(comOTermo, ct).ConfigureAwait(false);
        if (total == 0) return 0;
        var linhas = await Dados.ListarAsync(
            (from at in comOTermo
             join p in Dados.Ler<ProfissionalDaClinica>() on at.ProfissionalId equals p.Id
             orderby at.FinalizadoEm descending
             select new { at.Id, Em = at.FinalizadoEm ?? at.IniciadoEm ?? at.CriadoEm, at.Queixa, at.Anamnese, at.Evolucao, at.ImportadoDe, Profissional = p.Nome })
            .Take(RegrasDaBuscaNoProntuario.Limite), ct).ConfigureAwait(false);
        var ids = linhas.Select(l => l.Id).ToList();
        var adendos = (await Dados.ListarAsync(Dados.Ler<AdendoDaEvolucao>().Where(d => ids.Contains(d.AtendimentoId)).OrderBy(d => d.Em)
            .Select(d => new { d.AtendimentoId, d.Texto }), ct).ConfigureAwait(false)).ToLookup(d => d.AtendimentoId, d => d.Texto);
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        foreach (var l in linhas)
        {
            var (titulo, trecho) = PrimeiroTrecho(termo, [("Evolução", l.Evolucao), ("Queixa", l.Queixa), ("Anamnese", comAnamnese ? l.Anamnese : null), .. adendos[l.Id].Select(t => ("Adendo à evolução", (string?)t))]);
            if (trecho is not { } t) continue;
            achados.Add(new AchadoNoProntuario(TipoDoAchado.Evolucao, l.Id, l.Id, null, null, l.Em, autor(l.Profissional) ?? l.Profissional, titulo, t.Antes, t.Termo, t.Depois,
                l.ImportadoDe is { } sistema ? DocumentoImportado.Selo(sistema) : null));
        }

        return total;
    }

    /// <summary>Os documentos emitidos aqui (o conteúdo congelado na central) e os que vieram de outro sistema.</summary>
    private async Task<int> DocumentosComAsync(Guid pacienteId, string termo, string padrao, List<AchadoNoProntuario> achados, CancellationToken ct)
    {
        const RegexOptions SemCaixa = RegexOptions.IgnoreCase;
        var autor = await AutorDoRegistroClinico.ResolverAsync(Dados, ct).ConfigureAwait(false);
        var daCentral = Dados.Ler<DocumentoNaCentralDeDocumentos>().Where(d => d.PacienteId == pacienteId
            && (Regex.IsMatch(d.Conteudo, padrao, SemCaixa) || Regex.IsMatch(d.Titulo, padrao, SemCaixa)));
        var total = await Dados.ContarAsync(daCentral, ct).ConfigureAwait(false);
        if (total > 0)
        {
            var linhas = await Dados.ListarAsync(daCentral.OrderByDescending(d => d.EmitidoEm).Take(RegrasDaBuscaNoProntuario.Limite)
                .Select(d => new { d.Id, d.Tipo, d.OrigemId, d.AtendimentoId, d.EmitidoEm, d.Titulo, d.Conteudo, d.ProfissionalNome, d.CanceladoEm }), ct).ConfigureAwait(false);
            foreach (var d in linhas)
            {
                var (_, trecho) = PrimeiroTrecho(termo, [(d.Titulo, d.Conteudo), (d.Titulo, d.Titulo)]);
                if (trecho is not { } t) continue;
                achados.Add(new AchadoNoProntuario(TipoDoAchado.Documento, d.Id, d.AtendimentoId, d.OrigemId, d.Tipo, d.EmitidoEm, autor(d.ProfissionalNome) ?? d.ProfissionalNome,
                    d.Titulo, t.Antes, t.Termo, t.Depois, null, d.CanceladoEm is not null));
            }
        }

        var importados = Dados.Ler<DocumentoImportado>().Where(d => d.PacienteId == pacienteId
            && (Regex.IsMatch(d.Texto, padrao, SemCaixa) || Regex.IsMatch(d.Titulo, padrao, SemCaixa)));
        var deFora = await Dados.ContarAsync(importados, ct).ConfigureAwait(false);
        if (deFora > 0)
        {
            var linhas = await Dados.ListarAsync(importados.OrderByDescending(d => d.Em).Take(RegrasDaBuscaNoProntuario.Limite)
                .Select(d => new { d.Id, d.AtendimentoId, d.Em, d.Titulo, d.Texto, d.AutorNome, d.Sistema }), ct).ConfigureAwait(false);
            foreach (var d in linhas)
            {
                var (_, trecho) = PrimeiroTrecho(termo, [(d.Titulo, d.Texto), (d.Titulo, d.Titulo)]);
                if (trecho is not { } t) continue;
                achados.Add(new AchadoNoProntuario(TipoDoAchado.DocumentoImportado, d.Id, d.AtendimentoId, null, null, d.Em, d.AutorNome, d.Titulo, t.Antes, t.Termo, t.Depois,
                    DocumentoImportado.Selo(d.Sistema)));
            }
        }

        return total + deFora;
    }

    /// <summary>O primeiro campo que tem o termo, com o rótulo dele e o trecho.</summary>
    public static (string Titulo, (string Antes, string Termo, string Depois)? Trecho) PrimeiroTrecho(string termo, IEnumerable<(string Titulo, string? Texto)> campos)
    {
        ArgumentNullException.ThrowIfNull(campos);
        foreach (var (titulo, texto) in campos)
        {
            if (RegrasDaBuscaNoProntuario.Trecho(texto, termo) is { } t) return (titulo, t);
        }

        return (string.Empty, null);
    }

    private async Task ExigirRecursoAsync(string chave, CancellationToken ct)
    {
        if (!await RecursoNoMotor.LigadoAsync(recursos, chave, ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException("Este recurso está desligado em Configuração › Recursos.", (string?)null);
        }
    }
}
