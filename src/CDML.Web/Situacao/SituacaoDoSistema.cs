using System.Diagnostics.Metrics;
using System.Reflection;

namespace CDML.Web.Situacao;

/// <summary>
/// O tempo de resposta de uma tela (ou de uma rota pedida por HTTP): quantas vezes, a média, 95% e a mais lenta; e, para as metas de
/// serviço, a metade (P50) e 99% (P99). Os percentis saem das últimas amostras de cada tela.
/// </summary>
public sealed record TempoDeResposta(string Tela, long Vezes, double MediaMs, double P95Ms, double MaiorMs, long Lentas, double P50Ms = 0, double P99Ms = 0);

/// <summary>O banco agora: conexões em uso, livres, o teto e quantos pedidos esperam uma conexão (a fila do banco).</summary>
public sealed record BancoAgora(long EmUso, long Livres, long Maximo, long NaFila, double? MediaDoComandoMs, bool Medido);

/// <summary>Um medidor como veio (nome e valor), para a lista completa.</summary>
public sealed record MedidorBruto(string Nome, double Valor);

/// <summary>O retrato do sistema agora, para a tela Gestão › Auditoria › Situação.</summary>
public sealed record RetratoDoSistema(
    DateTimeOffset NoArDesde, DateTimeOffset LidoEm, string Versao, long SessoesAbertas, long PicoDeSessoes, long PedidosAgora, long ConexoesAbertas,
    BancoAgora Banco, long Erros, int ErrosNaUltimaHora, long MemoriaEmMb, long TarefasNaFila, TempoDeResposta? TodasAsTelas,
    IReadOnlyList<TempoDeResposta> Telas, IReadOnlyList<TempoDeResposta> Paginas, IReadOnlyList<MedidorBruto> Brutos,
    long ConsultasLentas = 0, long PedidosComFalha = 0);

public interface ISituacaoDoSistema
{
    RetratoDoSistema Retrato();
}

/// <summary>
/// v113: lê os medidores DENTRO do processo (MeterListener) e guarda o retrato na memória: os do CDML (<see cref="Medidores"/>, e as
/// consultas lentas do banco, "CDML.Banco"),
/// os do ASP.NET (pedidos HTTP, conexões), os do banco (Npgsql: conexões e fila) e, quando existirem (.NET 10), os do Blazor.
/// Nada é gravado em disco nem enviado para fora; ao reiniciar o servidor, a conta recomeça. Um por processo.
/// </summary>
public sealed class SituacaoDoSistema : ISituacaoDoSistema, IDisposable
{
    /// <summary>A ação que passa disto conta como lenta.</summary>
    public const double LentaAPartirDeMs = 1000;

    private const int AmostrasPorTela = 300;
    private const int TelasNoMaximo = 300;
    private static readonly string[] Ouvidos = [Medidores.Nome, CDML.Infraestrutura.Persistencia.ConsultaLentaNoBanco.NomeDoMedidor, "Microsoft.AspNetCore.Hosting", "Microsoft.AspNetCore.Server.Kestrel", "Npgsql", "Microsoft.AspNetCore.Components"];

    private readonly MeterListener _ouvinte = new();
    private readonly TimeProvider _relogio;
    private readonly object _trava = new();
    private readonly Dictionary<string, double> _valores = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, Tempos>> _tempos = new(StringComparer.Ordinal);
    private readonly Queue<DateTimeOffset> _errosRecentes = new();
    private readonly DateTimeOffset _noArDesde;
    private long _pico;
    private long _pedidosComFalha;

    public SituacaoDoSistema(TimeProvider relogio)
    {
        _relogio = relogio;
        _noArDesde = relogio.GetUtcNow();
        _ouvinte.InstrumentPublished = (instrumento, ouvinte) =>
        {
            if (Ouvidos.Any(o => instrumento.Meter.Name.StartsWith(o, StringComparison.Ordinal))) ouvinte.EnableMeasurementEvents(instrumento);
        };
        _ouvinte.SetMeasurementEventCallback<double>((i, v, etiquetas, _) => Medir(i, v, etiquetas));
        _ouvinte.SetMeasurementEventCallback<long>((i, v, etiquetas, _) => Medir(i, v, etiquetas));
        _ouvinte.SetMeasurementEventCallback<int>((i, v, etiquetas, _) => Medir(i, v, etiquetas));
        _ouvinte.Start();
    }

    public void Dispose() => _ouvinte.Dispose();

    private void Medir(Instrument instrumento, double valor, ReadOnlySpan<KeyValuePair<string, object?>> etiquetas)
    {
        var tipo = instrumento.GetType().Name;
        lock (_trava)
        {
            if (tipo.StartsWith("Histogram", StringComparison.Ordinal))
            {
                var emMs = instrumento.Unit == "s" ? valor * 1000 : valor;
                var chave = instrumento.Name switch
                {
                    Medidores.DoTempoDaTela => Etiqueta(etiquetas, "tela") ?? "/",
                    // A rota já vem como molde (MedidorDosPedidos); o pedido com 5xx também conta à parte, para os erros por mil.
                    Medidores.DoTempoDoPedido => Etiqueta(etiquetas, "rota") ?? MedidorDosPedidos.SemRota,
                    _ => string.Empty,
                };
                if (instrumento.Name == Medidores.DoTempoDoPedido && Etiqueta(etiquetas, "classe") == "5xx") _pedidosComFalha++;
                if (!_tempos.TryGetValue(instrumento.Name, out var porChave)) _tempos[instrumento.Name] = porChave = new(StringComparer.Ordinal);
                if (!porChave.TryGetValue(chave, out var t))
                {
                    if (porChave.Count >= TelasNoMaximo) chave = "(outras)";
                    if (!porChave.TryGetValue(chave, out t)) porChave[chave] = t = new Tempos();
                }

                t.Somar(emMs);
                return;
            }

            // O estado da conexão do banco (em uso, livre) vem na etiqueta: cada estado é um valor.
            var nome = Etiqueta(etiquetas, "state") is { } estado ? $"{instrumento.Name}[{estado}]" : instrumento.Name;
            _valores[nome] = tipo.StartsWith("Observable", StringComparison.Ordinal) ? valor : _valores.GetValueOrDefault(nome) + valor;
            if (instrumento.Name == Medidores.DasSessoes) _pico = Math.Max(_pico, (long)_valores[nome]);
            if (instrumento.Name == Medidores.DosErros)
            {
                _errosRecentes.Enqueue(_relogio.GetUtcNow());
                while (_errosRecentes.Count > 5000) _errosRecentes.Dequeue();
            }
        }
    }

    private static string? Etiqueta(ReadOnlySpan<KeyValuePair<string, object?>> etiquetas, string chave)
    {
        foreach (var e in etiquetas)
        {
            if (e.Key == chave) return e.Value?.ToString();
        }

        return null;
    }

    public RetratoDoSistema Retrato()
    {
        _ouvinte.RecordObservableInstruments();
        var agora = _relogio.GetUtcNow();
        lock (_trava)
        {
            while (_errosRecentes.Count > 0 && _errosRecentes.Peek() < agora.AddHours(-1)) _errosRecentes.Dequeue();
            long V(string nome) => (long)_valores.GetValueOrDefault(nome);
            var telas = Lista(Medidores.DoTempoDaTela);
            var comandos = _tempos.TryGetValue("db.client.commands.duration", out var c) && c.Values.FirstOrDefault() is { Vezes: > 0 } t ? t.Soma / t.Vezes : (double?)null;
            var banco = new BancoAgora(V("db.client.connections.usage[used]"), V("db.client.connections.usage[idle]"), V("db.client.connections.max"),
                V("db.client.connections.pending_requests"), comandos, _valores.Keys.Any(k => k.StartsWith("db.client.", StringComparison.Ordinal)) || comandos is not null);
            var todas = _tempos.TryGetValue(Medidores.DoTempoDaTela, out var porTela) && porTela.Count > 0 ? Tempos.Juntar("Todas as telas", porTela.Values) : null;
            return new RetratoDoSistema(_noArDesde, agora, Versao, V(Medidores.DasSessoes), _pico, V("http.server.active_requests"), V("kestrel.active_connections"),
                banco, V(Medidores.DosErros), _errosRecentes.Count, Environment.WorkingSet / (1024 * 1024), ThreadPool.PendingWorkItemCount, todas,
                telas, Lista(Medidores.DoTempoDoPedido),
                _valores.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => new MedidorBruto(v.Key, v.Value)).ToList(),
                V(CDML.Infraestrutura.Persistencia.ConsultaLentaNoBanco.DasLentas), _pedidosComFalha);
        }
    }

    private List<TempoDeResposta> Lista(string instrumento) =>
        _tempos.TryGetValue(instrumento, out var porChave)
            ? porChave.Select(p => p.Value.Resumo(p.Key)).OrderByDescending(r => r.P95Ms).ThenBy(r => r.Tela, StringComparer.Ordinal).ToList()
            : [];

    /// <summary>A versão no ar: a do pacote e o começo do commit ("1.0.0+0419f10").</summary>
    public static string Versao { get; } = VersaoCurta(typeof(SituacaoDoSistema).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    public static string VersaoCurta(string? versao)
    {
        if (string.IsNullOrWhiteSpace(versao)) return "desconhecida";
        var mais = versao.IndexOf('+', StringComparison.Ordinal);
        return mais < 0 || versao.Length <= mais + 8 ? versao : versao[..(mais + 8)];
    }

    /// <summary>As medidas de uma tela: a soma de tudo desde que o servidor subiu e as últimas amostras, para os 95%.</summary>
    private sealed class Tempos
    {
        private readonly double[] _ultimas = new double[AmostrasPorTela];
        private int _proxima;

        public long Vezes { get; private set; }

        public double Soma { get; private set; }

        public double Maior { get; private set; }

        public long Lentas { get; private set; }

        public void Somar(double ms)
        {
            Vezes++;
            Soma += ms;
            Maior = Math.Max(Maior, ms);
            if (ms >= LentaAPartirDeMs) Lentas++;
            _ultimas[_proxima] = ms;
            _proxima = (_proxima + 1) % AmostrasPorTela;
        }

        private IEnumerable<double> Amostras => _ultimas.Take((int)Math.Min(Vezes, AmostrasPorTela));

        public TempoDeResposta Resumo(string tela)
        {
            var amostras = Amostras.ToList();
            return new(tela, Vezes, Vezes == 0 ? 0 : Soma / Vezes, Percentil(amostras, 95), Maior, Lentas, Percentil(amostras, 50), Percentil(amostras, 99));
        }

        public static TempoDeResposta Juntar(string nome, IEnumerable<Tempos> todas)
        {
            var lista = todas.ToList();
            var vezes = lista.Sum(t => t.Vezes);
            var amostras = lista.SelectMany(t => t.Amostras).ToList();
            return new(nome, vezes, vezes == 0 ? 0 : lista.Sum(t => t.Soma) / vezes, Percentil(amostras, 95), lista.Max(t => t.Maior), lista.Sum(t => t.Lentas),
                Percentil(amostras, 50), Percentil(amostras, 99));
        }
    }

    /// <summary>O valor abaixo do qual ficam 95% das amostras (a amostra mais alta dentro dos 95%); 0 sem amostra.</summary>
    public static double Percentil95(IEnumerable<double> amostras) => Percentil(amostras, 95);

    /// <summary>
    /// O percentil pelo posto mais próximo: a amostra mais alta dentro dos <paramref name="por100"/>% (50 = a mediana, 99 = 99 de cada
    /// 100 até ali). 0 sem amostra. O mesmo cálculo da prova de carga, para os números baterem.
    /// </summary>
    public static double Percentil(IEnumerable<double> amostras, double por100)
    {
        var ordenadas = amostras.Order().ToList();
        return ordenadas.Count == 0 ? 0 : ordenadas[Math.Clamp((int)Math.Ceiling(ordenadas.Count * por100 / 100) - 1, 0, ordenadas.Count - 1)];
    }
}
