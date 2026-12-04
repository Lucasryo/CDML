using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Consultorio.Escrita;

/// <summary>A página da busca no prontuário, ou a recusa com a frase (sem acesso, termo curto, recurso desligado).</summary>
public sealed record BuscaNaTela(ResultadoDaAcao Resultado, ResultadoDaBuscaNoProntuario? Busca);

/// <summary>
/// A escrita no consultório na tela (v111): os atalhos de texto do profissional, a trilha do "Conferir antes de assinar" e a
/// busca no prontuário. A regra é do motor (ServicoDaEscrita); a prévia monta o mesmo sobre os dados dela.
/// </summary>
public interface IEscritaNaTela
{
    Task<IReadOnlyList<AtalhoNaTela>> AtalhosAsync(string? busca = null, CancellationToken ct = default);

    /// <summary>Quem pode ter atalho (o profissional ligado a um usuário): para os outros a aba Atalhos não aparece.</summary>
    Task<bool> TemAtalhosAsync(CancellationToken ct = default);

    Task<ResultadoDaAcao> SalvarAtalhoAsync(Guid? id, string? atalho, string? texto, CancellationToken ct = default);

    Task<ResultadoDaAcao> ApagarAtalhoAsync(Guid id, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarConferenciaAsync(ConferenciaFeita feita, CancellationToken ct = default);

    Task<BuscaNaTela> BuscarNoProntuarioAsync(Guid pacienteId, string? termo, int pagina = 1, CancellationToken ct = default);

    /// <summary>Para onde o achado leva quando a tela em volta não o abre no lugar: a folha do registro (a mesma da reimpressão).</summary>
    public static string Endereco(AchadoNoProntuario a)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.Tipo == TipoDoAchado.Evolucao) return $"consultorio/atendimento/{a.Id}/folha/evolucao";
        if (a.Tipo == TipoDoAchado.DocumentoImportado) return $"consultorio/importado/{a.Id}";
        var origem = a.OrigemId ?? a.Id;
        return (a.TipoNaCentral, a.AtendimentoId) switch
        {
            (TipoNaCentral.Receita, { } at) => $"consultorio/imprimir/{at}?doc=receita&id={origem}",
            (TipoNaCentral.Atestado, { } at) => $"consultorio/imprimir/{at}?doc=atestado&id={origem}",
            (TipoNaCentral.PedidoDeExame, { } at) => $"consultorio/imprimir/{at}?doc=exames",
            (TipoNaCentral.DeclaracaoDeComparecimento, { } at) => $"consultorio/imprimir/{at}?doc=declaracao",
            (TipoNaCentral.Receita, null) => $"consultorio/imprimir/documento/{origem}?doc=receita",
            (TipoNaCentral.Atestado, null) => $"consultorio/imprimir/documento/{origem}?doc=atestado",
            (TipoNaCentral.PedidoDeExame, null) => $"consultorio/imprimir/documento/{origem}?doc=exames",
            _ => $"consultorio/documento/{origem}",
        };
    }

    /// <summary>O que o achado é, em uma palavra, para a linha do resultado.</summary>
    public static string Rotulo(AchadoNoProntuario a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return a.Tipo == TipoDoAchado.Evolucao ? a.Titulo : string.IsNullOrWhiteSpace(a.Titulo) ? "Documento" : a.Titulo;
    }
}
