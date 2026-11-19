using Bunit;
using CDML.Aplicacao.Recepcao.Relacionamento;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Recepção v8 · relacionamento: aniversariantes do dia e da semana (com o "Parabenizar" que só abre o WhatsApp) e o
/// comprovante de agendamento (impressão e "Compartilhar"). Sobre a prévia: o motor de verdade com dados fictícios, hoje é
/// quinta, 12/11/2026. As regras puras (semana, 29 de fevereiro, textos) são conferidas direto em ConsultasDoRelacionamento.
/// </summary>
public class RelacionamentoTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [Theory]
    [InlineData(1980, 11, 12, 2026, 11, 12)]
    [InlineData(1980, 11, 11, 2027, 11, 11)]
    [InlineData(1980, 1, 3, 2027, 1, 3)]
    public void O_proximo_aniversario_conta_hoje_e_o_que_ja_passou_vai_para_o_ano_que_vem(int a, int m, int d, int ea, int em, int ed) =>
        ConsultasDoRelacionamento.ProximoAniversario(new DateOnly(a, m, d), Hoje).Should().Be(new DateOnly(ea, em, ed));

    [Fact]
    public void Quem_nasceu_em_29_de_fevereiro_faz_aniversario_em_28_nos_anos_que_nao_sao_bissextos()
    {
        ConsultasDoRelacionamento.ProximoAniversario(new DateOnly(1996, 2, 29), new DateOnly(2027, 2, 1)).Should().Be(new DateOnly(2027, 2, 28));
        ConsultasDoRelacionamento.ProximoAniversario(new DateOnly(1996, 2, 29), new DateOnly(2028, 2, 1)).Should().Be(new DateOnly(2028, 2, 29));
    }

    [Fact]
    public void Os_textos_do_parabens_e_do_comprovante_dizem_so_o_necessario()
    {
        ConsultasDoRelacionamento.TextoDoParabens("Glória Antunes Prado", "Clínica Exemplo")
            .Should().StartWith("Olá, Glória!").And.Contain("Clínica Exemplo").And.NotContain("Antunes");
        var texto = ConsultasDoRelacionamento.TextoDoComprovante("Ana Paula Ferreira", new DateOnly(2026, 11, 24), new TimeOnly(14, 30), "Dra. Lívia Moraes", "Clínica geral",
            "Clínica Exemplo", "Rua das Palmeiras, 100 · Centro");
        texto.Should().Contain("terça-feira, 24/11/2026 às 14:30").And.Contain("Dra. Lívia Moraes · Clínica geral").And.Contain("Rua das Palmeiras, 100");
        texto.Should().NotContain("R$").And.NotContain("convênio", "o comprovante não leva valor nem convênio");
    }

    [Fact]
    public async Task Aniversariantes_de_hoje_tem_o_link_do_whatsapp_e_os_da_semana_so_o_dia()
    {
        var lista = await Services.GetRequiredService<IRelacionamentoNaTela>().AniversariantesAsync();

        lista.DeHoje.Select(a => a.Nome).Should().Contain(["Glória Antunes Prado", "Murilo Teixeira Campos"]);
        var gloria = lista.DeHoje.Single(a => a.Nome == "Glória Antunes Prado");
        gloria.Anos.Should().Be(64);
        gloria.LinkParaParabenizar.Should().StartWith("https://wa.me/55").And.Contain("text=Ol%C3%A1%2C%20Gl%C3%B3ria");
        lista.DeHoje.Single(a => a.Nome == "Murilo Teixeira Campos").LinkParaParabenizar.Should().BeNull("sem celular não há link: a tela diz \"sem celular\"");
        lista.DaSemana.Select(a => a.Nome).Should().Contain(["Sônia Ribas Falcão", "Valter Quintela Souto", "Yara Mendonça Leite"]);
        lista.DaSemana.Should().OnlyContain(a => a.LinkParaParabenizar == null && a.Dia > Hoje && a.Dia <= Hoje.AddDays(ConsultasDoRelacionamento.DiasDaSemana));
        lista.DaSemana.Select(a => a.Dia).Should().BeInAscendingOrder();
    }

    [Fact]
    public void O_pop_out_dos_aniversariantes_mostra_o_parabenizar_que_abre_noutra_aba_e_nada_envia()
    {
        var t = RenderComponent<AniversariantesDoDia>();
        Esperar(t, () => t.Find("[data-acao=aniversariantes]").TextContent.Contains("Aniversariantes 2", StringComparison.Ordinal));
        NaFila(t, () => t.Find("[data-acao=aniversariantes]").Click());
        Esperar(t, () => t.FindAll("[data-aniversariante]").Count >= 2);

        var parabenizar = t.Find("[data-aniversariantes] a[data-acao=parabenizar]");
        parabenizar.GetAttribute("href").Should().StartWith("https://wa.me/");
        parabenizar.GetAttribute("target").Should().Be("_blank");
        parabenizar.GetAttribute("rel").Should().Contain("noopener");
        t.FindAll("[data-sem-celular]").Should().ContainSingle();
        t.FindAll("[data-aniversariante-semana]").Should().HaveCountGreaterOrEqualTo(3);
        t.Markup.Should().NotContain("R$");
    }

    [Fact]
    public async Task Comprovante_de_horario_marcado_tem_dia_hora_profissional_e_endereco_e_o_de_falta_e_recusado()
    {
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Hoje);
        var marcado = fila.Itens.First(a => a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado);
        var faltou = fila.Itens.First(a => a.Situacao == SituacaoDoAgendamento.Faltou);
        var servico = Services.GetRequiredService<IRelacionamentoNaTela>();

        var r = await servico.ComprovanteAsync(marcado.AgendamentoId);
        r.Resultado.Ok.Should().BeTrue();
        r.Comprovante!.Endereco.Should().Be("Rua das Acácias, 120 · Centro (fictício)", "o endereço vem da configuração da clínica (fictícia na prévia)");
        r.Comprovante.LinkParaCompartilhar.Should().StartWith("https://wa.me/");
        r.Comprovante.Texto.Should().Contain(r.Comprovante.Profissional);

        var recusa = await servico.ComprovanteAsync(faltou.AgendamentoId);
        recusa.Resultado.Ok.Should().BeFalse();
        recusa.Resultado.Mensagem.Should().Contain("faltou").And.Contain("Marque um horário novo");

        var tela = RenderComponent<ComprovanteDoAgendamento>(p => p.Add(x => x.Id, marcado.AgendamentoId));
        Esperar(tela, () => tela.FindAll("[data-comprovante]").Count == 1);
        tela.Find("[data-acao=compartilhar]").GetAttribute("target").Should().Be("_blank");
        tela.FindAll("[data-acao=imprimir]").Should().ContainSingle();
        tela.Find("[data-dia-do-comprovante]").TextContent.Should().MatchRegex(@"^[a-zçá]+(-feira)?, \d{2}/\d{2}/\d{4}$", "dia da semana por extenso e a data, sem repetir");
        tela.Find("[data-comprovante]").TextContent.Should().Contain(marcado.Paciente).And.NotContain("R$");
    }
}
