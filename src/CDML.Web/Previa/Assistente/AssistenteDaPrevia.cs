using CDML.Aplicacao.Consultorio.Assistente;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;

namespace CDML.Web.Previa.Assistente;

/// <summary>
/// v115: o assistente da consulta na prévia. A regra é a do motor (<see cref="ConducaoDoAssistente"/>: quem pode, o pseudonimizador, a
/// segunda trava, a reidratação); só as fontes mudam, para os contratos das telas da prévia. O adaptador é o falso (sem rede). A trilha
/// da prévia não tem banco: o uso não é gravado aqui (no motor, vai para a auditoria).
/// </summary>
public sealed class AssistenteDaPrevia(IConsultorioNaTela consultorio, IClinicoNaTela clinico, IUsuarioAtual usuario, IServicoDeRecursos recursos,
    IAssistenteClinico assistente) : IServicoDoAssistenteDaConsulta
{
    public Task<bool> DisponivelAsync(CancellationToken ct = default) =>
        ConducaoDoAssistente.DisponivelAsync(assistente, usuario, recursos, consultorio.LeProntuarioAsync, ct);

    public async Task<PropostaDoAssistente> ProporAsync(PedidoDoAssistenteNaTela pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (!await DisponivelAsync(ct))
        {
            return PropostaDoAssistente.Falha(pedido.Caso, DesfechoExterno.NaoConfigurado, "O assistente está desligado para você. Quem liga é a clínica, em Configuração › Recursos.");
        }

        var fontes = new FontesDoAssistente(consultorio.AtendimentoAsync, (_, _) => Task.FromResult(IdentificadoresDoPaciente.Nenhum), clinico.ProblemasAsync,
            (_, _, _, _) => Task.CompletedTask);
        return await ConducaoDoAssistente.ProporAsync(fontes, assistente, pedido, ct);
    }

    public Task RegistrarDecisaoAsync(DecisaoSobreAProposta decisao, CancellationToken ct = default) => Task.CompletedTask;
}
