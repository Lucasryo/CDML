namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v119, o botão "Corrigir" (dono): a emissão em curso SUBSTITUI um documento já emitido. A tela abre a correção em volta da emissão
/// de sempre (receita, atestado, pedido, laudo…); o único ponto de registro na central (<c>RegistrarNaCentralAsync</c>) lê a correção e,
/// na MESMA gravação do documento novo, cancela o antigo com "Corrigido: substituído pelo nº X" e liga os dois. Desistir no meio não
/// grava nada: sem emissão, a correção só se fecha.
/// </summary>
public static class CorrecaoDoDocumento
{
    private static readonly AsyncLocal<Pedido?> NesteFluxo = new();

    /// <summary>O documento a substituir e o motivo extra (opcional), ou nulo quando a emissão é do zero.</summary>
    public sealed record Pedido(Guid AntigoId, string? Motivo);

    /// <summary>A correção aberta neste fluxo (nulo: emissão normal).</summary>
    public static Pedido? EmCurso => NesteFluxo.Value;

    /// <summary>Abre a correção até o <c>Dispose</c>. Use em volta da chamada de emissão, e só dela.</summary>
    public static IDisposable Abrir(Guid antigoId, string? motivo)
    {
        if (antigoId == Guid.Empty)
        {
            throw new ArgumentException("Diga qual documento é corrigido.", nameof(antigoId));
        }

        var antes = NesteFluxo.Value;
        NesteFluxo.Value = new Pedido(antigoId, string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim());
        return new Fechar(() => NesteFluxo.Value = antes);
    }

    private sealed class Fechar(Action acao) : IDisposable
    {
        private Action? _acao = acao;

        public void Dispose()
        {
            _acao?.Invoke();
            _acao = null;
        }
    }
}
