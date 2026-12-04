using System.Globalization;
using CDML.Aplicacao.Perguntas;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Moldura;

namespace CDML.Web.Ligacoes;

/// <summary>A resposta com o endereço da tela já filtrada (nulo: a resposta pede uma escolha e ainda não leva a lugar nenhum).</summary>
public sealed record RespostaNoComando(RespostaDaPergunta Resposta, string? Href);

/// <summary>v111 "Pergunte ao CDML" no Ctrl K (Moldura/Comando e RespostaDoComando).</summary>
public interface IPerguntasNaTela
{
    /// <summary>Nulo: a frase não é pergunta, o recurso está desligado, ou a pessoa não pode ver o dado ou abrir a tela da resposta.</summary>
    Task<RespostaNoComando?> ResponderAsync(string? frase, CorrecaoDaPergunta? correcao = null, CancellationToken ct = default);

    Task<IReadOnlyList<string>> SugestoesAsync(CancellationToken ct = default);
}

/// <summary>
/// Sobre IServicoDePerguntas: só traduz o destino no endereço da tela e confere as duas portas da moldura (o recurso ligado e a
/// permissão da rota), as mesmas do menu: a resposta nunca leva a uma tela que a pessoa não abre.
/// </summary>
public sealed class PerguntasSobreOMotor(IServicoDePerguntas servico, IUsuarioAtual usuario, IServicoDeRecursos recursos) : IPerguntasNaTela
{
    public async Task<RespostaNoComando?> ResponderAsync(string? frase, CorrecaoDaPergunta? correcao = null, CancellationToken ct = default)
    {
        if (!await recursos.EstaLigadoAsync(RecursosDoDesign.PergunteAoCdml, ct)) return null;
        if (await servico.ResponderAsync(frase, correcao, ct) is not { } r) return null;
        if (r.Destino is not { } destino) return new RespostaNoComando(r, null);
        var href = Href(destino);
        return PermissaoDasTelas.PodeAbrir(usuario, href) && RotasDosRecursos.Abre(href, await recursos.DesligadosAsync(ct)) ? new RespostaNoComando(r, href) : null;
    }

    public async Task<IReadOnlyList<string>> SugestoesAsync(CancellationToken ct = default) =>
        await recursos.EstaLigadoAsync(RecursosDoDesign.PergunteAoCdml, ct) ? await servico.SugestoesAsync(ct) : [];

    public static string Href(DestinoDaResposta d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var dia = d.Dia?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return d.Tela switch
        {
            TelaDaResposta.EntradasESaidas => Com("recepcao/caixa", ("dia", dia)),
            TelaDaResposta.ContasAReceber => "receber",
            TelaDaResposta.RecepcaoDoDia => Com("recepcao", ("dia", dia)),
            TelaDaResposta.Agenda => Com("recepcao/agenda", ("dia", dia), ("profissional", d.ProfissionalId?.ToString())),
            TelaDaResposta.Agendar => Com("recepcao/agenda", ("acao", "agendar"), ("paciente", d.PacienteId?.ToString()), ("profissional", d.ProfissionalId?.ToString()), ("dia", dia)),
            TelaDaResposta.Ficha => Com("recepcao/pacientes", ("paciente", d.PacienteId?.ToString())),
            TelaDaResposta.Documentos => Com("consultorio/documentos", ("paciente", d.PacienteId?.ToString())),
            _ => "configuracao/recursos",
        };
    }

    private static string Com(string rota, params (string Nome, string? Valor)[] partes)
    {
        var consulta = string.Join('&', partes.Where(p => p.Valor is not null).Select(p => $"{p.Nome}={p.Valor}"));
        return consulta.Length == 0 ? rota : $"{rota}?{consulta}";
    }
}
