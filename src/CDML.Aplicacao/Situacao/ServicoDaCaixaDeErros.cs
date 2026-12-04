using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Gestao;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Situacao;

namespace CDML.Aplicacao.Situacao;

/// <summary>Um erro na caixa, para a tela.</summary>
public sealed record ErroNaCaixa(Guid Id, string Tipo, string Local, IReadOnlyList<string> Pilha, string Tela, string Versao, long Vezes, DateTimeOffset PrimeiraVez,
    DateTimeOffset UltimaVez, DateTimeOffset? ResolvidoEm, string? ResolvidoPor, int Reaberturas);

/// <summary>A caixa: quantos estão abertos, quantos resolvidos e a lista pedida.</summary>
public sealed record CaixaDeErros(int Abertos, int Resolvidos, IReadOnlyList<ErroNaCaixa> Erros);

/// <summary>
/// v113 (caixa de erros própria): cada erro não tratado do sistema, agrupado pela assinatura, com contagem, primeira e última vez,
/// versão e tela. Sem dado de paciente (ver <see cref="AssinaturaDoErro"/>). Ler e marcar como resolvido: Gestao.VerSituacao (só o
/// Master, de partida). Somar é do próprio sistema (o gravador de fundo), sem pessoa.
/// </summary>
public interface IServicoDaCaixaDeErros
{
    /// <summary>Soma à caixa os erros vistos desde a última gravação (um por assinatura). Erro que estava resolvido reabre.</summary>
    Task SomarAsync(IReadOnlyList<ErroVisto> vistos, CancellationToken ct = default);

    /// <summary>Os erros, do mais recente ao mais antigo: só os abertos, ou todos.</summary>
    Task<CaixaDeErros> ListarAsync(bool comResolvidos, CancellationToken ct = default);

    /// <summary>Marca como resolvido, com trilha. Se acontecer de novo, reabre sozinho.</summary>
    Task<Resultado> ResolverAsync(Guid id, CancellationToken ct = default);
}

public sealed class ServicoDaCaixaDeErros(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDaCaixaDeErros
{
    /// <summary>Quantos erros a lista traz no máximo (os mais recentes).</summary>
    public const int NaLista = 200;

    /// <summary>Quantas vezes o somar tenta quando cruza com outro gravador.</summary>
    public const int TentativasDeSomar = 5;

    public async Task SomarAsync(IReadOnlyList<ErroVisto> vistos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vistos);
        if (vistos.Count == 0) return;
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                var assinaturas = vistos.Select(v => v.Assinatura).Distinct().ToList();
                var jaNaCaixa = (await Dados.ListarAsync(Dados.Consultar<ErroDoSistema>().Where(e => assinaturas.Contains(e.Assinatura)), ct).ConfigureAwait(false))
                    .ToDictionary(e => e.Assinatura, StringComparer.Ordinal);
                foreach (var v in vistos)
                {
                    if (jaNaCaixa.TryGetValue(v.Assinatura, out var erro))
                    {
                        erro.Somar(v.Vezes, v.Tela, v.Versao, v.UltimaVez);
                    }
                    else
                    {
                        erro = ErroDoSistema.Registrar(v.Assinatura, v.Tipo, v.Local, v.Pilha, v.Tela, v.Versao, v.Vezes, v.PrimeiraVez, v.UltimaVez);
                        Dados.Adicionar(erro);
                        jaNaCaixa[v.Assinatura] = erro;
                    }
                }

                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return;
            }
            catch (RegistroRepetidoException) when (tentativa < TentativasDeSomar)
            {
                // Outro gravador criou a mesma assinatura no mesmo instante (índice único): relê e soma.
                Dados.Descartar();
            }
            catch (GravacaoConcorrenteException) when (tentativa < TentativasDeSomar)
            {
                // Outro gravador somou na mesma linha no mesmo instante (marca de versão): relê e soma de novo. Na última
                // tentativa a falha sobe e o gravador devolve o lote à memória.
                Dados.Descartar();
            }
        }
    }

    public async Task<CaixaDeErros> ListarAsync(bool comResolvidos, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaGestao.VerSituacao);
        var abertos = await Dados.ContarAsync(Dados.Ler<ErroDoSistema>().Where(e => e.ResolvidoEm == null), ct).ConfigureAwait(false);
        var resolvidos = await Dados.ContarAsync(Dados.Ler<ErroDoSistema>().Where(e => e.ResolvidoEm != null), ct).ConfigureAwait(false);
        var consulta = Dados.Ler<ErroDoSistema>();
        if (!comResolvidos) consulta = consulta.Where(e => e.ResolvidoEm == null);
        var erros = await Dados.ListarAsync(consulta.OrderByDescending(e => e.UltimaVez).ThenBy(e => e.Id).Take(NaLista), ct).ConfigureAwait(false);
        return new CaixaDeErros(abertos, resolvidos, erros.Select(e => new ErroNaCaixa(e.Id, e.Tipo, e.Local,
            e.Pilha.Split('\n', StringSplitOptions.RemoveEmptyEntries), e.Tela, e.Versao, e.Contagem, e.PrimeiraVez, e.UltimaVez, e.ResolvidoEm, e.ResolvidoPor, e.Reaberturas)).ToList());
    }

    public Task<Resultado> ResolverAsync(Guid id, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaGestao.VerSituacao, async () =>
        {
            var erro = await ObterAsync(Dados.Consultar<ErroDoSistema>().Where(e => e.Id == id), "Erro não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            if (!erro.Resolver(Autor.Nome, Agora)) return;   // duas abas: já estava resolvido, nada muda
            Auditar("sistema.erro-resolvido", nameof(ErroDoSistema), erro.Id, $"Erro do sistema marcado como resolvido: {erro.Tipo} em {erro.Local} ({erro.Contagem} vez(es))");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
