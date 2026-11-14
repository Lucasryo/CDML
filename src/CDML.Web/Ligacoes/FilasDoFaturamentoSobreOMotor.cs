using CDML.Aplicacao.Faturamento;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A fila de autorizações sobre IConsultasDoFaturamento e IServicoDeGuias: só tradução.</summary>
public sealed class AutorizacoesSobreOMotor(IServicoDeGuias servico, IConsultasDoFaturamento consultas) : IAutorizacoesNaTela
{
    public Task<FilaDasAutorizacoes> ListarAsync(CancellationToken ct = default) => consultas.ListarAutorizacoesAsync(ct);

    public async Task<ResultadoDaAcao> InformarAsync(Guid guiaId, DadosDaAutorizacao dados, CancellationToken ct = default) =>
        Traducao.Acao(await servico.InformarAutorizacaoAsync(guiaId, dados, ct), "Autorização informada.", CamposDaAutorizacao);

    /// <summary>O nome do campo no motor → o nome do campo na tela.</summary>
    public static readonly IReadOnlyDictionary<string, string> CamposDaAutorizacao = new Dictionary<string, string>
    {
        ["senhaDaAutorizacao"] = "Senha",
        ["dataDaAutorizacao"] = "Data",
        ["validadeDaSenha"] = "Validade",
    };
}

/// <summary>Glosas e recursos sobre IConsultasDoFaturamento e IServicoDeGuias: só tradução.</summary>
public sealed class GlosasSobreOMotor(IServicoDeGuias servico, IConsultasDoFaturamento consultas) : IGlosasNaTela
{
    public Task<FilaDeGlosasERecursos> ListarAsync(CancellationToken ct = default) => consultas.ListarGlosasAsync(ct);

    public Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default) => consultas.ObterGuiaAsync(guiaId, ct);

    public async Task<ResultadoDaAcao> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.DarComoPerdaAsync(guiaId, motivo, ct), "Glosa dada como perda.");
}
