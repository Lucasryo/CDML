using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

public sealed record PessoaDaEquipe(Guid UsuarioId, string Nome);

/// <param name="Lido">Para quem lê: se já leu. Para quem mandou (<see cref="ServicoDosRecadosInternos.EnviadosAsync"/>): se a pessoa leu (para todos: se alguém leu).</param>
/// <param name="Leituras">Quantas pessoas leram (útil no recado para todos).</param>
public sealed record RecadoInternoNaTela(Guid RecadoId, string De, bool ParaTodos, string? Para, string Assunto, string? Texto, bool Urgente,
    DateTimeOffset EnviadoEm, bool Lido, int Leituras);

/// <summary>O que o sino mostra: quantos recados internos novos e o mais recente.</summary>
public sealed record RecadosInternosNovos(int Quantidade, int Urgentes, string? UltimoDe, string? UltimoAssunto);

public interface IServicoDosRecadosInternos
{
    Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default);

    Task<Resultado<Guid>> EnviarAsync(DadosDoRecadoInterno dados, CancellationToken ct = default);

    Task<IReadOnlyList<RecadoInternoNaTela>> RecebidosAsync(CancellationToken ct = default);

    Task<IReadOnlyList<RecadoInternoNaTela>> EnviadosAsync(CancellationToken ct = default);

    Task<Resultado> MarcarComoLidoAsync(Guid recadoId, CancellationToken ct = default);

    Task<RecadosInternosNovos> NovosAsync(CancellationToken ct = default);
}

/// <summary>
/// Os recados internos (decisão do dono, 19/11/2026): a gerência, o Master e a recepção mandam para uma pessoa da equipe (que
/// recebe o aviso no sino) ou para todos. Receber e ler pede a permissão "ler os da equipe", que toda a equipe tem (a TV da sala de espera, não). Quem leu e
/// quando fica gravado; nada se apaga. Os recebidos mostram os últimos 90 dias.
/// </summary>
public sealed class ServicoDosRecadosInternos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDosRecadosInternos
{
    public static readonly TimeSpan Janela = TimeSpan.FromDays(90);

    public async Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDasPendencias.Internos);
        var eu = Usuario.Id;
        var pessoas = await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => u.Ativo && u.Id != eu).OrderBy(u => u.Nome)
            .Select(u => new PessoaDaEquipe(u.Id, u.Nome)), ct).ConfigureAwait(false);
        return pessoas;
    }

    public Task<Resultado<Guid>> EnviarAsync(DadosDoRecadoInterno dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDasPendencias.Internos, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            string? paraNome = null;
            if (!dados.ParaTodos && dados.ParaUsuarioId is { } para)
            {
                paraNome = (await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => u.Id == para && u.Ativo).Select(u => u.Nome), ct).ConfigureAwait(false))
                    .FirstOrDefault() ?? throw new RegraVioladaException("Essa pessoa não está mais ativa no sistema: escolha outra.", "para");
            }

            var recado = RecadoInterno.Enviar(dados, paraNome, Autor, Agora);
            Dados.Adicionar(recado);
            Auditar("recado-interno.enviado", nameof(RecadoInterno), recado.Id,
                $"Recado interno \"{recado.Assunto}\" para {(recado.ParaTodos ? "todos" : recado.ParaNome)}{(recado.Urgente ? " (urgente)" : string.Empty)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return recado.Id;
        }, ct);

    public async Task<IReadOnlyList<RecadoInternoNaTela>> RecebidosAsync(CancellationToken ct = default)
    {
        if (Usuario.Id is not { } eu || !Usuario.Pode(PermissoesDasPendencias.LerDaEquipe)) return [];
        var desde = Agora - Janela;
        var recados = await Dados.ListarAsync(Dados.Ler<RecadoInterno>()
            .Where(r => (r.ParaTodos || r.ParaUsuarioId == eu) && r.DeId != eu && r.EnviadoEm >= desde)
            .OrderByDescending(r => r.EnviadoEm), ct).ConfigureAwait(false);
        var ids = recados.Select(r => r.Id).ToList();
        var lidos = ids.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<LeituraDeRecadoInterno>()
            .Where(l => l.UsuarioId == eu && ids.Contains(l.RecadoId)).Select(l => l.RecadoId), ct).ConfigureAwait(false)).ToHashSet();
        return recados.Select(r => NaTela(r, lidos.Contains(r.Id), 0)).ToList();
    }

    public async Task<IReadOnlyList<RecadoInternoNaTela>> EnviadosAsync(CancellationToken ct = default)
    {
        if (Usuario.Id is not { } eu || !Usuario.Pode(PermissoesDasPendencias.Internos)) return [];
        var desde = Agora - Janela;
        var recados = await Dados.ListarAsync(Dados.Ler<RecadoInterno>().Where(r => r.DeId == eu && r.EnviadoEm >= desde).OrderByDescending(r => r.EnviadoEm), ct)
            .ConfigureAwait(false);
        var ids = recados.Select(r => r.Id).ToList();
        var leituras = ids.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<LeituraDeRecadoInterno>().Where(l => ids.Contains(l.RecadoId)).Select(l => l.RecadoId), ct)
            .ConfigureAwait(false)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        return recados.Select(r =>
        {
            var n = leituras.GetValueOrDefault(r.Id);
            return NaTela(r, n > 0, n);
        }).ToList();
    }

    public async Task<Resultado> MarcarComoLidoAsync(Guid recadoId, CancellationToken ct = default)
    {
        if (Usuario.Id is not { } eu || !Usuario.Pode(PermissoesDasPendencias.LerDaEquipe)) return Resultado.Falha("Entre de novo para ler o recado.");
        var recado = (await Dados.ListarAsync(Dados.Ler<RecadoInterno>().Where(r => r.Id == recadoId), ct).ConfigureAwait(false)).FirstOrDefault();
        if (recado is null || !recado.EhPara(eu)) return Resultado.Falha("Recado não encontrado: recarregue a tela.");
        var jaLido = (await Dados.ListarAsync(Dados.Ler<LeituraDeRecadoInterno>().Where(l => l.RecadoId == recadoId && l.UsuarioId == eu), ct).ConfigureAwait(false)).Count > 0;
        if (jaLido) return Resultado.Ok();
        Dados.Adicionar(LeituraDeRecadoInterno.Registrar(recadoId, eu, Agora));
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task<RecadosInternosNovos> NovosAsync(CancellationToken ct = default)
    {
        var naoLidos = (await RecebidosAsync(ct).ConfigureAwait(false)).Where(r => !r.Lido).ToList();
        var ultimo = naoLidos.FirstOrDefault();
        return new RecadosInternosNovos(naoLidos.Count, naoLidos.Count(r => r.Urgente), ultimo?.De, ultimo?.Assunto);
    }

    private static RecadoInternoNaTela NaTela(RecadoInterno r, bool lido, int leituras) =>
        new(r.Id, r.DeNome, r.ParaTodos, r.ParaNome, r.Assunto, r.Texto, r.Urgente, r.EnviadoEm, lido, leituras);
}
