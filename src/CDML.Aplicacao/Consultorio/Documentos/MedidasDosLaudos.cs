using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v111, laudo inteligente: os laudos anteriores do paciente que têm medidas guardadas, para o "Comparar com o anterior".
/// É leitura do prontuário: vale a mesma regra (<see cref="BaseDoConsultorio.LeProntuarioInternoAsync"/>). A tela lê os anteriores
/// uma vez por paciente e, quando um deles entra numa comparação à vista, registra a leitura DELE em "Quem leu o prontuário"
/// (<see cref="RegistrarComparacaoAsync"/>); a tela só mostra a comparação depois desse registro. Quem não lê o prontuário, ou
/// com o recurso "medidas-no-laudo" desligado, recebe a lista vazia e nada é registrado.
/// </summary>
public interface IMedidasDosLaudos
{
    /// <summary>Os laudos não cancelados do paciente com medidas, do mais recente para o mais antigo (até <see cref="MedidasDosLaudos.Maximo"/>).</summary>
    Task<IReadOnlyList<LaudoAnterior>> AnterioresAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>O laudo anterior entrou na comparação: a leitura dele fica registrada. Falso: não é para mostrar (sem permissão, cancelado, de outro paciente).</summary>
    Task<bool> RegistrarComparacaoAsync(Guid pacienteId, Guid documentoId, CancellationToken ct = default);
}

public sealed class MedidasDosLaudos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeRecursos? recursos = null)
    : BaseDoConsultorio(dados, usuario, relogio), IMedidasDosLaudos
{
    public const int Maximo = 5;

    private async Task<bool> PodeAsync(CancellationToken ct) =>
        await RecursoNoMotor.LigadoAsync(recursos, RecursosDoLaudo.MedidasNoLaudo, ct).ConfigureAwait(false)
        && await LeProntuarioInternoAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<LaudoAnterior>> AnterioresAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await PodeAsync(ct).ConfigureAwait(false))
        {
            return [];
        }

        var cancelados = await CanceladosAsync(pacienteId, ct).ConfigureAwait(false);
        var laudos = await Dados.ListarAsync(Dados.Ler<DocumentoClinico>()
            .Where(d => d.PacienteId == pacienteId && d.Tipo == TipoDeDocumentoClinico.Laudo && d.Medidas != null)
            .OrderByDescending(d => d.Data).ThenByDescending(d => d.EmitidoEm).Take(Maximo + cancelados.Count), ct).ConfigureAwait(false);
        return laudos.Where(d => !cancelados.Contains(d.Id)).Take(Maximo)
            .Select(d => new LaudoAnterior(d.Id, d.Data, MedidasGuardadas.DoJson(d.Medidas))).Where(l => l.Medidas.Count > 0).ToList();
    }

    public async Task<bool> RegistrarComparacaoAsync(Guid pacienteId, Guid documentoId, CancellationToken ct = default)
    {
        if (!await PodeAsync(ct).ConfigureAwait(false))
        {
            return false;
        }

        var d = await Dados.PrimeiroAsync(Dados.Ler<DocumentoClinico>()
            .Where(x => x.Id == documentoId && x.PacienteId == pacienteId && x.Tipo == TipoDeDocumentoClinico.Laudo && x.Medidas != null), ct).ConfigureAwait(false);
        if (d is null || (await CanceladosAsync(pacienteId, ct).ConfigureAwait(false)).Contains(d.Id))
        {
            return false;
        }

        // LGPD: o detalhe diz qual documento e para quê, nunca a medida.
        RegistrarLeitura(pacienteId, OndeFoiLido.Documento, d.Id, $"Laudo {d.Codigo}: medidas comparadas");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return true;
    }

    private Task<List<Guid>> CanceladosAsync(Guid pacienteId, CancellationToken ct) =>
        Dados.ListarAsync(Dados.Ler<DocumentoNaCentralDeDocumentos>()
            .Where(c => c.PacienteId == pacienteId && c.Tipo == TipoNaCentral.Laudo && c.CanceladoEm != null).Select(c => c.OrigemId), ct);
}
