using Bunit;
using Bunit.TestDoubles;
using CDML.Aplicacao.Faturamento;
using CDML.Web.Previa;
using CDML.Web.Telas.Faturamento;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A conferência estruturada do motor na tela (código e ação, não a frase) e os avisos que não bloqueiam. Prévia, hoje 12/11/2026:
/// a 160 tem 40316491 sem preço na Operadora Exemplo; a 161 é a consulta de hoje da Sônia Freitas Leal (Convênio Fictício C).
/// </summary>
public class GuiasConferenciaTests : ContextoDasTelas
{
    private IRenderedComponent<Guias> Abrir()
    {
        var t = RenderComponent<Guias>();
        Esperar(t, () => t.FindAll("li[data-guia]").Count > 0 && t.FindAll("[data-com-pendencia]").Count == 1);
        return t;
    }

    /// <summary>A linha da guia, em qualquer página da lista (10 por página): a lista fica na página dela.</summary>
    private static AngleSharp.Dom.IElement LinhaDa(IRenderedFragment t, long numero) =>
        NaLista(t, "li[data-guia]", l => l.GetAttribute("data-guia-numero") == numero.ToString(System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(AcoesDePendencia.CompletarCarteirinha, CodigosDePendencia.CarteirinhaVencida, PortaDaPendencia.Carteirinha, "Atualizar")]
    [InlineData(AcoesDePendencia.CompletarCarteirinha, CodigosDePendencia.CarteirinhaAusente, PortaDaPendencia.Carteirinha, "Informar")]
    [InlineData(AcoesDePendencia.InformarAutorizacao, CodigosDePendencia.AutorizacaoAusente, PortaDaPendencia.Autorizacao, "Informar senha e data")]
    [InlineData(AcoesDePendencia.InformarAutorizacao, CodigosDePendencia.DataDaAutorizacaoAusente, PortaDaPendencia.Autorizacao, "Informar data")]
    [InlineData(AcoesDePendencia.InformarAutorizacao, CodigosDePendencia.AutorizacaoVencida, PortaDaPendencia.Autorizacao, "Atualizar senha")]
    [InlineData(AcoesDePendencia.IncluirPreco, CodigosDePendencia.ItemSemPreco, PortaDaPendencia.IncluirPreco, "Incluir preço")]
    [InlineData(AcoesDePendencia.EscolherTipoDeConsulta, CodigosDePendencia.TipoDeConsultaAusente, PortaDaPendencia.TipoDaConsulta, null)]
    [InlineData(AcoesDePendencia.EscolherTipoDeAtendimento, CodigosDePendencia.TipoDeAtendimentoAusente, PortaDaPendencia.TipoDeAtendimento, "Escolher")]
    [InlineData(AcoesDePendencia.CompletarProfissional, CodigosDePendencia.CboInvalido, PortaDaPendencia.Profissional, "Completar profissional")]
    [InlineData(AcoesDePendencia.RevisarItens, CodigosDePendencia.ConsultaComMaisDeUmItem, PortaDaPendencia.MudarParaSpSadt, "Mudar para SP/SADT")]
    [InlineData(AcoesDePendencia.RevisarItens, CodigosDePendencia.ValorAcimaDoLimite, PortaDaPendencia.Nenhuma, null)]
    [InlineData(AcoesDePendencia.CorrigirData, CodigosDePendencia.AtendimentoFuturo, PortaDaPendencia.CorrigirData, "Corrigir data")]
    [InlineData(AcoesDePendencia.ReativarConvenio, CodigosDePendencia.ConvenioPausado, PortaDaPendencia.ReativarConvenio, "Reativar o convênio")]
    [InlineData(AcoesDePendencia.TrocarConvenio, CodigosDePendencia.ConvenioEncerrado, PortaDaPendencia.TrocarConvenio, "Trocar convênio")]
    public void A_porta_vem_da_acao_e_do_codigo_do_motor_nunca_da_frase(string acao, string codigo, PortaDaPendencia porta, string? rotulo)
    {
        var p = PortasDaConferencia.Porta(new PendenciaDaGuia(codigo, "qualquer frase, que a tela não lê", "campo", acao));
        p.Porta.Should().Be(porta);
        p.Rotulo.Should().Be(rotulo);
    }

    [Fact]
    public void Item_sem_preco_leva_a_tabela_do_convenio_com_o_procedimento()
    {
        var b = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var operadora = b.Convenios.Single(c => c.Nome == "Operadora Exemplo").Convenio.Id;
        var t = Abrir();
        // Achar e clicar num passo só, na fila do renderizador (como GuiasTelaTests.NaLinha): a tela redesenha entre o
        // Find e o Click, e na suíte inteira o clique caía num manipulador já trocado.
        LinhaDa(t, 160);
        NaFila(t, () => t.Find("li[data-guia][data-guia-numero='160'] .titulo__nome").Click());
        Esperar(t, () => t.FindAll("[data-detalhe] [data-acao-trilha=resolver]").Count == 1);
        NaFila(t, () => t.Find("[data-detalhe] [data-acao-trilha=resolver]").Click());
        Esperar(t, () => t.FindAll("[data-porta=IncluirPreco]").Count == 1);

        t.Find("#ng-item-0").TextContent.Should().Contain("40316491 · sem preço", "o código da guia aparece mesmo fora da tabela vigente");
        var link = t.Find("[data-porta=IncluirPreco]");
        link.TextContent.Should().Be("Incluir preço de 40316491");
        link.GetAttribute("href").Should().Be($"configuracao/convenios?convenio={operadora}&aba=tabela&procedimento=40316491");
    }

    [Fact]
    public void Possivel_repeticao_avisa_sem_bloquear_na_nova_guia_e_leva_a_outra_guia_com_o_aviso_na_trilha()
    {
        var b = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        var outra = b.Guias.Single(g => g.Numero == 161);
        var t = Abrir();
        t.Find("[data-acao=nova]").Click();
        Esperar(t, () => t.FindAll("#ng-paciente").Count == 1);
        EscolherNoChip(t, "ng-paciente", "Sônia Freitas Leal");
        Esperar(t, () => t.FindAll("[data-nova-guia] [data-aviso=possivel-repeticao]").Count == 1);

        var aviso = t.Find("[data-nova-guia] [data-aviso=possivel-repeticao]");
        aviso.TextContent.Should().Contain("Possível guia repetida: a guia 161 tem o mesmo paciente, convênio, procedimento e data");
        aviso.ClassList.Should().Contain("aviso--atencao");
        t.Find("[data-conferencia] [data-acao=primeira-consulta]").TextContent.Should().Be("Primeira consulta", "a pendência continua sendo só o tipo da consulta");

        t.Find("[data-ver-guia]").Click();
        Esperar(t, () => t.FindAll("[data-nova-guia]").Count == 0 && t.FindAll("[data-trilha-guia]").Count == 1);
        t.Find("li[data-aberta]").GetAttribute("data-guia").Should().Be(outra.Id.ToString());
        t.Find("[data-detalhe] [data-aviso=possivel-repeticao]").TextContent.Should().Contain("a guia 164", "a 161 também é avisada da nova");
    }

    [Fact]
    public void Preco_alterado_aparece_como_aviso_sem_link()
    {
        var c = RenderComponent<AvisosDaGuia>(p => p.Add(x => x.Avisos, [new AvisoDaGuia(CodigosDeAviso.PrecoAlterado,
            "o preço de 10101012 mudou na tabela de R$ 112,75 para R$ 120,00: confira o valor e marque como pronta de novo")]));
        c.Find("[data-aviso=preco-alterado] .aviso__texto").TextContent.Trim().Should().StartWith("O preço de 10101012 mudou");
        c.FindAll("[data-ver-guia]").Should().BeEmpty();
    }

    [Fact]
    public void Avisos_iguais_viram_um_com_e_mais_N()
    {
        var c = RenderComponent<AvisosDaGuia>(p => p.Add(x => x.Avisos,
        [
            new AvisoDaGuia(CodigosDeAviso.PossivelRepeticao, "possível guia repetida: a guia 31 tem o mesmo paciente, convênio, procedimento e data", Guid.NewGuid()),
            new AvisoDaGuia(CodigosDeAviso.PossivelRepeticao, "possível guia repetida: a guia 32 tem o mesmo paciente, convênio, procedimento e data", Guid.NewGuid()),
            new AvisoDaGuia(CodigosDeAviso.PossivelRepeticao, "possível guia repetida: a guia 33 tem o mesmo paciente, convênio, procedimento e data", Guid.NewGuid()),
        ]));
        c.FindAll("[data-aviso]").Should().ContainSingle();
        c.Find("[data-avisos-mais]").TextContent.Should().Be(" · e mais 2 guias iguais");
    }

    [Fact]
    public void Nova_guia_sem_cadastro_deixa_convenio_carteirinha_e_profissional_vazios_e_marcados()
    {
        var b = Services.GetRequiredService<BancoDasGuiasDaPrevia>();
        b.Pacientes.Add(new BancoDasGuiasDaPrevia.PacienteDaPrevia(Guid.NewGuid(), "Paciente Fictício Sem Cadastro"));
        var t = Abrir();
        t.Find("[data-acao=nova]").Click();
        Esperar(t, () => t.FindAll("#ng-paciente").Count == 1);
        EscolherNoChip(t, "ng-paciente", "Paciente Fictício Sem Cadastro");
        Esperar(t, () => t.Find("[data-carteirinha]").TextContent.Contains("Escolha o convênio", StringComparison.Ordinal));
        t.Find("#ng-convenio").ClassList.Should().Contain("escolha--vazia", "o que o sistema não sabe fica em branco e marcado");
        t.Find("#ng-profissional").ClassList.Should().Contain("escolha--vazia");
        t.FindAll("[data-do-cadastro]").Should().BeEmpty();
        t.FindAll("[data-numero]").Should().BeEmpty("sem convênio não há rascunho: nada é gravado por palpite");
    }
}
