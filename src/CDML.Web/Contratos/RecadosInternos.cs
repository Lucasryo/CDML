using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

// Os recados internos (para uma pessoa da equipe ou para todos), como a tela e o sino leem. Os registros são os da aplicação.

public interface IRecadosInternosNaTela
{
    Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default);

    Task<Resultado<Guid>> EnviarAsync(DadosDoRecadoInterno dados, CancellationToken ct = default);

    Task<IReadOnlyList<RecadoInternoNaTela>> RecebidosAsync(CancellationToken ct = default);

    Task<IReadOnlyList<RecadoInternoNaTela>> EnviadosAsync(CancellationToken ct = default);

    Task<Resultado> MarcarComoLidoAsync(Guid recadoId, CancellationToken ct = default);

    Task<RecadosInternosNovos> NovosAsync(CancellationToken ct = default);
}
