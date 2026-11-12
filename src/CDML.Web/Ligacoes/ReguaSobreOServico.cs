using CDML.Aplicacao.Cobranca;
using CDML.Web.Contratos;
using R = CDML.Dominio.Cobranca;
using T = CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>
/// A régua de cobrança da tela sobre os serviços da régua (ConsultasDaCobranca, ConfiguracaoDaRegua, AcoesDaEquipe).
/// Só tradução: horário, limites, cadência, faixas, pendências e avisos de tom vêm prontos da régua.
/// </summary>
public sealed class ReguaSobreOServico(ConsultasDaCobranca consultas, ConfiguracaoDaRegua configuracao, AcoesDaEquipe acoes) : IReguaDeCobranca
{
    /// <summary>Assunto quando a tela não manda um (etapa de WhatsApp ou aviso não tem o campo; o e-mail de reserva precisa de um).</summary>
    public const string AssuntoPadrao = "Pagamento em aberto — {clinica}";

    /// <summary>Texto curto de partida para etapa nova de e-mail (o WhatsApp de reserva, quando o paciente não autoriza e-mail).</summary>
    public const string TextoCurtoPadrao = "Olá, {primeiro_nome}. Aqui é da {clinica}. Consta em aberto o valor de {valor}, com vencimento em {vencimento}.";

    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static T.CanalDeCobranca Canal(R.CanalDeCobranca c) => c switch
    {
        R.CanalDeCobranca.TarefaWhatsApp => T.CanalDeCobranca.TarefaDeWhatsApp,
        R.CanalDeCobranca.AvisoInterno => T.CanalDeCobranca.AvisoInterno,
        _ => T.CanalDeCobranca.Email
    };

    private static R.CanalDeCobranca Canal(T.CanalDeCobranca c) => c switch
    {
        T.CanalDeCobranca.TarefaDeWhatsApp => R.CanalDeCobranca.TarefaWhatsApp,
        T.CanalDeCobranca.AvisoInterno => R.CanalDeCobranca.AvisoInterno,
        _ => R.CanalDeCobranca.Email
    };

    private static ResultadoDaAcao Acao(ResultadoDaCobranca r) => r.Ok ? ResultadoDaAcao.Feito(r.Mensagem) : ResultadoDaAcao.Recusado(r.Mensagem);

    public async Task<ConfiguracaoDaReguaNaTela> ConfiguracaoAsync(CancellationToken ct = default)
    {
        var r = await configuracao.ObterAsync(ct);
        return new(r.Ligada, r.InicioDoEnvio, r.FimDoEnvio, r.MaximoPorSemana, r.EmailConfigurado, r.Pendencias,
            r.Etapas.OrderBy(e => e.Dias).Select(e => new EtapaDaRegua(e.Id, e.Nome, e.Dias, e.Quando, Canal(e.Canal), e.Ligada, e.Assunto, TextoDoCanal(e), e.AvisosDeTom)).ToList(),
            r.Variaveis);
    }

    /// <summary>A tela edita UM texto: o do canal da etapa (e-mail: o texto longo; WhatsApp e aviso: o curto).</summary>
    private static string TextoDoCanal(EtapaVisao e) => e.Canal == R.CanalDeCobranca.Email ? e.Texto : e.TextoCurto;

    /// <summary>
    /// O comando da tela vira os dados da etapa sem perder o que a tela não mostra: o outro texto (o e-mail
    /// de uma etapa de WhatsApp, ou o WhatsApp de reserva de uma etapa de e-mail) e o assunto continuam os da etapa.
    /// </summary>
    private async Task<DadosDaEtapa> DadosAsync(ComandoDeEtapa e, CancellationToken ct)
    {
        var canal = Canal(e.Canal ?? T.CanalDeCobranca.Email);
        var texto = e.Texto?.Trim() ?? string.Empty;
        var atual = e.Id is { } id ? (await configuracao.ObterAsync(ct)).Etapas.FirstOrDefault(x => x.Id == id) : null;
        var assunto = !string.IsNullOrWhiteSpace(e.Assunto) ? e.Assunto.Trim()
            : !string.IsNullOrWhiteSpace(atual?.Assunto) ? atual.Assunto : AssuntoPadrao;
        return canal == R.CanalDeCobranca.Email
            ? new(e.Nome?.Trim() ?? string.Empty, e.Dias ?? 0, canal, assunto, texto, atual?.TextoCurto ?? TextoCurtoPadrao, atual?.Html)
            : new(e.Nome?.Trim() ?? string.Empty, e.Dias ?? 0, canal, assunto, atual?.Texto ?? texto, texto, atual?.Html);
    }

    public async Task<PreviaDaEtapa> PreviaAsync(ComandoDeEtapa etapa, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(etapa);
        var p = await configuracao.PreviaAsync(await DadosAsync(etapa, ct), ct);
        return new(p.Assunto, etapa.Canal == T.CanalDeCobranca.Email ? p.Texto : p.TextoCurto, p.Erros, p.AvisosDeTom);
    }

    public async Task<ResultadoDaAcao> LigarAsync(bool ligada, CancellationToken ct = default) => Acao(await configuracao.LigarAsync(ligada, ct));

    public async Task<ResultadoDaAcao> DefinirHorarioAsync(TimeOnly? inicio, TimeOnly? fim, CancellationToken ct = default)
    {
        if (inicio is null || fim is null) return ResultadoDaAcao.Recusado("O horário não mudou.", new Dictionary<string, string> { ["Horario"] = "Informe o início e o fim." });
        var r = await configuracao.DefinirHorarioAsync(inicio.Value, fim.Value, ct);
        return r.Ok ? ResultadoDaAcao.Feito(r.Mensagem) : ResultadoDaAcao.Recusado("O horário não mudou.", new Dictionary<string, string> { ["Horario"] = r.Mensagem });
    }

    public async Task<ResultadoDaAcao> SalvarEtapaAsync(ComandoDeEtapa etapa, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(etapa);
        if (Traducao.Faltando((string.IsNullOrWhiteSpace(etapa.Nome), "Nome", "Dê um nome à etapa."), (etapa.Dias is null, "Dias", "Informe os dias em relação ao vencimento."),
                (etapa.Canal is null, "Canal", "Escolha o canal."), (string.IsNullOrWhiteSpace(etapa.Texto), "Texto", "Escreva a mensagem.")) is { } falta)
            return falta;
        var dados = await DadosAsync(etapa, ct);
        var r = etapa.Id is { } id ? await configuracao.AlterarEtapaAsync(id, dados, ct) : await configuracao.AdicionarEtapaAsync(dados, ct);
        if (r.Ok) return ResultadoDaAcao.Feito(r.Mensagem);
        if (r.Mensagem.StartsWith("Você não tem permissão", StringComparison.Ordinal)) return ResultadoDaAcao.Recusado(r.Mensagem);
        var campo = r.Mensagem.Contains("etapa neste dia", StringComparison.Ordinal) || r.Mensagem.StartsWith("A etapa fica entre", StringComparison.Ordinal) ? "Dias" : "Texto";
        return ResultadoDaAcao.Recusado("Nada foi salvo.", new Dictionary<string, string> { [campo] = r.Mensagem });
    }

    public async Task<ResultadoDaAcao> LigarEtapaAsync(Guid etapaId, bool ligada, CancellationToken ct = default) => Acao(await configuracao.LigarEtapaAsync(etapaId, ligada, ct));

    public async Task<T.PainelDeInadimplencia> InadimplenciaAsync(CancellationToken ct = default)
    {
        var p = await consultas.InadimplenciaAsync(R.OrigemDoTitulo.Particular, null, ct);
        return new(p.Total, p.Devedores, p.Faixas.Select(f => new T.FaixaDeAtraso(f.Nome, f.Devedores, f.Parcelas, f.Valor)).ToList(),
            p.PorDevedor.Select(d => new DevedorNaCobranca(d.DevedorId, d.Nome, d.Parcelas, d.Valor, d.MaiorAtrasoEmDias, d.Faixa, d.PausadaAte, d.MotivoDaPausa,
                d.PediuParaNaoReceber, d.ProximaEtapa.Etapa ?? d.ProximaEtapa.Motivo, d.ProximaEtapa.Dia)).ToList());
    }

    public async Task<ProximosEnvios> ProximosEnviosAsync(CancellationToken ct = default)
    {
        var s = await consultas.ProximosEnviosAsync(7, ct);
        return new(s.ReguaLigada, s.Envios.Select(e => new T.EnvioPrevisto(e.Dia, e.DevedorId, e.Nome, e.Etapa, Canal(e.Canal), e.Valor, e.Observacao)).ToList(),
            s.ForaDaRegua.Select(f => new ForaDaRegua(f.Dia, f.Nome, f.Motivo)).ToList());
    }

    public async Task<IReadOnlyList<T.TarefaDeWhatsApp>> TarefasAsync(CancellationToken ct = default)
        => (await consultas.TarefasDeWhatsAppPendentesAsync(ct)).Select(t => new T.TarefaDeWhatsApp(t.EnvioId, t.DevedorId, t.Dia, t.Nome, t.Telefone, t.Link, t.Mensagem,
            t.Valor, t.DiasEmAtraso, t.Etapa)).ToList();

    public async Task<ResultadoDaAcao> MarcarEnviadaAsync(Guid tarefaId, CancellationToken ct = default) => Acao(await acoes.MarcarWhatsAppEnviadoAsync(tarefaId, null, ct));

    public async Task<ResultadoDaAcao> MarcarNaoConseguiuAsync(Guid tarefaId, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo)) return ResultadoDaAcao.Recusado("Nada foi registrado.", new Dictionary<string, string> { ["Motivo"] = "Diga o que aconteceu (número errado, não atendeu…)." });
        return Acao(await acoes.MarcarWhatsAppNaoConseguiuAsync(tarefaId, motivo.Trim(), ct));
    }

    public async Task<ResultadoDaAcao> RegistrarPromessaAsync(Guid devedorId, DateOnly? ate, string? observacao, CancellationToken ct = default)
    {
        if (ate is null) return ResultadoDaAcao.Recusado("Nada foi registrado.", new Dictionary<string, string> { ["Ate"] = "Informe a data prometida." });
        return Acao(await acoes.RegistrarPromessaAsync(devedorId, ate.Value, observacao, ct));
    }

    public async Task<T.HistoricoDoDevedor?> HistoricoAsync(Guid devedorId, CancellationToken ct = default)
    {
        var h = await consultas.HistoricoDoDevedorAsync(devedorId, ct);
        return new(h.DevedorId, h.Envios.OrderByDescending(e => e.CriadoEm).Select(e => new EnvioRealizado(TimeZoneInfo.ConvertTime(e.CriadoEm, Brasilia), e.Etapa, Canal(e.Canal), e.SituacaoRotulo, e.Situacao switch
            {
                R.SituacaoDoEnvio.Enviado or R.SituacaoDoEnvio.FeitoPelaEquipe or R.SituacaoDoEnvio.AvisoResolvido => "sucesso",
                R.SituacaoDoEnvio.Recusado => "erro",
                R.SituacaoDoEnvio.NaoSeSabe or R.SituacaoDoEnvio.EquipeNaoConseguiu or R.SituacaoDoEnvio.NaoConfigurado => "atencao",
                _ => string.Empty
            }, e.ConcluidoPor, e.MotivoDoDesvio ?? e.Observacao)).ToList(),
            h.Pausas.Select(p => new PausaNaTela(p.Ate, p.Motivo, p.RegistradaPor, p.EmVigor)).ToList(), h.PediuParaNaoReceber);
    }
}
