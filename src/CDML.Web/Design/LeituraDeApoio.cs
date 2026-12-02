namespace CDML.Web.Design;

/// <summary>
/// Quanto uma leitura de APOIO (a lista de convênios de um filtro, a de profissionais de um campo, uma chave de recurso) espera
/// antes de desistir. Uma por instalação (no registro das telas); o teste troca por um prazo curto.
/// </summary>
/// <param name="Valor">O prazo. O padrão é 5 s: bem antes dos 30 s do banco, e a tela principal nunca espera por ele.</param>
public sealed record PrazoDasLeiturasDeApoio(TimeSpan Valor)
{
    public static PrazoDasLeiturasDeApoio Padrao { get; } = new(TimeSpan.FromSeconds(5));
}

/// <summary>O atalho para uma leitura de apoio sem estado na tela (uma chave de recurso): o valor lido, ou o de sempre.</summary>
public static class LeituraDeApoio
{
    /// <summary>Lê com prazo; falhou ou passou do prazo, devolve <paramref name="semDado"/> e registra por <paramref name="aoFalhar"/>.</summary>
    public static async Task<T> ComPrazoAsync<T>(Func<CancellationToken, Task<T>> ler, T semDado, TimeSpan prazo, Action<Exception>? aoFalhar = null)
    {
        var leitura = new LeituraDeApoio<T>(semDado);
        await leitura.LerAsync(ler, prazo, aoFalhar);
        return leitura.Valor;
    }
}

/// <summary>
/// v102 (Chefe, 02/12/2026): a leitura que só completa uma tela (as opções de um filtro, de um campo) tem prazo e diz quando
/// falhou. Antes, a lista de convênios de Pacientes era lida ANTES da lista, sem prazo: com o banco lento, a tela ficava em
/// "carregando" até 30 s, e a falha virava só um aviso no registro, com o filtro vazio e mudo. A tela lê o principal primeiro,
/// depois o apoio com esta classe, e mostra <see cref="FalhaDeApoio"/> com "Tentar de novo" quando <see cref="Falhou"/>.
/// </summary>
/// <typeparam name="T">O que se lê (uma lista, um sim/não).</typeparam>
/// <param name="semDado">O valor enquanto não leu ou quando falhou (lista vazia, recurso desligado).</param>
public sealed class LeituraDeApoio<T>(T semDado)
{
    /// <summary>O último valor lido; <c>semDado</c> antes da primeira leitura boa.</summary>
    public T Valor { get; private set; } = semDado;

    /// <summary>A última tentativa falhou ou passou do prazo (a tela mostra a frase e o "Tentar de novo").</summary>
    public bool Falhou { get; private set; }

    /// <summary>Já leu com sucesso alguma vez.</summary>
    public bool Lida { get; private set; }

    /// <summary>
    /// Lê com prazo. Passou do prazo ou falhou: guarda <see cref="Falhou"/>, chama <paramref name="aoFalhar"/> (o registro) e não
    /// lança. O <c>WaitAsync</c> vale também para quem não respeita o token (a espera da vaga de conexão, por exemplo).
    /// </summary>
    /// <returns>Verdadeiro quando leu.</returns>
    public async Task<bool> LerAsync(Func<CancellationToken, Task<T>> ler, TimeSpan prazo, Action<Exception>? aoFalhar = null)
    {
        ArgumentNullException.ThrowIfNull(ler);
        using var limite = new CancellationTokenSource(prazo);
        try
        {
            Valor = await ler(limite.Token).WaitAsync(limite.Token);
            Falhou = false;
            Lida = true;
            return true;
        }
#pragma warning disable CA1031 // o apoio nunca derruba a tela: a falha vira a frase com "Tentar de novo"
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Quem saiu da tela (escopo descartado, leitura cancelada de fora): silêncio, sem frase nem aviso (CI ac37419d).
            if (SaidaDaTela.Saiu(ex) && !limite.IsCancellationRequested) return false;
            aoFalhar?.Invoke(ex is OperationCanceledException && limite.IsCancellationRequested
                ? new TimeoutException($"A leitura de apoio passou de {prazo.TotalSeconds:0.#} s.", ex)
                : ex);
            Falhou = true;
            return false;
        }
    }
}
