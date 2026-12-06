using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Portal;

/// <summary>O link que a recepção copia para o paciente. <paramref name="Token"/> só existe nesta resposta: o banco guarda o hash.</summary>
public sealed record LinkDoOrcamento(Guid EnvioId, string Token, string Caminho, DateOnly ValidoAte);

/// <summary>
/// Onde está o orçamento enviado ao portal, para a barra de passos da recepção (enviado › visto › aceito/recusado › pago).
/// <paramref name="Pago"/> vem do fluxo de sempre (o recebimento no balcão do horário convertido ou a conta do pacote quitada); o
/// PIX gerado no portal não marca pago. O endereço de rede (IP) do aceite não vem aqui de propósito (LGPD): fica só no envio, como
/// prova da concordância, e não aparece na tela do dia a dia (ver docs/decisoes/orcamento-aceito-no-portal.md).
/// </summary>
public sealed record AndamentoDoOrcamentoNoPortal(Guid OrcamentoId, Guid EnvioId, PassoDoOrcamentoNoPortal Passo, bool Pago, bool Revogado, bool LinkVale,
    DateTimeOffset EnviadoEm, string EnviadoPor, DateTimeOffset? VistoEm, DateTimeOffset? AceitoEm, DateTimeOffset? RecusadoEm, string? MotivoDaRecusa,
    DateTimeOffset? RevogadoEm)
{
    /// <summary>Quantos dos 4 passos já foram: enviado (1), visto (2), decidido (3), pago (4).</summary>
    public int Feitos => Pago ? 4 : Passo switch
    {
        PassoDoOrcamentoNoPortal.Aceito or PassoDoOrcamentoNoPortal.Recusado => 3,
        PassoDoOrcamentoNoPortal.Visto => 2,
        _ => 1,
    };
}

/// <summary>Os andamentos (o último envio de cada orçamento) e os pacientes que têm acesso ativo ao portal (só eles recebem o link).</summary>
/// <c>Desligado</c> (v115, revisão): Orçamentos ou o portal estão desligados; a tela não oferece o envio e diz o porquê.
public sealed record AndamentosDosOrcamentos(IReadOnlyDictionary<Guid, AndamentoDoOrcamentoNoPortal> PorOrcamento, IReadOnlySet<Guid> PacientesComPortal, bool Desligado = false);

/// <summary>Um orçamento aceito pelo portal que ainda espera a recepção (converter em horário ou pacote, ou receber).</summary>
public sealed record OrcamentoAceitoParaResolver(Guid OrcamentoId, int Numero, Guid PacienteId, string Paciente, decimal Total, DateTimeOffset AceitoEm);

/// <summary>O que o paciente pode fazer com o orçamento aberto no portal.</summary>
public enum SituacaoDoOrcamentoNoPortal
{
    PodeDecidir = 1,
    Aceito = 2,
    Recusado = 3,
    Vencido = 4,
    Cancelado = 5,
    ResolvidoNaRecepcao = 6,
}

/// <summary>
/// O orçamento como o paciente vê no portal: o que foi congelado no envio. <paramref name="Pix"/> só depois do aceite, com o PIX ligado
/// e ainda não pago; <paramref name="SemPix"/> diz por que não há PIX quando a clínica não configurou a chave.
/// </summary>
public sealed record OrcamentoNoPortal(Guid EnvioId, int Numero, IReadOnlyList<ItemCongeladoDoOrcamento> Itens, decimal Subtotal, decimal Desconto, decimal Total,
    DateOnly ValidoAte, string? Condicoes, string Texto, SituacaoDoOrcamentoNoPortal Situacao, string? Frase, DateTimeOffset? AceitoEm, DateTimeOffset? RecusadoEm,
    bool Pago, PixGerado? Pix, string? SemPix);

/// <summary>
/// Orçamento aceito pelo paciente no portal (docs/decisoes/orcamento-aceito-no-portal.md). A recepção envia e revoga (permissão de
/// agendar, a mesma de converter o orçamento); o paciente abre, aceita ou recusa, sempre pelo paciente DA SESSÃO do portal: o link de
/// outro paciente responde como se não existisse.
/// </summary>
public interface IServicoDoOrcamentoNoPortal
{
    /// <summary>
    /// Gera o link do portal para o paciente aceitar. Enviar de novo revoga o link anterior, mas só o que a pessoa viu na tela
    /// (<paramref name="envioQueSubstitui"/>): com outro link ativo (outra aba acabou de gerar), recusa sem revogar nada.
    /// </summary>
    Task<Resultado<LinkDoOrcamento>> EnviarAsync(Guid orcamentoId, Guid? envioQueSubstitui = null, CancellationToken ct = default);

    /// <summary>Cancela o link ativo do orçamento (o paciente vê "link cancelado pela clínica").</summary>
    Task<Resultado> RevogarAsync(Guid orcamentoId, CancellationToken ct = default);

    Task<AndamentosDosOrcamentos> AndamentosAsync(CancellationToken ct = default);

    /// <summary>Os aceites que esperam a recepção (o orçamento continua em aberto): viram aviso na central.</summary>
    Task<IReadOnlyList<OrcamentoAceitoParaResolver>> AceitosParaResolverAsync(CancellationToken ct = default);

    /// <summary>O orçamento do link, só para o paciente da sessão; marca "visto" na primeira vez. Nulo: não existe ou não é dele.</summary>
    Task<OrcamentoNoPortal?> AbrirAsync(Guid pacienteId, string? token, CancellationToken ct = default);

    /// <param name="endereco">O endereço de origem do pedido, já resolvido pelo servidor.</param>
    Task<Resultado> AceitarAsync(Guid pacienteId, string? token, string? endereco, CancellationToken ct = default);

    Task<Resultado> RecusarAsync(Guid pacienteId, string? token, string? motivo, string? endereco, CancellationToken ct = default);
}

public sealed class ServicoDoOrcamentoNoPortal(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, IGeradorDePix pix,
    IServicoDeRecursos? recursos = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoOrcamentoNoPortal
{
    /// <summary>O caminho do link no portal; o token vem no fim (opaco: nada do paciente no endereço).</summary>
    public const string CaminhoDoLink = "/portal/orcamento/";

    public const string FraseNaoEncontrado = "Orçamento não encontrado. Confira o link ou peça um novo à recepção.";
    public const string FraseResolvido = "Este orçamento já foi resolvido na recepção.";
    public const string FraseConvertido = "O atendimento já foi marcado: o pagamento é feito na recepção, pela conta do atendimento.";
    public const string FraseSemPortal = "O paciente ainda não tem acesso ao portal: gere o acesso na ficha dele e gere o link de novo.";
    public const string FraseDesligado = "Orçamentos ou o portal do paciente estão desligados nesta clínica: o Master liga em Configuração › Recursos.";

    /// <summary>Quem assina a trilha quando o ato é do paciente, pelo portal.</summary>
    public static readonly Autor PeloPaciente = new(null, "Paciente, pelo portal");

    // ═════════════ O lado da recepção ═════════════

    public Task<Resultado<LinkDoOrcamento>> EnviarAsync(Guid orcamentoId, Guid? envioQueSubstitui = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            if (!await LigadoAsync(ct).ConfigureAwait(false)) throw new RegraVioladaException(FraseDesligado, "orcamento");
            var o = await ObterAsync(Dados.Consultar<OrcamentoDoParticular>().Where(x => x.Id == orcamentoId), "Orçamento não encontrado.", "orcamento", ct).ConfigureAwait(false);
            EnvioDoOrcamento.ConferirSeEnvia(o, Hoje);   // vencido ou resolvido diz isso antes de "já há link" (v115, revisão)
            if (o.PacienteId is { } pid
                && !await Dados.ExisteAsync(Dados.Ler<AcessoDoPaciente>().Where(a => a.PacienteId == pid && a.Ativo), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException(FraseSemPortal, "paciente");
            }

            var anteriores = await Dados.ListarAsync(Dados.Consultar<EnvioDoOrcamento>().Where(e => e.OrcamentoId == orcamentoId && e.RevogadoEm == null), ct).ConfigureAwait(false);
            if (anteriores.FirstOrDefault(e => e.AceitoEm is not null) is not null) throw new RegraVioladaException("O paciente já aceitou este orçamento pelo portal.", "orcamento");
            // Orçamento vencido não se envia (a regra do domínio diz "venceu"): vem antes da conferência de link, que mandaria "outro link ativo".
            var token = EnvioDoOrcamento.GerarToken();
            var envio = EnvioDoOrcamento.Enviar(o, EnvioDoOrcamento.Hash(token), Hoje, Autor, Agora);
            // Duas abas: só se revoga o link que a pessoa viu na tela; o que outra recepcionista acabou de gerar não some em silêncio.
            if (anteriores.Count > 0 && (envioQueSubstitui is not { } visto || anteriores.All(e => e.Id != visto)))
            {
                throw new RegraVioladaException(FraseJaHaLinkAtivo, "orcamento");
            }

            foreach (var e in anteriores) e.Revogar(Autor, Agora);

            Dados.Adicionar(envio);
            Auditar("recepcao.orcamento-enviado-ao-portal", nameof(OrcamentoDoParticular), o.Id,
                $"Orçamento nº {o.Numero} enviado ao portal do paciente: {Moeda(envio.Total)}, válido até {envio.ValidoAte:dd/MM/yyyy}"
                + (anteriores.Count > 0 ? "; o link anterior foi cancelado" : string.Empty));
            // Duas telas trocaram o mesmo link ao mesmo tempo: a versão do envio anterior segurou esta. Quem perdeu ouve o que fazer.
            await SalvarDizendoAsync(FraseJaHaLinkAtivo, ct).ConfigureAwait(false);
            return new LinkDoOrcamento(envio.Id, token, CaminhoDoLink + token, envio.ValidoAte);
        }, ct);

    public Task<Resultado> RevogarAsync(Guid orcamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var o = await ObterAsync(Dados.Ler<OrcamentoDoParticular>().Where(x => x.Id == orcamentoId), "Orçamento não encontrado.", "orcamento", ct).ConfigureAwait(false);
            var ativos = await Dados.ListarAsync(Dados.Consultar<EnvioDoOrcamento>().Where(e => e.OrcamentoId == orcamentoId && e.RevogadoEm == null), ct).ConfigureAwait(false);
            if (ativos.Count == 0) throw new RegraVioladaException("Este orçamento não tem link ativo no portal.", "orcamento");
            foreach (var e in ativos) e.Revogar(Autor, Agora);
            Auditar("recepcao.orcamento-link-cancelado", nameof(OrcamentoDoParticular), o.Id, $"Link do orçamento nº {o.Numero} no portal cancelado");
            await SalvarDizendoAsync(ServicoDaRecepcaoV8A.FraseOrcamentoMudou, ct).ConfigureAwait(false);
        }, ct);

    public async Task<AndamentosDosOrcamentos> AndamentosAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        // Os envios dos orçamentos da página da tela, numa consulta só (a página vira subconsulta): um orçamento antigo da página
        // não perde a barra de passos por haver muitos envios mais novos de outros orçamentos.
        var daPagina = ServicoDaRecepcaoV8A.PaginaDeOrcamentos(Dados.Ler<OrcamentoDoParticular>()).Select(o => o.Id);
        var envios = await Dados.ListarAsync(Dados.Ler<EnvioDoOrcamento>().Where(e => daPagina.Contains(e.OrcamentoId))
            .OrderByDescending(e => e.EnviadoEm).ThenByDescending(e => e.Id), ct).ConfigureAwait(false);
        var ultimos = envios.GroupBy(e => e.OrcamentoId).Select(g => g.First()).ToList();
        var pagos = await PagosAsync(ultimos.Where(e => e.AceitoEm is not null).Select(e => e.OrcamentoId).ToList(), ct).ConfigureAwait(false);
        var comPortal = (await Dados.ListarAsync(Dados.Ler<AcessoDoPaciente>().Where(a => a.Ativo).Select(a => a.PacienteId), ct).ConfigureAwait(false)).ToHashSet();
        var porOrcamento = ultimos.ToDictionary(e => e.OrcamentoId, e => Andamento(e, pagos.Contains(e.OrcamentoId)));
        return new AndamentosDosOrcamentos(porOrcamento, comPortal, !await LigadoAsync(ct).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<OrcamentoAceitoParaResolver>> AceitosParaResolverAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var linhas = await Dados.ListarAsync(
            from e in Dados.Ler<EnvioDoOrcamento>().Where(e => e.AceitoEm != null && e.RevogadoEm == null)
            join o in Dados.Ler<OrcamentoDoParticular>().Where(o => o.Situacao == SituacaoDoOrcamento.Aberto) on e.OrcamentoId equals o.Id
            select new { e.OrcamentoId, e.NumeroDoOrcamento, e.PacienteId, o.Nome, e.Total, AceitoEm = e.AceitoEm!.Value }, ct).ConfigureAwait(false);
        return linhas.OrderBy(l => l.AceitoEm).Select(l => new OrcamentoAceitoParaResolver(l.OrcamentoId, l.NumeroDoOrcamento, l.PacienteId, l.Nome, l.Total, l.AceitoEm)).ToList();
    }

    private static AndamentoDoOrcamentoNoPortal Andamento(EnvioDoOrcamento e, bool pago) =>
        new(e.OrcamentoId, e.Id, e.Passo, pago, e.Revogado, !e.Revogado && !e.Decidido, e.EnviadoEm, e.EnviadoPorNome, e.VistoEm, e.AceitoEm, e.RecusadoEm,
            e.MotivoDaRecusa, e.RevogadoEm);

    /// <summary>
    /// Pago pelo fluxo de sempre: o horário em que o orçamento virou tem recebimento no balcão (não estornado), ou o pacote vendido a
    /// partir dele tem a conta quitada. O PIX do portal sozinho não marca pago: a baixa é da conciliação ou do balcão.
    /// </summary>
    private async Task<HashSet<Guid>> PagosAsync(IReadOnlyList<Guid> orcamentos, CancellationToken ct)
    {
        var pagos = new HashSet<Guid>();
        if (orcamentos.Count == 0) return pagos;
        var ligados = await Dados.ListarAsync(Dados.Ler<OrcamentoDoParticular>().Where(o => orcamentos.Contains(o.Id) && o.Situacao == SituacaoDoOrcamento.Convertido)
            .Select(o => new { o.Id, o.AgendamentoId, o.PacoteId }), ct).ConfigureAwait(false);
        var horarios = ligados.Where(l => l.AgendamentoId is not null).Select(l => l.AgendamentoId!.Value).ToList();
        if (horarios.Count > 0)
        {
            var recebidos = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => horarios.Contains(r.AgendamentoId) && r.EstornadoEm == null)
                .Select(r => r.AgendamentoId), ct).ConfigureAwait(false)).ToHashSet();
            pagos.UnionWith(ligados.Where(l => l.AgendamentoId is { } a && recebidos.Contains(a)).Select(l => l.Id));
        }

        var pacotes = ligados.Where(l => l.PacoteId is not null).Select(l => l.PacoteId!.Value).ToList();
        if (pacotes.Count > 0)
        {
            var titulos = await Dados.ListarAsync(Dados.Ler<PacoteDoPaciente>().Where(p => pacotes.Contains(p.Id) && p.CanceladoEm == null).Select(p => new { p.Id, p.TituloId }), ct)
                .ConfigureAwait(false);
            var ids = titulos.Select(t => t.TituloId).ToList();
            var quitados = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => ids.Contains(t.Id) && t.CanceladoEm == null), ct).ConfigureAwait(false))
                .Where(t => t.Parcelas.Sum(p => p.Saldo) <= 0).Select(t => t.Id).ToHashSet();
            var pacotesPagos = titulos.Where(t => quitados.Contains(t.TituloId)).Select(t => t.Id).ToHashSet();
            pagos.UnionWith(ligados.Where(l => l.PacoteId is { } p && pacotesPagos.Contains(p)).Select(l => l.Id));
        }

        return pagos;
    }

    // ═════════════ O lado do paciente (portal) ═════════════

    public async Task<OrcamentoNoPortal?> AbrirAsync(Guid pacienteId, string? token, CancellationToken ct = default)
    {
        if (!EnvioDoOrcamento.FormaDeToken(token)) return null;
        if (!await LigadoAsync(ct).ConfigureAwait(false)) return null;
        var hash = EnvioDoOrcamento.Hash(token!);
        var envio = await Dados.PrimeiroAsync(Dados.Consultar<EnvioDoOrcamento>().Where(e => e.HashDoToken == hash && e.PacienteId == pacienteId), ct).ConfigureAwait(false);
        if (envio is null) return null;
        var o = await Dados.PrimeiroAsync(Dados.Ler<OrcamentoDoParticular>().Where(x => x.Id == envio.OrcamentoId), ct).ConfigureAwait(false);
        if (o is null) return null;

        if (envio.MarcarVisto(Agora))
        {
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.orcamento-visto", nameof(OrcamentoDoParticular), o.Id,
                $"Orçamento nº {envio.NumeroDoOrcamento} aberto pelo paciente no portal", null, PeloPaciente, Agora));
            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
            catch (GravacaoConcorrenteException)
            {
                // A recepção revogou (ou o paciente decidiu noutra aba) no mesmo instante: o "visto" fica para a próxima abertura.
                Dados.Descartar();
                envio = await Dados.PrimeiroAsync(Dados.Ler<EnvioDoOrcamento>().Where(e => e.Id == envio.Id), ct).ConfigureAwait(false);
                if (envio is null) return null;
            }
        }

        var pago = envio.AceitoEm is not null && (await PagosAsync([o.Id], ct).ConfigureAwait(false)).Count > 0;
        var (situacao, frase) = Situacao(envio, o);
        PixGerado? pixGerado = null;
        string? semPix = null;
        if (situacao == SituacaoDoOrcamentoNoPortal.Aceito && !pago && o.Situacao == SituacaoDoOrcamento.Convertido)
        {
            // Convertido em horário ou pacote: o pagamento vai pela conta de lá. Um PIX do orçamento aqui seria cobrança em dobro.
            semPix = FraseConvertido;
        }
        else if (situacao == SituacaoDoOrcamentoNoPortal.Aceito && !pago && o.Situacao == SituacaoDoOrcamento.Aberto && envio.Total > 0
            && await PixLigadoAsync(ct).ConfigureAwait(false))
        {
            var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoFinanceiro>(), ct).ConfigureAwait(false);
            if (config is null || string.IsNullOrWhiteSpace(config.ChavePix) || string.IsNullOrWhiteSpace(config.NomeDoRecebedor) || string.IsNullOrWhiteSpace(config.CidadeDoRecebedor))
            {
                semPix = "O pagamento por PIX ainda não está ligado na clínica: pague na recepção.";
            }
            else
            {
                // O valor exato congelado no envio; o identificador começa por "O" (orçamento) e leva o envio.
                pixGerado = pix.Gerar(new CobrancaPix(config.ChavePix, config.NomeDoRecebedor, config.CidadeDoRecebedor, envio.Total, $"O{envio.Id:N}"[..25], null));
            }
        }

        // Link cancelado ou vencido sem decisão: só a frase (v115, revisão: itens e valores apareciam no link antigo ou encaminhado).
        if (SemConteudo(situacao)) return new(envio.Id, envio.NumeroDoOrcamento, [], 0m, 0m, 0m, envio.ValidoAte, null, string.Empty, situacao, frase, null, null, false, null, null);

        return new OrcamentoNoPortal(envio.Id, envio.NumeroDoOrcamento, envio.Itens(), envio.Subtotal, envio.Desconto, envio.Total, envio.ValidoAte, envio.Condicoes,
            envio.TextoCongelado, situacao, frase, envio.AceitoEm, envio.RecusadoEm, pago, pixGerado, semPix);
    }

    /// <summary>A situação em que o portal não mostra itens, valores, condições nem texto: o link cancelado e o vencido sem decisão.</summary>
    public static bool SemConteudo(SituacaoDoOrcamentoNoPortal situacao) => situacao is SituacaoDoOrcamentoNoPortal.Cancelado or SituacaoDoOrcamentoNoPortal.Vencido;

    /// <summary>
    /// A situação lê o envio E o orçamento: o aceite do paciente só vale enquanto a recepção não resolveu de outro jeito. Recusado pela
    /// clínica (mesmo depois do aceite) é "resolvido na recepção", sem PIX; convertido segue aceito, mas o PIX do orçamento não aparece.
    /// </summary>
    private (SituacaoDoOrcamentoNoPortal, string?) Situacao(EnvioDoOrcamento e, OrcamentoDoParticular o)
    {
        if (e.RecusadoEm is not null) return (SituacaoDoOrcamentoNoPortal.Recusado, null);
        if (o.Situacao == SituacaoDoOrcamento.Recusado) return (SituacaoDoOrcamentoNoPortal.ResolvidoNaRecepcao, FraseResolvido);
        if (e.AceitoEm is not null) return (SituacaoDoOrcamentoNoPortal.Aceito, null);
        if (o.Situacao != SituacaoDoOrcamento.Aberto) return (SituacaoDoOrcamentoNoPortal.ResolvidoNaRecepcao, FraseResolvido);
        var recusa = e.PorQueNaoAceita(o, Hoje);
        if (recusa is null) return (SituacaoDoOrcamentoNoPortal.PodeDecidir, null);
        if (e.Revogado) return (SituacaoDoOrcamentoNoPortal.Cancelado, recusa);
        return o.Situacao == SituacaoDoOrcamento.Aberto ? (SituacaoDoOrcamentoNoPortal.Vencido, recusa) : (SituacaoDoOrcamentoNoPortal.ResolvidoNaRecepcao, recusa);
    }

    public Task<Resultado> AceitarAsync(Guid pacienteId, string? token, string? endereco, CancellationToken ct = default) =>
        DecidirAsync(pacienteId, token, aceite: true, (e, o) =>
        {
            if (!e.Aceitar(o, Hoje, Agora, endereco)) return false;
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.orcamento-aceito", nameof(OrcamentoDoParticular), o.Id,
                $"Orçamento nº {e.NumeroDoOrcamento} aceito pelo paciente no portal: {Moeda(e.Total)} (texto {e.ImpressaoDoTexto[..16]})", null, PeloPaciente, Agora));
            return true;
        }, ct);

    public Task<Resultado> RecusarAsync(Guid pacienteId, string? token, string? motivo, string? endereco, CancellationToken ct = default) =>
        DecidirAsync(pacienteId, token, aceite: false, (e, o) =>
        {
            if (!e.Recusar(o, motivo, Hoje, Agora, endereco)) return false;
            // O motivo é texto livre do paciente: fica no envio, não na trilha (que só diz que houve motivo).
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.orcamento-recusado", nameof(OrcamentoDoParticular), o.Id,
                $"Orçamento nº {e.NumeroDoOrcamento} recusado pelo paciente no portal{(e.MotivoDaRecusa is null ? string.Empty : ", com motivo")}", null, PeloPaciente, Agora));
            return true;
        }, ct);

    /// <summary>
    /// Aceite e recusa: o envio do paciente da sessão, o ato no domínio e a trilha no mesmo salvamento. O toque duplo não grava duas vezes:
    /// o domínio devolve falso (já feito) e, se os dois chegarem juntos, a versão da linha segura o segundo, que relê e responde igual.
    /// </summary>
    private async Task<Resultado> DecidirAsync(Guid pacienteId, string? token, bool aceite, Func<EnvioDoOrcamento, OrcamentoDoParticular, bool> ato, CancellationToken ct)
    {
        if (!EnvioDoOrcamento.FormaDeToken(token)) return Resultado.Falha(FraseNaoEncontrado, "orcamento");
        // Com Orçamentos ou o portal desligado, o link já enviado não aceita: seria um aceite que ninguém na recepção vê.
        if (!await LigadoAsync(ct).ConfigureAwait(false)) return Resultado.Falha(FraseNaoEncontrado, "orcamento");
        var hash = EnvioDoOrcamento.Hash(token!);
        try
        {
            var e = await Dados.PrimeiroAsync(Dados.Consultar<EnvioDoOrcamento>().Where(x => x.HashDoToken == hash && x.PacienteId == pacienteId), ct).ConfigureAwait(false);
            if (e is null) return Resultado.Falha(FraseNaoEncontrado, "orcamento");
            var o = await Dados.PrimeiroAsync(Dados.Consultar<OrcamentoDoParticular>().Where(x => x.Id == e.OrcamentoId), ct).ConfigureAwait(false);
            if (o is null) return Resultado.Falha(FraseNaoEncontrado, "orcamento");
            if (aceite && e.RecusadoEm is not null) return Resultado.Falha(FraseJaRecusou, "orcamento");
            if (!aceite && e.AceitoEm is not null) return Resultado.Falha(FraseJaAceitou, "orcamento");
            if (ato(e, o)) await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return Resultado.Ok();
        }
        catch (RegraVioladaException ex)
        {
            Dados.Descartar();
            return Resultado.Falha(ex.Message, ex.Campo);
        }
        catch (GravacaoConcorrenteException)
        {
            Dados.Descartar();
            // Dois toques juntos: o primeiro gravou o mesmo ato, e o segundo responde como ele (nada gravado duas vezes).
            var agora = await Dados.PrimeiroAsync(Dados.Ler<EnvioDoOrcamento>().Where(x => x.HashDoToken == hash && x.PacienteId == pacienteId), ct).ConfigureAwait(false);
            if (agora is not null && (aceite ? agora.AceitoEm : agora.RecusadoEm) is not null) return Resultado.Ok();
            // Aceitou numa aba e recusou na outra: a decisão contrária já está gravada; a frase diz isso, não culpa a clínica.
            if (agora?.AceitoEm is not null) return Resultado.Falha(FraseJaAceitou, "orcamento", MotivoDaFalha.Conflito);
            if (agora?.RecusadoEm is not null) return Resultado.Falha(FraseJaRecusou, "orcamento", MotivoDaFalha.Conflito);
            return Resultado.Falha("A clínica acabou de mexer neste orçamento. Recarregue a página e confira.", "orcamento", MotivoDaFalha.Conflito);
        }
    }

    /// <summary>Dois envios ao mesmo tempo: o índice de um link ativo por orçamento segura o segundo (IX_portal_orcamentos_enviados_UmLinkAtivo).</summary>
    protected override string FraseDeRepetido(string? indice) =>
        indice?.Contains("UmLinkAtivo", StringComparison.Ordinal) == true ? FraseJaHaLinkAtivo : base.FraseDeRepetido(indice);

    public const string FraseJaHaLinkAtivo = "Outro link deste orçamento acabou de ser gerado (talvez em outra aba). Copie de lá ou toque em “Gerar link novo”.";
    public const string FraseJaAceitou = "Você já aceitou este orçamento. Para mudar, fale com a recepção.";
    public const string FraseJaRecusou = "Você já recusou este orçamento. Para mudar, fale com a recepção.";

    /// <summary>
    /// O orçamento no portal só vale com os dois recursos ligados: Orçamentos (nasce desligado) e o Portal do paciente. A pergunta é da
    /// instalação (o paciente não é usuário). Sem o serviço de recursos (teste de unidade), ligado; com a leitura falhando, DESLIGADO:
    /// aqui o padrão seguro é não aceitar, porque um aceite gravado com Orçamentos desligado ninguém na recepção vê.
    /// </summary>
    private async Task<bool> LigadoAsync(CancellationToken ct)
    {
        if (recursos is null) return true;
        try
        {
            return await recursos.EstaLigadoParaAsync(CatalogoDeRecursos.Orcamentos, null, ct).ConfigureAwait(false)
                && await recursos.EstaLigadoParaAsync(CatalogoDeRecursos.PortalDoPaciente, null, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // a leitura que falha vira desligado (o seguro aqui): o paciente vê "não encontrado" e nada é gravado
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
#pragma warning restore CA1031
    }

    private async Task<bool> PixLigadoAsync(CancellationToken ct)
    {
        if (recursos is null) return true;
        try
        {
            return await recursos.EstaLigadoParaAsync(CatalogoDeRecursos.PixNoPortal, null, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // como nos avisos do paciente: a leitura do recurso que falha vira o padrão (ligado); o PIX só é gerado com a chave configurada
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
#pragma warning restore CA1031
    }
}
