using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recursos;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v111 (dono, 04/12/2026: "o que faltou no dia a dia"): as correções do gerente no detalhe da linha ("Corrigir atendimento…") e o
/// "Marcar o dia como atendido…" no alto, para quem tem a permissão de cada correção (v114: quatro, CorrecoesDoGerenteNaLinha.Permissao) e com o recurso ligado. Nunca pop-out sobre
/// pop-out: abrir a correção fecha o detalhe; corrigida, a fila é relida. Arquivo à parte: a RecepcaoDoDia.razor não cresce.
/// </summary>
public partial class RecepcaoDoDia
{
    [Microsoft.AspNetCore.Components.Inject] private CDML.Aplicacao.Recursos.IServicoDeRecursos Recursos { get; set; } = default!;

    private AgendamentoNaTela? _correcao;
    private bool _corrigindoODia;
    private bool _correcoesLigadas;

    /// <summary>Lido junto com o apoio da tela (uma leitura depois da outra, nunca em paralelo).</summary>
    private async Task LerCorrecoesAsync() =>
        _correcoesLigadas = CorrecoesNaTela.PodeAlguma(Usuario.Pode) && await Recursos.EstaLigadoAsync(RecursosDaClinica.CorrecoesDoGerente);

    private IEnumerable<AcaoDoPainel> AcoesDoGerente(AgendamentoNaTela a)
    {
        if (_correcoesLigadas && CorrecoesNaTela.Possiveis(a, Relogio.Hoje, Usuario.Pode).Count > 0)
            yield return new("correcao-do-gerente", CorrecoesNaTela.Acao, "texto", Cb(() => AbrirCorrecaoAsync(a)));
    }

    /// <summary>O "Marcar o dia como atendido…" só aparece no dia que já chegou e com alguém ainda por atender.</summary>
    private bool PodeCorrigirODia => _correcoesLigadas && Usuario.Pode(P.MarcarAtendidoForaDoSistema) && !EhMesa && _dia <= Relogio.Hoje
        && CorrecoesNaTela.PendentesDoDia(_leitura.Dado?.Itens ?? [], Relogio.Hoje).Count > 0;

    private async Task AbrirCorrecaoAsync(AgendamentoNaTela a)
    {
        await SelecionarAsync(null);
        _correcao = a;
    }

    private Task CorrigidoAsync() => CarregarAsync();
}
