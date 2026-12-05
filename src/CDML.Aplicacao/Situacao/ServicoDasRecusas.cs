using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Gestao;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Situacao;

namespace CDML.Aplicacao.Situacao;

/// <summary>Uma recusa na lista: o que a pessoa viu (o modelo), onde, com que perfil e quantas vezes no dia.</summary>
public sealed record RecusaNaLista(DateOnly Dia, string Motivo, string Frase, string Campo, string Operacao, string Tela, string Perfil, long Vezes,
    DateTimeOffset PrimeiraVez, DateTimeOffset UltimaVez);

/// <summary>O total de um dia.</summary>
public sealed record RecusasNoDia(DateOnly Dia, long Vezes, int Diferentes);

/// <summary>As recusas dos últimos dias: o total por dia e as linhas (as mais frequentes primeiro, dentro de cada dia).</summary>
public sealed record RecusasDosDias(IReadOnlyList<RecusasNoDia> Dias, IReadOnlyList<RecusaNaLista> Recusas);

/// <summary>
/// v114 (Bloco 3i, recusas visíveis): grava as recusas somadas na memória (uma linha por dia e assinatura) e lista para a Gestão.
/// Ler: Gestao.VerSituacao (o Master), na mesma porta da caixa de erros. Somar é do próprio sistema (o gravador de fundo).
/// </summary>
public interface IServicoDasRecusas
{
    Task SomarAsync(IReadOnlyList<RecusaVista> vistas, CancellationToken ct = default);

    Task<RecusasDosDias> ListarAsync(int dias, CancellationToken ct = default);
}

public sealed class ServicoDasRecusas(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDasRecusas
{
    public const int NaLista = 300;
    public const int DiasNoMaximo = 31;
    public const int TentativasDeSomar = 5;

    public async Task SomarAsync(IReadOnlyList<RecusaVista> vistas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vistas);
        if (vistas.Count == 0) return;
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                var dias = vistas.Select(v => v.Dia).Distinct().ToList();
                var assinaturas = vistas.Select(v => v.Assinatura).Distinct().ToList();
                var ja = (await Dados.ListarAsync(Dados.Consultar<RecusaDoDia>().Where(r => dias.Contains(r.Dia) && assinaturas.Contains(r.Assinatura)), ct)
                        .ConfigureAwait(false))
                    .ToDictionary(r => (r.Dia, r.Assinatura));
                foreach (var v in vistas)
                {
                    if (ja.TryGetValue((v.Dia, v.Assinatura), out var r))
                    {
                        r.Somar(v.Vezes, v.PrimeiraVez, v.UltimaVez);
                    }
                    else
                    {
                        r = RecusaDoDia.Registrar(v.Dia, v.Assinatura, v.Motivo, v.Frase, v.Campo, v.Operacao, v.Tela, v.Perfil, v.Vezes, v.PrimeiraVez, v.UltimaVez);
                        Dados.Adicionar(r);
                        ja[(v.Dia, v.Assinatura)] = r;
                    }
                }

                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return;
            }
            catch (RegistroRepetidoException) when (tentativa < TentativasDeSomar)
            {
                Dados.Descartar();   // outro gravador criou a mesma linha no mesmo instante: relê e soma
            }
            catch (GravacaoConcorrenteException) when (tentativa < TentativasDeSomar)
            {
                Dados.Descartar();   // outro gravador somou na mesma linha: relê e soma de novo
            }
        }
    }

    public async Task<RecusasDosDias> ListarAsync(int dias, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaGestao.VerSituacao);
        var desde = Hoje.AddDays(-(Math.Clamp(dias, 1, DiasNoMaximo) - 1));
        // Os totais vêm do banco (somam também as linhas que passam do limite da lista); o registro só se monta na memória.
        var totais = await Dados.ListarAsync(Dados.Ler<RecusaDoDia>().Where(r => r.Dia >= desde)
            .GroupBy(r => r.Dia).Select(g => new { Dia = g.Key, Vezes = g.Sum(r => r.Contagem), Diferentes = g.Count() }), ct).ConfigureAwait(false);
        var porDia = totais.OrderByDescending(d => d.Dia).Select(d => new RecusasNoDia(d.Dia, d.Vezes, d.Diferentes)).ToList();
        var linhas = await Dados.ListarAsync(Dados.Ler<RecusaDoDia>().Where(r => r.Dia >= desde)
            .OrderByDescending(r => r.Dia).ThenByDescending(r => r.Contagem).ThenByDescending(r => r.UltimaVez).Take(NaLista), ct).ConfigureAwait(false);
        return new RecusasDosDias(porDia, linhas.Select(r => new RecusaNaLista(r.Dia, r.Motivo, r.Frase, r.Campo, r.Operacao, r.Tela, r.Perfil, r.Contagem,
            r.PrimeiraVez, r.UltimaVez)).ToList());
    }
}
