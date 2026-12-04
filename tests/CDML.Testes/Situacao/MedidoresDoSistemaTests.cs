using CDML.Web.Situacao;
using FluentAssertions;

namespace CDML.Testes.Situacao;

/// <summary>
/// v113, medidores do sistema: o molde da tela nunca leva identificador de pessoa, os 95% saem das amostras e o leitor dentro do
/// processo soma o que os medidores do CDML registram (sessões, tempo por tela, erros). Os medidores são do processo inteiro
/// (outros testes também medem): cada prova usa uma tela de nome próprio e compara o antes com o depois.
/// </summary>
public class MedidoresDoSistemaTests
{
    [Theory]
    [InlineData("https://clinica.exemplo/pacientes/3f2b8c1e-7a55-4a0e-9d7c-0b1c2d3e4f50/evolucoes/imprimir?nome=Fulana", "/pacientes/{id}/evolucoes/imprimir")]
    [InlineData("/recepcao/caixa?dia=2026-11-12", "/recepcao/caixa")]
    [InlineData("/portal/entrar/AbC123xyz", "/portal/entrar/{id}")]
    [InlineData("/recepcao/pacientes/12345/termo", "/recepcao/pacientes/{id}/termo")]
    [InlineData("/busca/maria.silva@exemplo.invalid", "/busca/{id}")]
    [InlineData("pacientes/{Id:guid}", "/pacientes/{id}")]
    [InlineData("/o-mes-que-vem", "/o-mes-que-vem")]
    [InlineData("", "/")]
    [InlineData(null, "/")]
    public void A_tela_e_o_molde_do_endereco_sem_identificador_nem_o_que_vem_depois_da_interrogacao(string? endereco, string molde) =>
        Medidores.TelaDe(endereco).Should().Be(molde);

    [Fact]
    public void Trecho_que_nao_e_palavra_fixa_de_rota_nunca_aparece_na_tela()
    {
        // Prova negativa: nome próprio com maiúscula e acento, CPF, e-mail e chave longa viram {id}; só as palavras da rota ficam.
        foreach (var trecho in new[] { "João", "Joao", "MARIA", "123.456.789-09", "a@b.invalid", new string('x', 41), "Maria Fictícia", "abc123" })
        {
            Medidores.TelaDe("/pacientes/" + Uri.EscapeDataString(trecho) + "/ficha").Should().Be("/pacientes/{id}/ficha", $"\"{trecho}\" não é palavra de rota");
        }
    }

    [Fact]
    public void Os_95_por_cento_sao_a_amostra_mais_alta_dentro_dos_95()
    {
        SituacaoDoSistema.Percentil95(Enumerable.Range(1, 100).Select(n => (double)n)).Should().Be(95);
        SituacaoDoSistema.Percentil95([40]).Should().Be(40);
        SituacaoDoSistema.Percentil95([]).Should().Be(0);
    }

    [Fact]
    public void O_leitor_soma_sessoes_tempo_por_tela_e_erros_dentro_do_processo()
    {
        using var situacao = new SituacaoDoSistema(TimeProvider.System);
        var tela = "/tela-do-teste-" + Guid.NewGuid().ToString("N").Replace('0', 'a').Replace('1', 'b').Replace('2', 'c').Replace('3', 'd').Replace('4', 'e')
            .Replace('5', 'f').Replace('6', 'g').Replace('7', 'h').Replace('8', 'i').Replace('9', 'j')[..20];
        var antes = situacao.Retrato();

        Medidores.Sessoes.Add(1);
        Medidores.Sessoes.Add(1);
        foreach (var ms in new double[] { 20, 30, 40, 1500 }) Medidores.TempoDaTela.Record(ms, new KeyValuePair<string, object?>("tela", tela));
        Medidores.Erros.Add(1, new KeyValuePair<string, object?>("tela", tela));
        var depois = situacao.Retrato();
        Medidores.Sessoes.Add(-2);

        (depois.SessoesAbertas - antes.SessoesAbertas).Should().Be(2);
        depois.PicoDeSessoes.Should().BeGreaterThanOrEqualTo(2);
        // O medidor é do processo inteiro: outro teste em paralelo também pode contar erro (junção da v113, caiu com 2). Prova: subiu.
        (depois.Erros - antes.Erros).Should().BeGreaterThanOrEqualTo(1);
        depois.ErrosNaUltimaHora.Should().BeGreaterThanOrEqualTo(1);
        var linha = depois.Telas.Single(t => t.Tela == tela);
        (linha.Vezes, linha.MediaMs, linha.P95Ms, linha.MaiorMs, linha.Lentas).Should().Be((4, 397.5, 1500, 1500, 1));
        depois.TodasAsTelas.Should().NotBeNull();
        antes.Telas.Should().NotContain(t => t.Tela == tela, "prova negativa: antes de medir, a tela não existia no retrato");
        (situacao.Retrato().SessoesAbertas - antes.SessoesAbertas).Should().Be(0, "as sessões fechadas saem da conta");
    }

    [Theory]
    [InlineData("1.0.0+0419f1050fd6dd39657048614ad610eab3bbdf", "1.0.0+0419f10")]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData(null, "desconhecida")]
    public void A_versao_mostra_o_comeco_do_commit(string? inteira, string curta) => SituacaoDoSistema.VersaoCurta(inteira).Should().Be(curta);
}
