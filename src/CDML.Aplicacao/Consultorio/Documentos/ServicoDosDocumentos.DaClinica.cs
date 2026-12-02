using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v105 (dono, 02/12/2026: "Vi que tem 'Meus modelos' mas não encontrei a parte de criar modelos"): os modelos de documento DA
/// CLÍNICA. Quem tem <see cref="PermissoesDoConsultorio.ModelosDaClinica"/> (Master e Gerente) cria, edita e arquiva; todo
/// profissional usa, depois dos próprios. Texto puro: a chave de um texto colado sai, como no modelo do médico. Cada ato vai à trilha.
/// </summary>
public sealed partial class ServicoDosDocumentos
{
    private Task<Resultado<Guid>> SalvarDaClinicaAsync(Guid? modeloId, ModeloDeTextoInformado modelo, CancellationToken ct) =>
        ExecutarAsync(PermissoesDoConsultorio.ModelosDaClinica, async () =>
        {
            var texto = modelo.Texto is null ? null : MarcadoresDoDocumento.SemChaves(modelo.Texto);
            if (modeloId is { } id)
            {
                var m = await ObterAsync(Dados.Consultar<ModeloDaClinica>().Where(x => x.Id == id && x.Ativo), "Modelo não encontrado: recarregue a tela.", null, ct)
                    .ConfigureAwait(false);
                m.Alterar(modelo.Nome, texto, Autor.Nome, Agora);
                Auditar("consultorio.modelo-da-clinica", nameof(ModeloDaClinica), m.Id, $"Modelo da clínica \"{m.Nome}\" ({RotulosDosDocumentos.Rotulo(m.Tipo)}) alterado");
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return m.Id;
            }

            var novo = ModeloDaClinica.Criar(modelo.Tipo, modelo.Nome, texto, Autor.Nome, Agora);
            Dados.Adicionar(novo);
            Auditar("consultorio.modelo-da-clinica", nameof(ModeloDaClinica), novo.Id, $"Modelo da clínica \"{novo.Nome}\" ({RotulosDosDocumentos.Rotulo(novo.Tipo)}) criado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    /// <summary>Arquiva o modelo da clínica com esse id, se é um (e a pessoa cuida deles). Falso: não é da clínica.</summary>
    private async Task<bool> ArquivouODaClinicaAsync(Guid modeloId, CancellationToken ct)
    {
        if (!Usuario.Pode(PermissoesDoConsultorio.ModelosDaClinica)
            || await Dados.PrimeiroAsync(Dados.Consultar<ModeloDaClinica>().Where(x => x.Id == modeloId && x.Ativo), ct).ConfigureAwait(false) is not { } m)
        {
            return false;
        }

        m.Arquivar(Autor.Nome, Agora);
        Auditar("consultorio.modelo-da-clinica", nameof(ModeloDaClinica), m.Id, $"Modelo da clínica \"{m.Nome}\" ({RotulosDosDocumentos.Rotulo(m.Tipo)}) arquivado");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// O modelo da clínica de onde o documento nasce (o de quem assina não tinha esse id): só o ATIVO e do MESMO tipo do documento
    /// (Qualidade, v105: a tela parada não emite de um modelo arquivado nem de um laudo num encaminhamento).
    /// </summary>
    private async Task<(string Nome, string Texto)> DaClinicaParaEmitirAsync(Guid modeloId, TipoDeDocumentoClinico tipo, CancellationToken ct)
    {
        var deQueTipo = tipo switch
        {
            TipoDeDocumentoClinico.Laudo => TipoDeModeloDeTexto.Laudo,
            TipoDeDocumentoClinico.Encaminhamento => TipoDeModeloDeTexto.Encaminhamento,
            TipoDeDocumentoClinico.TermoDeConsentimento => TipoDeModeloDeTexto.TermoDeConsentimento,
            _ => (TipoDeModeloDeTexto?)null,
        };
        var m = await ObterAsync(Dados.Ler<ModeloDaClinica>().Where(x => x.Id == modeloId && x.Ativo && x.Tipo == deQueTipo),
            "Este modelo foi arquivado ou não serve para este documento: recarregue a tela e escolha outro.", "modelo", ct).ConfigureAwait(false);
        return (m.Nome, m.Texto);
    }
}
