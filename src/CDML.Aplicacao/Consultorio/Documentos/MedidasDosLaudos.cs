using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v111, laudo inteligente: os laudos anteriores do paciente que têm medidas guardadas, para o "Comparar com o anterior".
/// É leitura do prontuário: vale a mesma regra (<see cref="BaseDoConsultorio.LeProntuarioInternoAsync"/>) e cada laudo lido entra em
/// "Quem leu o prontuário". Quem não lê o prontuário recebe a lista vazia, e a tela não mostra comparação.
/// </summary>
public interface IMedidasDosLaudos
{
    /// <summary>Os laudos não cancelados do paciente com medidas, do mais recente para o mais antigo (até <see cref="MedidasDosLaudos.Maximo"/>).</summary>
    Task<IReadOnlyList<LaudoAnterior>> AnterioresAsync(Guid pacienteId, CancellationToken ct = default);
}

public sealed class MedidasDosLaudos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IMedidasDosLaudos
{
    public const int Maximo = 5;

    public async Task<IReadOnlyList<LaudoAnterior>> AnterioresAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return [];
        }

        var cancelados = await Dados.ListarAsync(Dados.Ler<DocumentoNaCentralDeDocumentos>()
            .Where(c => c.PacienteId == pacienteId && c.Tipo == TipoNaCentral.Laudo && c.CanceladoEm != null).Select(c => c.OrigemId), ct).ConfigureAwait(false);
        var laudos = await Dados.ListarAsync(Dados.Ler<DocumentoClinico>()
            .Where(d => d.PacienteId == pacienteId && d.Tipo == TipoDeDocumentoClinico.Laudo && d.Medidas != null)
            .OrderByDescending(d => d.Data).ThenByDescending(d => d.EmitidoEm).Take(Maximo + cancelados.Count), ct).ConfigureAwait(false);

        var anteriores = new List<LaudoAnterior>();
        foreach (var d in laudos.Where(d => !cancelados.Contains(d.Id)).Take(Maximo))
        {
            if (MedidasGuardadas.DoJson(d.Medidas) is not { Count: > 0 } medidas)
            {
                continue;
            }

            anteriores.Add(new LaudoAnterior(d.Id, d.Data, medidas));
            // LGPD: o detalhe diz qual documento e para quê, nunca a medida.
            RegistrarLeitura(pacienteId, OndeFoiLido.Documento, d.Id, $"Laudo {d.Codigo}: medidas para comparar");
        }

        if (anteriores.Count > 0)
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }

        return anteriores;
    }
}
