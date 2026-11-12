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
            r.Etapas.OrderBy(e => e.Dias).Select(e => new EtapaDaRegua(e.Id, e.Nome, e.Dias, e.Quando, Canal(e.Canal), e.Ligada, e.Assunto, e.Texto, e.AvisosDeTom)).ToList(),
            r.Variaveis);
    }

    private static DadosDaEtapa Dados(ComandoDeEtapa e) => new(e.Nome?.Trim() ?? string.Empty, e.Dias ?? 0, Canal(e.Canal ?? T.CanalDeCobranca.Email),
        e.Assunto?.Trim() ?? string.Empty, e.Texto?.Trim() ?? string.Empty, e.Texto?.Trim() ?? string.Empty);

    public async Task<PreviaDaEtapa> PreviaAsync(ComandoDeEtapa etapa, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(etapa);
        var p = await configuracao.PreviaAsync(Dados(etapa), ct);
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
        var r = etapa.Id is { } id ? await configuracao.AlterarEtapaAsync(id, Dados(etapa), ct) : await configuracao.AdicionarEtapaAsync(Dados(etapa), ct);
        return r.Ok ? ResultadoDaAcao.Feito(r.Mensagem) : ResultadoDaAcao.Recusado("Nada foi salvo.", new Dictionary<string, string> { ["Texto"] = r.Mensagem });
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
        return new(h.DevedorId, h.Envios.OrderByDescending(e => e.CriadoEm).Select(e => new EnvioRealizado(e.CriadoEm, e.Etapa, Canal(e.Canal), e.SituacaoRotulo, e.Situacao switch
            {
                R.SituacaoDoEnvio.Enviado or R.SituacaoDoEnvio.FeitoPelaEquipe or R.SituacaoDoEnvio.AvisoResolvido => "sucesso",
                R.SituacaoDoEnvio.Recusado => "erro",
                R.SituacaoDoEnvio.NaoSeSabe or R.SituacaoDoEnvio.EquipeNaoConseguiu or R.SituacaoDoEnvio.NaoConfigurado => "atencao",
                _ => string.Empty
            }, e.ConcluidoPor, e.MotivoDoDesvio ?? e.Observacao)).ToList(),
            h.Pausas.Select(p => new PausaNaTela(p.Ate, p.Motivo, p.RegistradaPor, p.EmVigor)).ToList(), h.PediuParaNaoReceber);
    }
}
