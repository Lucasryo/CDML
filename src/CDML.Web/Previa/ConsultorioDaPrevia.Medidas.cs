using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v111, laudo inteligente na prévia: os laudos anteriores do paciente com medidas, lidos dos documentos em memória (onde a
/// emissão da prévia os guarda, com a mesma validação do motor). A regra de leitura é a do prontuário, como no motor.
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    public IMedidasDosLaudos MedidasDosLaudos(IServiceProvider sp) =>
        new MedidasNaPrevia(this, sp.GetRequiredService<IAgendaNaTela>(), sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>());

    private sealed class MedidasNaPrevia(ConsultorioDaPrevia banco, IAgendaNaTela agenda, IUsuarioAtual usuario, IRelogio relogio) : IMedidasDosLaudos
    {
        public async Task<IReadOnlyList<LaudoAnterior>> AnterioresAsync(Guid pacienteId, CancellationToken ct = default)
        {
            var le = usuario.Pode(PermissoesDoConsultorio.VerProntuario)
                && (usuario.Pode(PermissoesDoConsultorio.VerTodos) || (await agenda.MinhaAgendaAsync(relogio.Hoje, ct)).Ligado);
            if (!le) return [];
            return banco.Documentos.Values
                .Where(d => d.PacienteId == pacienteId && d.Dados is { Tipo: TipoDeDocumentoClinico.Laudo, Medidas.Count: > 0 })
                .OrderByDescending(d => d.Dados.Data).ThenByDescending(d => d.Dados.EmitidoEm).Take(Aplicacao.Consultorio.MedidasDosLaudos.Maximo)
                .Select(d => new LaudoAnterior(d.Dados.Id, d.Dados.Data, d.Dados.Medidas!)).ToList();
        }
    }
}
