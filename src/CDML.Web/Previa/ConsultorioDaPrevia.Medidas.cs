using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v111, laudo inteligente na prévia: os laudos anteriores do paciente com medidas, lidos dos documentos em memória (onde a
/// emissão da prévia os guarda, com a mesma validação do motor). Como no motor: a regra de leitura é a do prontuário, o laudo
/// cancelado fica de fora e, com o recurso desligado, nada é devolvido. A prévia não grava "Quem leu" (a lista dela é fictícia).
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    public IMedidasDosLaudos MedidasDosLaudos(IServiceProvider sp) =>
        new MedidasNaPrevia(this, sp.GetRequiredService<IAgendaNaTela>(), sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>(), sp);

    private sealed class MedidasNaPrevia(ConsultorioDaPrevia banco, IAgendaNaTela agenda, IUsuarioAtual usuario, IRelogio relogio, IServiceProvider sp) : IMedidasDosLaudos
    {
        private async Task<bool> PodeAsync(CancellationToken ct) =>
            await RecursoNoMotor.LigadoAsync(sp.GetService<IServicoDeRecursos>(), RecursosDoLaudo.MedidasNoLaudo, ct)
            && usuario.Pode(PermissoesDoConsultorio.VerProntuario)
            && (usuario.Pode(PermissoesDoConsultorio.VerTodos) || (await agenda.MinhaAgendaAsync(relogio.Hoje, ct)).Ligado);

        private bool Cancelado(Guid documentoId) =>
            sp.GetService<ClinicoDaPrevia>()?.CanceladoNaPrevia(documentoId) == true || sp.GetService<RecepcaoDaPrevia>()?.CanceladoNaPrevia(sp, documentoId) == true;

        private IEnumerable<DocumentoGuardado> Laudos(Guid pacienteId) => banco.Documentos.Values
            .Where(d => d.PacienteId == pacienteId && d.Dados is { Tipo: TipoDeDocumentoClinico.Laudo, Medidas.Count: > 0 } && !Cancelado(d.Dados.Id));

        public async Task<IReadOnlyList<LaudoAnterior>> AnterioresAsync(Guid pacienteId, CancellationToken ct = default) =>
            !await PodeAsync(ct) ? [] : Laudos(pacienteId)
                .OrderByDescending(d => d.Dados.Data).ThenByDescending(d => d.Dados.EmitidoEm).Take(Aplicacao.Consultorio.MedidasDosLaudos.Maximo)
                .Select(d => new LaudoAnterior(d.Dados.Id, d.Dados.Data, d.Dados.Medidas!)).ToList();

        public async Task<bool> RegistrarComparacaoAsync(Guid pacienteId, Guid documentoId, CancellationToken ct = default) =>
            await PodeAsync(ct) && Laudos(pacienteId).Any(d => d.Dados.Id == documentoId);
    }
}
