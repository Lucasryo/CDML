using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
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
        DoRecurso(await servico.DarComoPerdaAsync(guiaId, motivo, ct), "Glosa dada como perda.");

    public async Task<ResultadoDaAcao> PrepararRecursoAsync(Guid guiaId, string? justificativa, CancellationToken ct = default) =>
        DoRecurso(await servico.PrepararRecursoAsync(guiaId, justificativa ?? string.Empty, ct), "Recurso preparado.");

    public async Task<ResultadoDaAcao> RegistrarEnvioAsync(Guid guiaId, DateOnly? data, string? protocolo, CancellationToken ct = default) =>
        Traducao.Faltando((data is null, "Data", "Informe o dia em que o recurso foi feito no portal do convênio."))
        ?? DoRecurso(await servico.RegistrarEnvioDoRecursoAsync(guiaId, data!.Value, protocolo ?? string.Empty, ct), "Envio do recurso registrado.");

    public async Task<ResultadoDaAcao> RegistrarRespostaAsync(Guid guiaId, DateOnly? data, ResultadoDoRecurso? resultado, decimal? valor, CancellationToken ct = default) =>
        Traducao.Faltando((data is null, "Data", "Informe o dia da resposta do convênio."), (resultado is null, "Resultado", "Escolha a resposta do convênio."))
        ?? DoRecurso(await servico.RegistrarRespostaDoRecursoAsync(guiaId, new RespostaDoRecurso(data!.Value, resultado!.Value, valor), ct), "Resposta do recurso registrada.");

    /// <summary>O nome do campo no motor → o nome do campo na tela. Etapa e situação não são campo: a frase vai no aviso.</summary>
    public static readonly IReadOnlyDictionary<string, string> CamposDoRecurso = new Dictionary<string, string>
    {
        ["justificativa"] = "Justificativa",
        ["data"] = "Data",
        ["protocolo"] = "Protocolo",
        ["resultado"] = "Resultado",
        ["valorRecuperado"] = "Valor",
        ["motivo"] = "Motivo",
    };

    internal static ResultadoDaAcao DoRecurso(CDML.Aplicacao.Financeiro.Resultado r, string feito) =>
        !r.Sucesso && (r.Campo is null || !CamposDoRecurso.ContainsKey(r.Campo))
            ? ResultadoDaAcao.Recusado(r.Mensagem ?? "Nada foi gravado.")
            : Traducao.Acao(r, feito, CamposDoRecurso);
}
