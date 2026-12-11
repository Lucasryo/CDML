using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Telas.Consultorio.Documentos;

/// <summary>
/// v113 (.NET 10): o documento que está sendo escrito volta depois da queda da conexão (Design/GuardaDoDigitado). O fluxo já sabe
/// abrir a partir de um rascunho (o "Duplicar"); aqui ele diz, no mesmo formato, o que está digitado agora. Arquivo à parte: a
/// FluxoDoDocumento.razor está no teto e não cresce. As orientações da receita e a indicação do exame não cabem no rascunho.
/// </summary>
public partial class FluxoDoDocumento
{
    /// <summary>O que está digitado agora, como rascunho; nulo com o fluxo fechado ou antes de haver paciente, tipo e algum texto.</summary>
    public RascunhoDoDocumento? Digitado()
    {
        if (!_aberto || _pacienteId is not { } paciente || TipoDe(_tipo) is not { } tipo) return null;
        IReadOnlyList<string> itens = _tipo == "exame"
            ? (string.IsNullOrWhiteSpace(_exame) ? [] : [_exame.Trim()])
            : (_itens ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (string.IsNullOrWhiteSpace(_texto) && itens.Count == 0) return null;
        return new RascunhoDoDocumento(paciente, tipo, _titulo ?? string.Empty, _texto, _especialidade, _cid, itens,
            int.TryParse(_dias, out var dias) ? dias : null, _assinanteId, _medidas.Medidas.Count > 0 ? _medidas.Medidas : null, _corrigeId, _corrigeNumero, _atendimentoDaCorrecao);
    }

    /// <summary>O contrário do ChaveDe: a chave do tipo na tela para o tipo da Central.</summary>
    private static TipoNaCentral? TipoDe(string? chave) => chave switch
    {
        "laudo" => TipoNaCentral.Laudo,
        "atestado" => TipoNaCentral.Atestado,
        "receita" => TipoNaCentral.Receita,
        "exame" => TipoNaCentral.PedidoDeExame,
        "encaminhamento" => TipoNaCentral.Encaminhamento,
        "termo" => TipoNaCentral.TermoDeConsentimento,
        "controle" => TipoNaCentral.ReceitaDeControleEspecial,
        _ => null,
    };
}
