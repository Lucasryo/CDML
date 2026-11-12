using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Infraestrutura.Persistencia.Financeiro;

/// <summary>
/// Os feriados locais cadastrados, em memória (a tabela é pequena): lida do banco na primeira
/// pergunta e de novo depois de cada inclusão ou remoção. O calendário pergunta ano a ano, de forma
/// síncrona e muitas vezes por segundo; por isso não vai ao banco a cada pergunta.
/// </summary>
public sealed class FeriadosLocaisDoBanco(IServiceScopeFactory escopos) : IFeriadosLocaisCadastrados
{
    private readonly object _trava = new();
    private Dictionary<int, IReadOnlyList<Feriado>>? _porAno;

    public IReadOnlyList<Feriado> DoAno(int ano)
    {
        var mapa = _porAno;
        if (mapa is null)
        {
            lock (_trava)
            {
                mapa = _porAno ??= Carregar();
            }
        }

        return mapa.TryGetValue(ano, out var lista) ? lista : [];
    }

    public void Recarregar()
    {
        lock (_trava)
        {
            _porAno = null;
        }
    }

    private Dictionary<int, IReadOnlyList<Feriado>> Carregar()
    {
        using var escopo = escopos.CreateScope();
        var dados = escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>();
        var todos = dados.ListarAsync(dados.Ler<FeriadoLocal>().OrderBy(f => f.Data).Select(f => new { f.Data, f.Nome })).GetAwaiter().GetResult();
        return todos.GroupBy(f => f.Data.Year).ToDictionary(g => g.Key, g => (IReadOnlyList<Feriado>)g.Select(f => new Feriado(f.Data, f.Nome, false)).ToList());
    }
}
