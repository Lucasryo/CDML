using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Configuracao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v92 (dono): o convênio que não é operadora ANS (cartão ou assistência) e a planilha mandada na aba errada do Importar. Sobre a
/// prévia (quinta, 12/11/2026, 10h), com o "Cartão Fictício Mais" (sem ANS, consulta a R$ 173,00 na tabela dele). Dados fictícios.
/// </summary>
public class ConvenioSemAnsTelaTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";
    private const string Cartao = "Cartão Fictício Mais";

    [Fact]
    public void Novo_convenio_nao_operadora_ANS_entra_sem_registro_e_a_lista_diz_que_cobra_como_particular()
    {
        var t = RenderComponent<Convenios>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-acao=novo-convenio]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=novo-convenio]").Click());
        Esperar(t, () => t.FindAll("[data-acao=criar-convenio]").Count == 1);
        if (t.FindAll("#nc-cadastro").Count == 1) NaFila(t, () => t.Find("#nc-cadastro").Change("novo"));
        Esperar(t, () => t.FindAll("#nc-nome").Count == 1);
        NaFila(t, () => t.Find("#nc-nome").Input("Assistência Fictícia Rio"));

        // Operadora (o padrão) sem ANS: a frase aponta a saída do cartão ou da assistência.
        t.Find("#nc-tipo-operadora").GetAttribute("aria-checked").Should().Be("true");
        NaFila(t, () => t.Find("[data-acao=criar-convenio]").Click());
        Esperar(t, () => t.Markup.Contains("Se não for operadora ANS", StringComparison.Ordinal));

        // "Não é operadora ANS": somem o registro, a versão TISS e os prazos; fica a categoria. Cria sem registro.
        NaFila(t, () => t.Find("#nc-tipo-sem-ans").Click());
        Esperar(t, () => t.FindAll("#nc-ans").Count == 0);
        t.FindAll("#nc-tiss, #nc-envio, #nc-recurso").Should().BeEmpty();
        t.Find("#nc-tipo").ParentElement!.TextContent.Should().Contain("cobrado como particular, pelo preço da tabela deste convênio");
        NaFila(t, () => t.Find("[data-acao=criar-convenio]").Click());
        Esperar(t, () => t.FindAll("[data-acao=criar-convenio]").Count == 0);
        Esperar(t, () => t.FindAll("tbody tr").Any(l => l.TextContent.Contains("Assistência Fictícia Rio", StringComparison.Ordinal)));
        var linha = t.FindAll("tbody tr").Single(l => l.TextContent.Contains("Assistência Fictícia Rio", StringComparison.Ordinal));
        linha.TextContent.Should().Contain("Sem ANS · cobra como particular").And.Contain("Sem guia TISS").And.NotContain("ANS 0");
    }

    [Fact]
    public async Task No_Agendar_o_cartao_sem_ANS_tem_o_preco_dele_e_o_pagamento_do_particular()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(".pagina__cab [data-acao=agendar]").Count == 1);
        NaFila(t, () => t.Find(".pagina__cab [data-acao=agendar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='1'] #ep-busca").Count == 1);
        NaFila(t, () => t.Find("#ep-busca").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").HasAttribute("disabled"));
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());

        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-com").Count == 1);
        EscolherNoChip(t, "fa-com", "Dra. Lívia Moraes");
        Esperar(t, () => t.FindAll($"{Fluxo} [data-proximo-livre]").Count == 1);
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-usar-horario]").Click());
        Esperar(t, () => t.FindAll("#fa-convenio").Count == 1);

        // O campo diz que o cartão é particular pela tabela dele.
        NaFila(t, () => t.Find("#fa-convenio").Click());
        Esperar(t, () => t.FindAll("[id^=fa-convenio-op-]").Count > 1);
        var opcao = t.FindAll("[id^=fa-convenio-op-]").Single(o => o.TextContent.Contains(Cartao, StringComparison.Ordinal));
        opcao.TextContent.Should().Contain("Particular pela tabela dele");
        NaFila(t, () => opcao.Click());
        Esperar(t, () => t.FindAll($"{Fluxo} [data-valor-do-fluxo]").Count == 1);
        var resumo = t.Find($"{Fluxo} [data-resumo-do-fluxo]");
        resumo.TextContent.Should().Contain($"Valor ({Cartao})").And.Contain("173,00");
        t.FindAll($"{Fluxo} [data-valor-do-convenio]").Should().BeEmpty("não é convênio com guia");

        Esperar(t, () => !t.Find($"{Fluxo} [data-acao=fluxo-principal]").HasAttribute("disabled"));
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='3'] [data-confirmacao]").Count == 1);
        t.FindAll("#fa-pagamento [data-valor=pago], #fa-pagamento [data-valor=areceber]").Should().HaveCount(2, "o pagamento segue o fluxo do particular");
        t.Find(Fluxo).TextContent.Should().NotContain("a guia vai para o faturamento");
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").TextContent.Should().Contain("Agendar e receber").And.Contain("173,00");

        NaFila(t, () => t.Find("#fa-pagamento [data-valor=areceber]").Click());
        Esperar(t, () => t.FindAll("[data-a-receber-no-dia]").Count == 1);
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-concluido=true]").Count == 1);
        t.Find(Fluxo).TextContent.Should().Contain("A receber no dia");
    }

    [Theory]
    [InlineData("pacientes", "tabela;tipo;especialidade;descrição;valor\nParticular;consulta;Clínica geral;Consulta fictícia;119,00\n", "precos", "Esta é uma tabela de preços.", "Abrir em Tabelas de preço")]
    [InlineData("precos", "nome;nascimento;telefone\nPaciente Fictícia Aba;01/02/1990;(00) 90000-1111\n", "pacientes", "Esta é uma lista de pacientes.", "Abrir em Pacientes")]
    public void Planilha_na_aba_errada_diz_o_que_e_e_abre_na_aba_certa(string aba, string csv, string certa, string frase, string botao)
    {
        var t = RenderComponent<ImportarPlanilhas>();
        Esperar(t, () => t.FindAll("[data-importacao]").Count == 1);
        if (aba == "precos")
        {
            NaFila(t, () => t.FindAll("[role=tab]").Single(a => a.TextContent.Contains("Tabelas de preço", StringComparison.Ordinal)).Click());
            Esperar(t, () => t.FindAll("[data-importacao=precos]").Count == 1);
        }

        NaFila(t, () => t.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText(csv, "planilha-ficticia.csv")));
        Esperar(t, () => t.FindAll("[data-outra-aba]").Count == 1);
        t.Find("[data-outra-aba]").GetAttribute("data-outra-aba").Should().Be(certa);
        t.Find("[data-outra-aba]").TextContent.Should().Contain(frase);
        t.Markup.Should().NotContain("na primeira linha", "a frase da coluna que falta não aparece: a planilha é da outra aba");
        t.FindAll("[data-falha]").Should().BeEmpty();

        var abrir = t.Find("[data-acao=abrir-na-outra-aba]");
        abrir.TextContent.Trim().Should().Be(botao);
        NaFila(t, () => abrir.Click());
        Esperar(t, () => t.FindAll($"[data-importacao={certa}] [data-contagem-da-previa]").Count == 1);
        t.FindAll("[data-outra-aba]").Should().BeEmpty();
        t.Find("[data-prontas]").TextContent.Trim().Should().Be("1", "o mesmo arquivo, sem escolher de novo");
    }
}
