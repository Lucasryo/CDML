using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Servicos;

public sealed record TipoParecido(Guid Id, string Nome, TipoDeAgendamento Natureza, bool MesmaNatureza);

/// <param name="Passam">Os preços que o tipo que fica ganha (cópia).</param>
/// <param name="Avisos">O que NÃO muda e a pessoa precisa saber antes de juntar.</param>
public sealed record PreviaDaJuncaoDeTipos(string Fica, string Sai, IReadOnlyList<string> Passam, IReadOnlyList<string> Avisos);

/// <summary>
/// v114 (dono, 05/12/2026; uso real: o mesmo serviço escrito de dois jeitos): avisar o parecido ao criar e juntar dois tipos.
/// Nada se apaga e nenhum dinheiro muda: o tipo que fica ganha uma CÓPIA dos preços que não tem, e o que sai fica desativado. Os
/// horários já marcados, as contas e o histórico continuam no tipo antigo, com o preço dele.
/// </summary>
public interface IJuntarTiposDeAtendimento
{
    /// <summary>Os tipos ativos com nome parecido (também o que só muda no começo, "Consulta de X" e "X").</summary>
    Task<IReadOnlyList<TipoParecido>> ParecidosAsync(string? nome, TipoDeAgendamento? natureza = null, Guid? exceto = null, CancellationToken ct = default);

    /// <summary>Os outros tipos ativos da mesma natureza, os parecidos primeiro.</summary>
    Task<IReadOnlyList<TipoParecido>> CandidatosAsync(Guid tipoId, CancellationToken ct = default);

    Task<Resultado<PreviaDaJuncaoDeTipos>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default);

    Task<Resultado> JuntarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default);
}

public sealed class ServicoDeJuntarTipos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IJuntarTiposDeAtendimento
{
    private const string Permissao = PermissoesDoParticular.ConfigurarTabelaDoParticular;

    private static bool Parecido(string? a, string? b) =>
        NomeDoTipo.Semelhantes(a, b) || (NomeDoTipo.Assunto(a) is { Length: > 0 } x && x == NomeDoTipo.Assunto(b));

    /// <summary>Quem cadastra serviço ou muda preço vê os nomes; os outros não leem nada.</summary>
    private bool PodeLer() => Usuario.Pode(Permissao) || Usuario.Pode(CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar);

    private async Task<List<TipoDeAtendimentoDaAgenda>> AtivosAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo), ct).ConfigureAwait(false)).Where(t => !t.ForaDoSistema).ToList();

    public async Task<IReadOnlyList<TipoParecido>> ParecidosAsync(string? nome, TipoDeAgendamento? natureza = null, Guid? exceto = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nome) || !PodeLer()) return [];
        return (await AtivosAsync(ct).ConfigureAwait(false)).Where(t => t.Id != exceto && Parecido(t.Nome, nome))
            .OrderBy(t => t.Nome, StringComparer.CurrentCulture)
            .Select(t => new TipoParecido(t.Id, t.Nome, t.Natureza, natureza is null || t.Natureza == natureza)).ToList();
    }

    public async Task<IReadOnlyList<TipoParecido>> CandidatosAsync(Guid tipoId, CancellationToken ct = default)
    {
        if (!PodeLer()) return [];
        var ativos = await AtivosAsync(ct).ConfigureAwait(false);
        if (ativos.FirstOrDefault(t => t.Id == tipoId) is not { } este) return [];
        return ativos.Where(t => t.Id != tipoId && t.Natureza == este.Natureza).OrderByDescending(t => Parecido(t.Nome, este.Nome)).ThenBy(t => t.Nome, StringComparer.CurrentCulture)
            .Select(t => new TipoParecido(t.Id, t.Nome, t.Natureza, true)).ToList();
    }

    public Task<Resultado<PreviaDaJuncaoDeTipos>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () => (await PlanoAsync(ficaId, saiId, ct).ConfigureAwait(false)).Previa, ct);

    public Task<Resultado> JuntarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            if (string.IsNullOrWhiteSpace(motivo)) throw new RegraVioladaException("Diga o motivo da junção.", "motivo");
            var (previa, copiar, sai) = await PlanoAsync(ficaId, saiId, ct).ConfigureAwait(false);
            foreach (var p in copiar)
            {
                var novo = PrecoDoParticular.Criar(p.Tipo, p.CodigoDoProcedimento, p.ProfissionalId, previa.Fica, p.Valor, p.VigenteDe > Hoje ? p.VigenteDe : Hoje, Autor, Agora,
                    null, ficaId, p.ConvenioId);
                Dados.Adicionar(novo);
                Auditar("particular.preco-copiado", nameof(PrecoDoParticular), novo.Id, $"Preço de {Dinheiro.Formatar(p.Valor)} copiado de {previa.Sai} para {previa.Fica}", motivo);
            }

            sai.Desativar(Autor, Agora);
            Auditar("agenda.tipo-juntado", nameof(TipoDeAtendimentoDaAgenda), saiId, $"Tipo {previa.Sai} juntado em {previa.Fica} e desativado ({copiar.Count} preço(s) copiado(s))", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<(PreviaDaJuncaoDeTipos Previa, List<PrecoDoParticular> Copiar, TipoDeAtendimentoDaAgenda Sai)> PlanoAsync(Guid ficaId, Guid saiId, CancellationToken ct)
    {
        if (ficaId == saiId) throw new RegraVioladaException("Escolha dois tipos diferentes.", "tipo");
        var tipos = await Dados.ListarAsync(Dados.Consultar<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == ficaId || t.Id == saiId), ct).ConfigureAwait(false);
        var fica = tipos.FirstOrDefault(t => t.Id == ficaId);
        var sai = tipos.FirstOrDefault(t => t.Id == saiId);
        if (fica is not { Ativo: true, ForaDoSistema: false } || sai is not { Ativo: true, ForaDoSistema: false })
            throw new RegraVioladaException("Os dois tipos precisam estar ativos: recarregue a tela.", "tipo");
        if (fica.Natureza != sai.Natureza)
            throw new RegraVioladaException("Só se juntam tipos da mesma natureza (consulta, retorno, exame ou sessão): a guia muda com ela.", "tipo");

        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.TipoDeAtendimentoId == ficaId || p.TipoDeAtendimentoId == saiId), ct).ConfigureAwait(false);
        var vigentes = precos.Where(p => p.VigenteAte is null).ToList();
        var convenios = (await Dados.ListarAsync(
            from cv in Dados.Ler<CDML.Dominio.Faturamento.ConvenioDeFaturamento>()
            join cp in Dados.Ler<CDML.Dominio.Cadastros.Contraparte>() on cv.ContraparteId equals cp.Id
            select new { cv.Id, cp.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
        string Tabela(PrecoDoParticular p) => (p.ConvenioId is { } c ? convenios.GetValueOrDefault(c, "convênio") : "Particular") + (p.ProfissionalId is null ? string.Empty : " (de um profissional)");

        var passam = new List<string>();
        var avisos = new List<string>();
        var copiar = new List<PrecoDoParticular>();
        foreach (var p in vigentes.Where(p => p.TipoDeAtendimentoId == saiId).OrderBy(Tabela, StringComparer.CurrentCulture))
        {
            var dele = vigentes.FirstOrDefault(x => x.TipoDeAtendimentoId == ficaId && x.ConvenioId == p.ConvenioId && x.ProfissionalId == p.ProfissionalId
                && x.CodigoDoProcedimento == p.CodigoDoProcedimento);
            if (dele is null)
            {
                copiar.Add(p);
                passam.Add($"{Tabela(p)}: {Dinheiro.Formatar(p.Valor)} passa a valer em {fica.Nome}.");
            }
            else if (dele.Valor != p.Valor)
            {
                avisos.Add($"{Tabela(p)}: vale o preço de {fica.Nome} ({Dinheiro.Formatar(dele.Valor)}), não o de {sai.Nome} ({Dinheiro.Formatar(p.Valor)}).");
            }
        }

        var hoje = Hoje;
        if (await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.TipoDeAtendimentoId == saiId && a.Data >= hoje
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false) is > 0 and var marcados)
            avisos.Add($"{marcados} horário(s) já marcado(s) continuam em {sai.Nome}, com o preço de antes.");
        if (await Dados.ContarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.TipoDeAtendimentoId == saiId), ct).ConfigureAwait(false) is > 0 and var regras)
            avisos.Add($"{regras} regra(s) de repasse são de {sai.Nome} e não valem para {fica.Nome}: confira em Valores e repasse do profissional.");
        if (await Dados.ContarAsync(Dados.Ler<PacoteDoCatalogo>().Where(p => p.TipoDeAtendimentoId == saiId && p.EncerradoEm == null), ct).ConfigureAwait(false) is > 0 and var pacotes)
            avisos.Add($"{pacotes} pacote(s) à venda usam {sai.Nome}: confira em Serviços e preços.");

        return (new PreviaDaJuncaoDeTipos(fica.Nome, sai.Nome, passam, avisos), copiar, sai);
    }
}
