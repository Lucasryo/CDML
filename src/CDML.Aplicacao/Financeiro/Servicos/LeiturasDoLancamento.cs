using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// O que vem preenchido no lançamento (padrões de UX, §8): a última conta da contraparte e as contrapartes recentes.
/// Só leitura. Conta cancelada não conta; baixa estornada não conta; cadastro desativado volta nulo.
/// </summary>
public sealed class LeiturasDoLancamento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), ILeiturasDoLancamento
{
    /// <summary>O máximo de recentes que uma tela pode pedir (o topo do pop-out de escolha).</summary>
    public const int MaximoDeRecentes = 20;

    public async Task<UltimaContaDaContraparte?> UltimaContaAsync(Guid contraparteId, NaturezaDoTitulo natureza, CancellationToken ct = default)
    {
        ExigirVer();
        // O título inteiro (com parcelas e rateio, que vêm junto) da conta mais recente desta contraparte.
        var t = await Dados.PrimeiroAsync(
            Dados.Ler<Titulo>()
                .Where(x => x.ContraparteId == contraparteId && x.Natureza == natureza && x.CanceladoEm == null)
                .OrderByDescending(x => x.CriadoEm),
            ct).ConfigureAwait(false);
        if (t is null)
        {
            return null;
        }

        var categoriaAtiva = await Dados.ExisteAsync(Dados.Ler<Categoria>().Where(c => c.Id == t.CategoriaId && c.Ativa && c.AceitaLancamento), ct).ConfigureAwait(false);
        // Centro só quando o rateio é um centro só (100%): rateio dividido não cabe num campo; a pessoa escolhe.
        Guid? centro = t.Rateio.Count == 1 ? t.Rateio[0].CentroDeCustoId : null;
        if (centro is { } idCentro && !await Dados.ExisteAsync(Dados.Ler<CentroDeCusto>().Where(c => c.Id == idCentro && c.Ativo), ct).ConfigureAwait(false))
        {
            centro = null;
        }

        var tipo = natureza == NaturezaDoTitulo.Pagar ? TipoDeMovimento.Pagamento : TipoDeMovimento.Recebimento;
        var baixa = await Dados.PrimeiroAsync(
            Dados.Ler<Movimento>()
                .Where(m => m.ContraparteId == contraparteId && m.Tipo == tipo && m.EstornadoPorId == null)
                .OrderByDescending(m => m.Data).ThenByDescending(m => m.RegistradoEm)
                .Select(m => new
                {
                    Forma = Dados.Ler<FormaDePagamento>().Where(f => f.Id == m.FormaDePagamentoId && f.Ativa).Select(f => (Guid?)f.Id).FirstOrDefault(),
                    Conta = Dados.Ler<ContaFinanceira>().Where(c => c.Id == m.ContaFinanceiraId && c.Ativa).Select(c => (Guid?)c.Id).FirstOrDefault(),
                }),
            ct).ConfigureAwait(false);

        return new UltimaContaDaContraparte(contraparteId, t.CriadoEm, t.Descricao, categoriaAtiva ? t.CategoriaId : null, centro,
            t.ValorTotal, t.Parcelas.Count, baixa?.Forma, baixa?.Conta);
    }

    public async Task<IReadOnlyList<Guid>> ContrapartesRecentesAsync(NaturezaDoTitulo natureza, int quantas, CancellationToken ct = default)
    {
        ExigirVer();
        var n = Math.Clamp(quantas, 0, MaximoDeRecentes);
        if (n == 0)
        {
            return [];
        }

        return await Dados.ListarAsync(
            Dados.Ler<Titulo>()
                .Where(x => x.Natureza == natureza && x.CanceladoEm == null)
                .GroupBy(x => x.ContraparteId)
                .Select(g => new { Id = g.Key, Ultima = g.Max(x => x.CriadoEm) })
                .OrderByDescending(x => x.Ultima)
                .Take(n)
                .Select(x => x.Id),
            ct).ConfigureAwait(false);
    }
}
