using System.Globalization;
using CDML.Infraestrutura.Persistencia;
using CDML.Web.Situacao;
using FluentAssertions;

namespace CDML.Testes.Situacao;

/// <summary>
/// Metas de serviço: os números moram em <see cref="MetasDeServico"/> e na decisão (docs/decisoes/slo-e-metas-de-desempenho.md).
/// Este teste amarra os dois e os outros lugares que repetem um número (o limiar da consulta lenta, a "lenta" da Situação e a
/// meta da prova de carga): mudou um, o teste pede para mudar o outro no mesmo PR.
/// </summary>
public class MetasDeServicoTests
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static string Raiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "CDML.sln"))) pasta = pasta.Parent;
        return pasta?.FullName ?? throw new InvalidOperationException("CDML.sln não encontrado acima de " + AppContext.BaseDirectory);
    }

    /// <summary>"250 ms", "1 s", "2,5 s": como a decisão escreve.</summary>
    private static string Tempo(double ms) => ms >= 1000 ? (ms / 1000).ToString("0.#", PtBr) + " s" : ms.ToString("0", PtBr) + " ms";

    [Fact]
    public void A_decisao_traz_os_mesmos_numeros_do_codigo()
    {
        var decisao = File.ReadAllText(Path.Combine(Raiz(), "docs", "decisoes", "slo-e-metas-de-desempenho.md"));

        decisao.Should().Contain($"P50 ≤ {Tempo(MetasDeServico.AcaoP50Ms)} · P95 ≤ {Tempo(MetasDeServico.AcaoP95Ms)} · P99 ≤ {Tempo(MetasDeServico.AcaoP99Ms)}");
        decisao.Should().Contain($"P95 < {Tempo(MetasDeServico.TelaProntaP95Ms)} por tela");
        decisao.Should().Contain($"`/saude` **P95 ≤ {Tempo(MetasDeServico.SaudeP95Ms)}**");
        decisao.Should().Contain($"acima de {Tempo(MetasDeServico.ConsultaLentaMs)}");
        decisao.Should().Contain($"≤ {MetasDeServico.ErrosPorMilAcoes.ToString("0", PtBr)} por 1.000 ações");
        decisao.Should().Contain($"{MetasDeServico.DisponibilidadeNoHorario.ToString("0.0", PtBr)}% no mês");
    }

    [Fact]
    public void Os_outros_lugares_que_repetem_um_numero_batem_com_a_meta()
    {
        ConsultaLentaNoBanco.LimiarPadraoMs.Should().Be(MetasDeServico.ConsultaLentaMs, "o padrão do interceptor é a meta");
        SituacaoDoSistema.LentaAPartirDeMs.Should().Be(MetasDeServico.AcaoP95Ms, "a ação 'lenta' da Situação é a que passa do P95 prometido");
        var carga = File.ReadAllText(Path.Combine(Raiz(), ".github", "workflows", "prova-de-carga.yml"));
        carga.Should().Contain($"default: \"{MetasDeServico.TelaProntaP95Ms.ToString("0", CultureInfo.InvariantCulture)}\"", "a meta padrão da prova de carga");
    }
}
