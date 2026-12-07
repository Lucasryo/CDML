using System.Diagnostics;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Dados;

/// <summary>
/// v117 (Chefe, teto da Recepção do dia): o horário da clínica (<see cref="PreferenciasDaRecepcao"/>) e a configuração do balcão
/// (<see cref="ConfiguracaoDoBalcao"/>) eram lidos 17 e 7 vezes para abrir a Recepção do dia, uma vez por regra que os usa. Agora
/// cada CIRCUITO (a pessoa na tela) lê uma vez e guarda. Toda gravação de um dos dois, de qualquer pessoa, troca a
/// <see cref="Versao"/> do processo (o <c>SalvarAsync</c> da porta de dados avisa) e o retrato guardado vence; sem gravação, vence em
/// <see cref="Validade"/> (outra instância, um semeador). A validade é do relógio da máquina, não do relógio da clínica: o relógio
/// falso dos testes fica parado e o retrato nunca venceria.
/// </summary>
public sealed class LeiturasDaClinica
{
    public static readonly TimeSpan Validade = TimeSpan.FromSeconds(30);

    private static long _versao;

    private Retratos _retratos = new();

    /// <summary>A versão das duas configurações no processo: muda a cada gravação de uma delas.</summary>
    public static long Versao => Interlocked.Read(ref _versao);

    /// <summary>Uma das duas configurações foi gravada: todo retrato guardado, de todo circuito, vence.</summary>
    public static void Mudou() => Interlocked.Increment(ref _versao);

    /// <summary>O escopo de uma operação passa a usar os retratos do circuito que a abriu (EscopoDeOperacao).</summary>
    public void UsarOsDoCircuito(LeiturasDaClinica circuito)
    {
        ArgumentNullException.ThrowIfNull(circuito);
        _retratos = circuito._retratos;
    }

    /// <summary>O horário da clínica e as preferências da fila, só leitura; o padrão enquanto a clínica não configurou.</summary>
    public static async Task<PreferenciasDaRecepcao> PreferenciasAsync(IDadosDoFinanceiro dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return await LerAsync(dados, r => r.Preferencias, (r, v) => r.Preferencias = v,
            () => dados.PrimeiroAsync(dados.Ler<PreferenciasDaRecepcao>().Where(p => p.Id == PreferenciasDaRecepcao.Unica), ct)).ConfigureAwait(false)
            ?? PreferenciasDaRecepcao.Padrao();
    }

    /// <summary>A configuração do balcão, só leitura (null enquanto a clínica não configurou).</summary>
    public static Task<ConfiguracaoDoBalcao?> BalcaoAsync(IDadosDoFinanceiro dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return LerAsync(dados, r => r.Balcao, (r, v) => r.Balcao = v,
            () => dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct));
    }

    private static async Task<T?> LerAsync<T>(IDadosDoFinanceiro dados, Func<Retratos, Guardado?> pegar, Action<Retratos, Guardado> guardar, Func<Task<T?>> ler)
        where T : class
    {
        if (dados.Leituras is not { } cache) return await ler().ConfigureAwait(false);
        var retratos = cache._retratos;
        var versao = Versao;   // antes de ler: uma gravação no meio deixa o retrato já vencido
        lock (retratos)
        {
            if (pegar(retratos) is { } g && g.Versao == versao && Stopwatch.GetElapsedTime(g.Em) < Validade) return (T?)g.Valor;
        }

        var lido = await ler().ConfigureAwait(false);
        lock (retratos) guardar(retratos, new Guardado(lido, versao, Stopwatch.GetTimestamp()));
        return lido;
    }

    private sealed record Guardado(object? Valor, long Versao, long Em);

    private sealed class Retratos
    {
        public Guardado? Preferencias { get; set; }

        public Guardado? Balcao { get; set; }
    }
}
