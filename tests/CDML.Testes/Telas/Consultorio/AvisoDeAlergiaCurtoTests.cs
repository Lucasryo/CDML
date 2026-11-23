using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Clinico;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// O aviso de alergia curto (QA do Design, 23/11/2026): a substância e o item afetado, sem repetir a posologia, o MESMO texto
/// na prévia do kit e na emissão da receita.
/// </summary>
public class AvisoDeAlergiaCurtoTests : ContextoDasTelas
{
    public AvisoDeAlergiaCurtoTests() => VerComoProfissional();

    private static AlertaDeAlergia Alerta(int indice, string item, string alergia, GravidadeDaAlergia? g = GravidadeDaAlergia.Grave) =>
        new(indice, item, Guid.NewGuid(), alergia, g);

    [Fact]
    public void A_frase_diz_a_substancia_e_o_item_sem_a_posologia()
    {
        RotulosDoClinico.ItemSemPosologia("Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias").Should().Be("Dipirona 500 mg");
        RotulosDoClinico.ItemSemPosologia("Amoxicilina 500 mg - 1 cápsula de 8/8 h").Should().Be("Amoxicilina 500 mg");
        RotulosDoClinico.ItemSemPosologia("Losartana 50 mg").Should().Be("Losartana 50 mg");
        RotulosDoClinico.FraseDoAlerta([Alerta(0, "Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias", "Dipirona")])
            .Should().Be("Alergia registrada: Dipirona · grave. Confira o item Dipirona 500 mg.");
        RotulosDoClinico.FraseDoAlerta([Alerta(0, "Dipirona 500 mg — 1 de 6/6 h", "Dipirona"), Alerta(1, "Novalgina gotas — 30 gotas", "Dipirona")])
            .Should().Be("Alergia registrada: Dipirona · grave. Confira os itens Dipirona 500 mg, Novalgina gotas.");
        RotulosDoClinico.FraseDoAlerta([]).Should().BeEmpty();
    }

    [Fact]
    public void Na_emissao_o_alerta_e_curto_e_mantem_as_duas_portas()
    {
        var t = RenderComponent<AlertaDeAlergiaNaReceita>(p => p.Add(x => x.Alertas, [Alerta(0, "Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias", "Dipirona")]));
        var texto = t.Find("[data-alerta-alergia]").TextContent;
        texto.Should().Contain("Alergia registrada: Dipirona · grave. Confira o item Dipirona 500 mg.");
        texto.Should().NotContain("6/6 h", "sem repetir a posologia");
        t.FindAll("[data-acao=emitir-mesmo-assim], [data-acao=revisar-receita]").Should().HaveCount(2);
    }

    [Fact]
    public async Task Na_previa_do_kit_o_alerta_e_o_mesmo_texto_curto()
    {
        var fila = await Services.GetRequiredService<IConsultorioNaTela>().FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Services.GetRequiredService<IConsultorioNaTela>().IniciarAsync(linha.AgendamentoId);
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, r.Id!.Value));
        Esperar(t, () => t.FindAll("[data-acao=aplicar-kit]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=aplicar-kit]").Click());
        Esperar(t, () => t.FindAll("[data-lista-de-kits] [data-kit]").Count >= 1);
        NaFila(t, () => t.FindAll("[data-lista-de-kits] [data-kit]").First(b => b.TextContent.Contains("IVAS", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-alerta-do-kit]").Count == 1);
        var aviso = t.Find("[data-alerta-do-kit]").TextContent.Trim();
        aviso.Should().StartWith("Alergia registrada: Dipirona").And.EndWith("Confira o item Dipirona 500 mg.");
        aviso.Should().NotContain("6/6 h");
    }
}
