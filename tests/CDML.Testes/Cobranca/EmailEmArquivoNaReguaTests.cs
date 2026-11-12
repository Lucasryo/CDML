using CDML.Aplicacao.Cobranca;
using CDML.Dominio.Cobranca;
using CDML.Infraestrutura.Cobranca;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Cobranca;

/// <summary>
/// Modo Arquivo (homologação, Email__Modo=Arquivo): o adaptador responde "sucesso", mas só grava um .eml.
/// A régua nunca registra "Enviado" por isso: registra "Gravado em arquivo", que não conta como contato.
/// </summary>
public class EmailEmArquivoNaReguaTests
{
    private static async Task<Cenario> EmArquivoAsync(params ParcelaParaCobranca[] parcelas)
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Modo.EntregaDeVerdade = false;
        c.Titulos.Parcelas.AddRange(parcelas);
        await c.LigarReguaAsync();
        return c;
    }

    [Fact]
    public async Task Regua_em_modo_arquivo_nao_produz_enviado()
    {
        var c = await EmArquivoAsync(Parcela(D(11)));

        var resumo = await c.Executor.ExecutarCicloAsync();

        resumo.EmailsEntregues.Should().Be(0);
        resumo.EmailsSoEmArquivo.Should().Be(1);
        var envio = c.Memoria.Envios.Single();
        envio.Situacao.Should().Be(SituacaoDoEnvio.GravadoEmArquivo);
        envio.ConcluidoEm.Should().BeNull("gravar em arquivo não conclui a cobrança");
        envio.Tentativas.Single().Mensagem.Should().Contain("nada foi enviado ao paciente");
        RotulosDaCobranca.Situacao(envio.Situacao).Should().Be("Gravado em arquivo (homologação)");
        c.Memoria.Envios.Should().NotContain(e => e.Situacao == SituacaoDoEnvio.Enviado);
    }

    [Fact]
    public async Task Gravado_em_arquivo_nao_entra_na_eficacia_nem_no_ultimo_contato()
    {
        var parcela = Parcela(D(1), 300m); // 7 dias de atraso em 08/03
        var c = await EmArquivoAsync(parcela, Parcela(D(11), 50m, Bruno, "Bruno Fictício"));
        await c.Executor.ExecutarCicloAsync();
        c.Titulos.Pagar(c.Titulos.Parcelas.Single(p => p.DevedorId == Bruno).ParcelaId, D(9));

        (await c.Consultas.EficaciaAsync(D(1), D(31))).Should().BeEmpty("nada saiu ao paciente; não há etapa a creditar");
        (await c.Consultas.InadimplenciaAsync()).PorDevedor.Should().OnlyContain(d => d.UltimoContato == null);
    }

    [Fact]
    public async Task Reenviar_nao_vale_em_modo_arquivo_e_vale_quando_o_email_entrega_de_verdade()
    {
        var c = await EmArquivoAsync(Parcela(D(11)));
        await c.Executor.ExecutarCicloAsync();
        var envio = c.Memoria.Envios.Single();

        var emArquivo = await c.Acoes.ReenviarNaoConfiguradosAsync();
        emArquivo.Ok.Should().BeFalse();
        emArquivo.Mensagem.Should().Contain("modo arquivo");
        (await c.Acoes.ReenviarEmailAsync(envio.Id)).Mensagem.Should().Contain("modo arquivo");
        (await c.Consultas.EmailsComProblemaAsync()).Should().Match<EmailsComProblema>(e => e.GravadosEmArquivo == 1 && !e.EntregaDeVerdade);

        c.Modo.EntregaDeVerdade = true;
        (await c.Acoes.ReenviarNaoConfiguradosAsync()).Ok.Should().BeTrue();
        await c.Executor.ExecutarCicloAsync();

        envio.Situacao.Should().Be(SituacaoDoEnvio.Enviado);
    }

    [Fact]
    public async Task Configuracao_e_envio_manual_dizem_que_e_homologacao()
    {
        var c = await EmArquivoAsync(Parcela(D(1), 90m));

        (await c.Configuracao.ObterAsync()).Pendencias.Should().Contain(ConfiguracaoDaRegua.PendenciaSoEmArquivo);
        (await c.Configuracao.ObterAsync()).EmailSoEmArquivo.Should().BeTrue();
        (await c.Configuracao.LigarAsync(true)).Mensagem.Should().Contain("homologação").And.Contain("sem sair ao paciente");

        var etapa = c.Memoria.Regua!.Etapas.Single(e => e.DiasEmRelacaoAoVencimento == 12).Id;
        var manual = await c.Acoes.EnviarAgoraAsync(Ana, etapa);
        manual.Mensagem.Should().Be("Gravado em arquivo (homologação): nada foi enviado ao paciente.");
    }

    [Fact]
    public async Task Pagamento_cancela_o_que_so_foi_gravado_em_arquivo()
    {
        var c = await EmArquivoAsync(Parcela(D(11)));
        await c.Executor.ExecutarCicloAsync();
        c.Titulos.Pagar(c.Titulos.Parcelas[0].ParcelaId, D(8));

        await c.Executor.ExecutarCicloAsync();

        c.Memoria.Envios.Single().Situacao.Should().Be(SituacaoDoEnvio.Cancelado);
    }

    [Fact]
    public async Task Tela_mostra_a_pendencia_em_atencao_e_nao_deixa_reenviar_em_lote()
    {
        var c = await EmArquivoAsync(Parcela(D(11)));
        await c.Executor.ExecutarCicloAsync();
        var tela = new ReguaSobreOServico(c.Consultas, c.Configuracao, c.Acoes);

        var pendencia = (await tela.ConfiguracaoAsync()).Pendencias.Single(p => p.Texto.StartsWith("O e-mail está em modo arquivo", StringComparison.Ordinal));
        pendencia.Tom.Should().Be("atencao");
        var emails = await tela.EmailsAsync();
        emails.SoEmArquivo.Should().Be(1);
        emails.PodeReenviar.Should().BeFalse();
        (await tela.HistoricoAsync(Ana))!.Envios.Single().Situacao.Should().Be("Gravado em arquivo (homologação)");
    }

    [Theory]
    [InlineData("Arquivo", false)]
    [InlineData("arquivo", false)]
    [InlineData("Resend", true)]
    [InlineData("Desligado", true)]
    [InlineData(null, true)]
    public void Modo_do_email_vem_da_mesma_chave_das_integracoes(string? modo, bool entregaDeVerdade)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Modo"] = modo }).Build();

        new ModoDoEmailPelaConfiguracao(configuracao).EntregaDeVerdade.Should().Be(entregaDeVerdade);
    }
}
