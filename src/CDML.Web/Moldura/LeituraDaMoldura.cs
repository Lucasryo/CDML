using System.Collections.Concurrent;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Ligacoes;

namespace CDML.Web.Moldura;

/// <summary>Tudo o que a moldura mostra, lido de uma vez: o que está desligado, os números do menu, o sino, o anel e os convênios.</summary>
/// <param name="ContagensLidas">Falso: a leitura dos números falhou (o menu fica sem número, nunca quebrado).</param>
/// <param name="AvisosFalharam">Verdadeiro: o sino não pôde ser lido (ele diz isso e oferece "Tentar de novo").</param>
/// <param name="Roteiro">A primeira configuração (o anel), só para quem a abre e enquanto a clínica não está pronta.</param>
/// <param name="SemConvenio">A clínica não usa convênio: a porta Convênios sai do menu.</param>
/// <param name="ChatNaoLidas">As mensagens do chat da equipe que a pessoa não leu (nulo: chat desligado ou não lido).</param>
public sealed record RetratoDaMoldura(IReadOnlySet<string> Desligados, IReadOnlyDictionary<string, int> Contagens, bool ContagensLidas,
    AvisosDaCentral? Avisos, bool AvisosFalharam, RoteiroAvaliado? Roteiro, bool SemConvenio, int? ChatNaoLidas = null);

/// <summary>
/// O que a leitura da moldura já leu, para o sino (<see cref="Ligacoes.AvisosSobreAsLeituras"/>) não ler de novo na mesma operação:
/// as contagens do menu e o anel. Um por escopo; fora da moldura fica vazio, e o sino lê sozinho como antes.
/// </summary>
public sealed class MemoriaDaLeitura
{
    public IReadOnlyDictionary<string, int>? Contagens { get; set; }

    public RoteiroAvaliado? Roteiro { get; set; }

    /// <summary>A clínica já terminou a primeira configuração (o sino não avalia de novo).</summary>
    public bool ClinicaPronta { get; set; }
}

/// <summary>
/// O retrato da moldura de cada pessoa, guardado por pouco tempo (um por processo). Um retrato vale para todas as telas e abas da
/// pessoa por <see cref="Validade"/>; o que ela grava o descarta na hora (<see cref="PorOperacao"/> chama <see cref="Invalidar"/>).
/// </summary>
public sealed class CacheDaMoldura : IDisposable
{
    /// <summary>A mensagem do chat que chega descarta o retrato de quem a recebe (o contador do ícone nunca fica 20 s atrás).</summary>
    public CacheDaMoldura(CanalDoChat? canal = null)
    {
        if (canal is not null) canal.Mudou += (_, pessoas) => { foreach (var p in pessoas) Invalidar(p); };
        // Recurso ligado ou desligado vale na hora para todo mundo (menu, rota e chat): todos os retratos saem.
        CDML.Aplicacao.Recursos.CacheDosRecursos.AlgumRecursoMudou += EsquecerTodos;
    }

    private void EsquecerTodos()
    {
        lock (_travaDaMarca)
        {
            Interlocked.Increment(ref _geracao);
            _clinicaPronta = false;
        }

        _retratos.Clear();
    }

    /// <summary>
    /// Sobe a cada descarte. A leitura que começou antes de um descarte não guarda o que leu (ela pode ter lido o recurso ainda
    /// ligado, ou o número de antes da gravação) e quem pede de novo não reaproveita essa leitura.
    /// </summary>
    public long Geracao => Interlocked.Read(ref _geracao);

    private long _geracao;

    public void Dispose() => CDML.Aplicacao.Recursos.CacheDosRecursos.AlgumRecursoMudou -= EsquecerTodos;

    /// <summary>
    /// v98 (Chefe, 30/11/2026, "50 conexões com 2 ou 3 pessoas"): a moldura relia TUDO a cada troca de tela, em escopos próprios e
    /// paralelos (277 comandos SQL por troca, medidos em IdasAoBancoPorTelaTests). Os números do menu e o sino não precisam ser do
    /// segundo: 20 s, e o que a própria pessoa grava aparece na próxima tela.
    /// </summary>
    public static readonly TimeSpan Validade = TimeSpan.FromSeconds(20);

    private readonly ConcurrentDictionary<Guid, (RetratoDaMoldura Retrato, DateTimeOffset Em)> _retratos = new();
    private volatile bool _clinicaPronta;

    /// <summary>
    /// Só a prévia: o "ver como" troca o perfil da MESMA pessoa e o "primeiro uso" desfaz a configuração. Nenhum retrato guardado
    /// vale mais, e a clínica volta a ser avaliada (CI do #317: o Master herdava, por 20 s, a moldura do perfil anterior, sem o anel).
    /// </summary>
    public void RecomecarNaPrevia()
    {
        _clinicaPronta = false;
        EsquecerTodos();
    }

    internal RetratoDaMoldura? Atual(Guid usuario, DateTimeOffset agora) =>
        _retratos.TryGetValue(usuario, out var r) && agora - r.Em < Validade ? r.Retrato : null;

    internal void Guardar(Guid usuario, RetratoDaMoldura retrato, DateTimeOffset agora, long geracaoDaLeitura)
    {
        if (geracaoDaLeitura == Geracao) _retratos[usuario] = (retrato, agora);
    }

    /// <summary>A pessoa gravou algo: a próxima moldura dela lê de novo.</summary>
    public void Invalidar(Guid usuario)
    {
        lock (_travaDaMarca)
        {
            Interlocked.Increment(ref _geracao);
            // A gravação pode ter sido da configuração (um passo desfeito): o anel volta a ser avaliado na próxima moldura.
            _clinicaPronta = false;
        }

        _retratos.TryRemove(usuario, out _);
    }

    private long _prontaEm;

    /// <summary>A geração e a marca mudam juntas: uma avaliação não remarca "pronta" no meio de um descarte.</summary>
    private readonly object _travaDaMarca = new();

    /// <summary>
    /// v98-2 (Chefe, 30/11/2026): a marca "clínica pronta" vale o mesmo que um retrato (<see cref="Validade"/>) e cai com qualquer
    /// descarte. Antes ela ficava para sempre no processo: um passo desfeito depois (uma sala inativada, uma conta apagada) não
    /// trazia o anel de volta até o sistema reiniciar.
    /// </summary>
    public bool ClinicaProntaEm(DateTimeOffset agora) => _clinicaPronta && agora.UtcTicks - Interlocked.Read(ref _prontaEm) < Validade.Ticks;

    /// <summary>
    /// Marca "pronta" só se nada foi descartado desde que a leitura começou (<paramref name="geracaoDaLeitura"/>): a avaliação que
    /// começou antes de uma gravação na configuração pode ter lido o passo ainda pronto (revisão da Qualidade do cb729931).
    /// </summary>
    internal void MarcarClinicaProntaEm(DateTimeOffset agora, long geracaoDaLeitura)
    {
        lock (_travaDaMarca)
        {
            if (geracaoDaLeitura != Geracao) return;
            Interlocked.Exchange(ref _prontaEm, agora.UtcTicks);
            _clinicaPronta = true;
        }
    }
}

/// <summary>
/// A leitura da moldura de UM circuito (menu, sino, anel). Antes cada peça lia sozinha a cada troca de tela, em paralelo e em
/// escopos próprios (o sino e o anel nem passavam pelo <see cref="LimiteDeLeituras"/>). Agora: uma operação só, em sequência, numa
/// vaga do circuito (no máximo UMA conexão para a moldura inteira); as peças que pedem juntas recebem a mesma leitura; e o retrato
/// vale <see cref="CacheDaMoldura.Validade"/> para a pessoa.
/// </summary>
public sealed partial class LeituraDaMoldura(IServiceProvider circuito, IUsuarioAtual usuario, CacheDaMoldura cache, IRelogio relogio, ILogger<LeituraDaMoldura> log)
{
    private readonly object _trava = new();
    private Task<RetratoDaMoldura>? _emCurso;
    private long _geracaoDoEmCurso;

    /// <summary>O retrato da pessoa: do cache, da leitura que já está correndo ou de uma leitura nova. <paramref name="forcar"/>: ignora o cache.</summary>
    public Task<RetratoDaMoldura> LerAsync(bool forcar = false)
    {
        // v98 (CI da rodada): quem está na tela é lido UMA vez, aqui, antes de qualquer await. Depois de uma troca de página inteira o
        // circuito velho e o provedor dele já foram descartados, e ler o IUsuarioAtual lá na frente derrubava o circuito
        // (ObjectDisposedException em UsuarioDaPrevia.QuemEntrou, "Unhandled exception in circuit").
        Quem quem;
        try { quem = new Quem(usuario.Id, PermissaoDasTelas.PodeAbrir(usuario, "faturamento"), PermissaoDasTelas.PodeAbrir(usuario, "configuracao/inicial")); }
        catch (ObjectDisposedException) { return Task.FromResult(Vazio); }

        if (!forcar && quem.Id is { } id && cache.Atual(id, relogio.Agora) is { } guardado) return Task.FromResult(guardado);
        lock (_trava)
        {
            var geracao = cache.Geracao;
            if (_emCurso is { IsCompleted: false } correndo && _geracaoDoEmCurso == geracao && !forcar) return correndo;
            _geracaoDoEmCurso = geracao;
            _emCurso = LerDoBancoAsync(geracao, quem);
            return _emCurso;
        }
    }

    /// <summary>Quem está na tela, lido uma vez (o Id e o que a moldura precisa saber das permissões).</summary>
    private sealed record Quem(Guid? Id, bool AbreFaturamento, bool AbreConfiguracaoInicial);

    /// <summary>A moldura de um circuito que já fechou: nada, sem erro e sem cache (a pessoa saiu da tela).</summary>
    private static readonly RetratoDaMoldura Vazio = new(new HashSet<string>(), new Dictionary<string, int>(), false, null, false, null, false);

    private async Task<RetratoDaMoldura> LerDoBancoAsync(long geracao, Quem quem)
    {
        LimiteDeLeituras? limite;
        AsyncServiceScope? escopo;
        try
        {
            limite = circuito.GetService<LimiteDeLeituras>();
            // O escopo abre aqui, na thread do circuito (leva quem está na tela); a leitura roda fora dela.
            escopo = circuito.GetService<EscopoDeOperacao>()?.Abrir();
        }
        catch (ObjectDisposedException)
        {
            return Vazio;
        }

        var servicos = escopo?.ServiceProvider ?? circuito;
        var comVaga = false;
        try
        {
            if (limite is not null)
            {
                comVaga = await limite.EntrarAsync().ConfigureAwait(false);
                if (!comVaga) return Vazio;   // o circuito fechou: a pessoa saiu
            }

            var retrato = await Task.Run(() => LerEmSequenciaAsync(servicos, quem, geracao)).ConfigureAwait(false);
            if (quem.Id is { } id) cache.Guardar(id, retrato, relogio.Agora, geracao);
            return retrato;
        }
        catch (Exception ex) when (ex is ObjectDisposedException or OperationCanceledException)
        {
            // O circuito fechou no meio da leitura: a pessoa saiu, não é erro. Com o circuito VIVO, é defeito: fica no log (nota da
            // Qualidade sobre o c87937f7), e a moldura mostra o vazio.
            if (limite is not { Fechado: true }) NaoLeu(log, ex, "moldura, com o circuito vivo");
            return Vazio;
        }
        finally
        {
            // O escopo (e o banco dele) fecha antes de a vaga voltar: nunca mais conexões vivas que o teto (LimiteSemEsperaPresaTests).
            if (escopo is { } e) await e.DisposeAsync().ConfigureAwait(false);
            if (comVaga) limite!.Sair();
        }
    }

    /// <summary>Uma leitura depois da outra (nada em paralelo no mesmo escopo). Cada parte que falha só some, sem levar as outras.</summary>
    private async Task<RetratoDaMoldura> LerEmSequenciaAsync(IServiceProvider s, Quem quem, long geracao)
    {
#pragma warning disable CA1859 // o retrato guarda o conjunto que o serviço devolve, sem copiar
        IReadOnlySet<string> desligados = new HashSet<string>();
#pragma warning restore CA1859
        if (s.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>() is { } recursos)
        {
            try { desligados = await recursos.DesligadosAsync().ConfigureAwait(false); }
#pragma warning disable CA1031 // sem a leitura, nada some: tudo continua ligado
            catch (Exception ex) when (ex is not ObjectDisposedException and not OperationCanceledException) { NaoLeu(log, ex, "recursos"); }
        }

        IReadOnlyDictionary<string, int> contagens = new Dictionary<string, int>();
        var contagensLidas = false;
        if (s.GetService<IContagensDoMenu>() is { } c)
        {
            try
            {
                contagens = await c.LerAsync().ConfigureAwait(false);
                contagensLidas = true;
                if (s.GetService<MemoriaDaLeitura>() is { } memoria) memoria.Contagens = contagens;
            }
            catch (Exception ex) when (ex is not ObjectDisposedException and not OperationCanceledException) { NaoLeu(log, ex, "contagens do menu"); }
        }

        var semConvenio = false;
        if (quem.AbreFaturamento && s.GetService<IConveniosDaClinica>() is { } convenios)
        {
            try { semConvenio = !PortasDoFinanceiro.UsaConvenio((await convenios.ListarAsync().ConfigureAwait(false)).Select(x => x.Situacao)); }
            catch (Exception ex) when (ex is not ObjectDisposedException and not OperationCanceledException) { NaoLeu(log, ex, "convênios"); }
        }

        RoteiroAvaliado? roteiro = null;
        if (!cache.ClinicaProntaEm(relogio.Agora) && quem.AbreConfiguracaoInicial && s.GetService<IPrimeiraConfiguracao>() is { } primeira)
        {
            try
            {
                roteiro = await primeira.AvaliarAsync().ConfigureAwait(false);
                if (roteiro.ProntoParaAbrir) cache.MarcarClinicaProntaEm(relogio.Agora, geracao);
                if (s.GetService<MemoriaDaLeitura>() is { } memoria) memoria.Roteiro = roteiro;
            }
            catch (Exception ex) when (ex is not ObjectDisposedException and not OperationCanceledException) { NaoLeu(log, ex, "anel da primeira configuração"); }
#pragma warning restore CA1031
        }

        if (s.GetService<MemoriaDaLeitura>() is { } jaLido) jaLido.ClinicaPronta = cache.ClinicaProntaEm(relogio.Agora);
        AvisosDaCentral? avisos = null;
        var avisosFalharam = false;
        if (s.GetService<IAvisosDaCentral>() is { } central)
        {
            try { avisos = await central.LerAsync().ConfigureAwait(false); }
            catch (Exception ex) when (ex is not ObjectDisposedException and not OperationCanceledException) { NaoLeu(log, ex, "sino"); avisosFalharam = true; }
        }

        int? chat = null;
        if (!desligados.Contains(CDML.Dominio.Recursos.CatalogoDeRecursos.ChatDaEquipe) && s.GetService<IChatNaTela>() is { } conversas)
        {
            try { chat = await conversas.NaoLidasAsync().ConfigureAwait(false); }
#pragma warning disable CA1031 // o ícone do chat lê sozinho se esta parte falhar
            catch (Exception ex) when (ex is not ObjectDisposedException and not OperationCanceledException) { NaoLeu(log, ex, "chat"); }
#pragma warning restore CA1031
        }

        return new RetratoDaMoldura(desligados, contagens, contagensLidas, avisos, avisosFalharam, roteiro, semConvenio, chat);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Moldura: leitura falhou ({Parte}).")]
    private static partial void NaoLeu(ILogger logger, Exception erro, string parte);
}
