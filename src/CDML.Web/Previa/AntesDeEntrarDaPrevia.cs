using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Copiloto;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;

namespace CDML.Web.Previa;

/// <summary>
/// v111: o "Antes de entrar" na prévia. Nada de serviço falso paralelo (lição 11): a ordem das leituras e a regra são as do motor
/// (<see cref="LeituraDoAntesDeEntrar"/> e RegrasDoAntesDeEntrar); só as fontes mudam, para os contratos das telas da prévia, que já
/// conferem quem lê o prontuário.
/// </summary>
public sealed class AntesDeEntrarDaPrevia(IConsultorioNaTela consultorio, IConsultorioV8NaTela atendimentos, IClinicoNaTela clinico, IPendenciasNaTela pendencias,
    IServicoDosExamesTrazidos exames, IUsuarioAtual usuario, IRelogio relogio, IServicoDeRecursos recursos) : IServicoDoAntesDeEntrar
{
    public async Task<AntesDeEntrar?> LerAsync(PedidoDoAntesDeEntrar pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var todos = usuario.Pode(PermissoesDasPendencias.RetornosDevidos);
        var hoje = relogio.Hoje;
        if (!await consultorio.LeProntuarioAsync(ct)) return null;
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDoConsultorioCopiloto.AntesDeEntrar, ct)) return null;

        var fontes = new FontesDoAntesDeEntrar(consultorio.HistoricoAsync, atendimentos.SinaisNoTempoAsync, clinico.ProblemasAsync, pendencias.RetornosAsync,
            async (horario, c) => (await exames.DoAgendamentoAsync(horario, c)).Itens);
        return await LeituraDoAntesDeEntrar.LerAsync(fontes, pedido, hoje, todos, ct);
    }
}
