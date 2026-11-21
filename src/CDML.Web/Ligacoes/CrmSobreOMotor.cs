using CDML.Aplicacao.Crm;
using CDML.Dominio.Crm;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O CRM das telas sobre <see cref="IServicoDoCrm"/>: só tradução (o campo do motor vira o da tela; a frase diz a verdade).</summary>
public sealed class CrmSobreOMotor(IServicoDoCrm servico) : ICrmNaTela
{
    /// <summary>Todos os erros de uma vez, cada um no seu campo (o motor confere o contato inteiro); um só, como sempre.</summary>
    internal static ResultadoDaAcao Acao(CDML.Aplicacao.Financeiro.Resultado r, string feito)
    {
        if (r.Sucesso || r.Erros.Count < 2) return Traducao.Acao(r, feito);
        var erros = r.Erros.GroupBy(e => char.ToUpperInvariant(e.Campo[0]) + e.Campo[1..]).ToDictionary(g => g.Key, g => g.First().Frase);
        return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija os campos marcados.", erros);
    }

    public Task<PainelDoCrm> PainelAsync(FiltroDoCrm? filtro = null, CancellationToken ct = default) => servico.PainelAsync(filtro, ct);

    public Task<ContatoDetalhado?> ContatoAsync(Guid contatoId, CancellationToken ct = default) => servico.ContatoAsync(contatoId, ct);

    public Task<ContatoDetalhado?> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => servico.DoPacienteAsync(pacienteId, ct);

    public async Task<ResultadoDaAcao> CriarContatoAsync(DadosDoContato dados, CancellationToken ct = default)
    {
        var r = await servico.CriarContatoAsync(dados, ct);
        return r.Sucesso ? ResultadoDaAcao.Feito("Contato criado no CRM.", r.Valor) : Acao(r, string.Empty);
    }

    public async Task<ResultadoDaAcao> AlterarContatoAsync(Guid contatoId, DadosDoContato dados, CancellationToken ct = default) =>
        Acao(await servico.AlterarContatoAsync(contatoId, dados, ct), "Contato salvo.");

    public async Task<ResultadoDaAcao> MoverAsync(Guid contatoId, Guid etapaId, CancellationToken ct = default) =>
        Acao(await servico.MoverAsync(contatoId, etapaId, ct), "Etapa mudada.");

    public async Task<ResultadoDaAcao> AssumirAsync(Guid contatoId, CancellationToken ct = default) =>
        Acao(await servico.AssumirAsync(contatoId, ct), "Agora você cuida deste contato.");

    public async Task<ResultadoDaAcao> RegistrarAsync(Guid contatoId, TipoDeInteracao tipo, string? texto, CancellationToken ct = default) =>
        Acao(await servico.RegistrarAsync(contatoId, tipo, texto, ct), $"{FunilPadrao.Rotulo(tipo)} registrada.");

    public async Task<ResultadoDaAcao> PedirConfirmacaoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await servico.PedirConfirmacaoAsync(agendamentoId, ct);
        if (!r.Sucesso) return Acao(r, string.Empty);
        // A tela diz a verdade: simulado não é enviado.
        return ResultadoDaAcao.Feito(r.Valor!.Simulado ? "Pedido registrado (simulado): nada saiu ao paciente, o WhatsApp ainda não está ligado."
            : r.Valor.Desfecho == CDML.Aplicacao.Portas.DesfechoExterno.Sucesso ? "Pedido de confirmação aceito pelo WhatsApp."
            : "O envio não foi confirmado: veja a linha do tempo e ligue para o paciente.");
    }

    public async Task<ResultadoDaAcao> RegistrarRespostaAsync(Guid agendamentoId, RespostaDaConfirmacao resposta, CancellationToken ct = default) =>
        Acao(await servico.RegistrarRespostaDaConfirmacaoAsync(agendamentoId, resposta, "recepcao", ct),
            resposta == RespostaDaConfirmacao.Confirmou ? "Consulta confirmada na agenda." : "Resposta registrada no CRM.");

    public async Task<ResultadoDaAcao> CriarEtapaAsync(string? nome, CancellationToken ct = default)
    {
        var r = await servico.CriarEtapaAsync(nome, ct);
        return r.Sucesso ? ResultadoDaAcao.Feito("Etapa criada.", r.Valor) : Acao(r, string.Empty);
    }

    public async Task<ResultadoDaAcao> RenomearEtapaAsync(Guid etapaId, string? nome, CancellationToken ct = default) =>
        Acao(await servico.RenomearEtapaAsync(etapaId, nome, ct), "Etapa renomeada.");

    public async Task<ResultadoDaAcao> AtivarEtapaAsync(Guid etapaId, bool ativa, CancellationToken ct = default) =>
        Acao(await servico.AtivarEtapaAsync(etapaId, ativa, ct), ativa ? "Etapa ligada." : "Etapa desligada.");
}
