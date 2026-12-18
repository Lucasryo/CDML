using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

/// <summary>
/// O CampoData com calendário (v89, dono 28/11/2026): abre ao tocar, digitar continua, e com a situação do dia (a agenda de um
/// profissional) os dias sem atendimento, feriado e bloqueio ficam riscados e não se escolhem nem digitando; o cheio é marcado e
/// escolhível. Legenda só do que aparece no mês. Datas fictícias de dezembro de 2026.
/// </summary>
public class CampoDataComCalendarioTests : ContextoDasTelas
{
    private static readonly DateOnly Dia1 = new(2026, 12, 1);

    private static SituacaoDoDia? Agenda(DateOnly d) => d.Day switch
    {
        _ when d.DayOfWeek == DayOfWeek.Sunday => SituacaoDoDia.SemAtendimento,
        25 => SituacaoDoDia.Feriado,
        10 => SituacaoDoDia.Bloqueado,
        3 => SituacaoDoDia.Cheio,
        _ => SituacaoDoDia.Livre,
    };

    private IRenderedComponent<CampoData> Campo(List<DateOnly?> escolhas, List<DateOnly> meses, Func<DateOnly, SituacaoDoDia?>? situacao = null)
    {
        IRenderedComponent<CampoData>? c = null;
        c = RenderComponent<CampoData>(p => p.Add(x => x.Rotulo, "Dia").Add(x => x.Id, "dia").Add(x => x.Valor, Dia1)
            .Add(x => x.SituacaoDoDia, situacao).Add(x => x.OnMesVisivel, m => meses.Add(m))
            .Add(x => x.ValorChanged, v => { escolhas.Add(v); c!.SetParametersAndRender(q => q.Add(x => x.Valor, v)); }));
        return c;
    }

    [Fact]
    public void Tocar_abre_o_calendario_no_mes_do_valor_e_escolher_fecha_e_preenche()
    {
        var escolhas = new List<DateOnly?>();
        var meses = new List<DateOnly>();
        var t = Campo(escolhas, meses);
        t.FindAll("#dia-calendario").Should().BeEmpty();
        t.Find("#dia").Click();
        t.FindAll("#dia-calendario").Should().ContainSingle();
        meses.Should().Equal(Dia1);
        t.Find("#dia").GetAttribute("aria-expanded").Should().Be("true");
        t.FindAll("[data-legenda-do-calendario]").Should().BeEmpty("sem situação do dia, nada de legenda (financeiro, relatórios)");

        t.Find("[data-dia='2026-12-15']").Click();
        escolhas.Should().Equal(new DateOnly(2026, 12, 15));
        t.FindAll("#dia-calendario").Should().BeEmpty("escolher fecha");
        t.Find("#dia").GetAttribute("value").Should().Be("15/12/2026");
    }

    [Fact]
    public void Dias_fechados_ficam_riscados_e_desabilitados_o_cheio_marcado_e_a_legenda_so_do_que_aparece()
    {
        var escolhas = new List<DateOnly?>();
        var t = Campo(escolhas, [], Agenda);
        t.Find("[data-acao=abrir-calendario]").Click();

        t.Find("[data-dia='2026-12-06']").Travado().Should().BeTrue("domingo sem atendimento");
        t.Find("[data-dia='2026-12-25']").GetAttribute("data-situacao").Should().Be("feriado");
        t.Find("[data-dia='2026-12-10']").ClassList.Should().Contain("calendario__dia--riscado");
        var cheio = t.Find("[data-dia='2026-12-03']");
        cheio.Travado().Should().BeFalse("cheio aceita encaixe");
        cheio.GetAttribute("aria-label").Should().EndWith("cheio, só encaixe", "estado nunca só por cor");
        t.FindAll("[data-legenda-do-calendario] [data-nome-da-chave]").Select(l => l.TextContent).Should().Equal("cheio, só encaixe", "sem atendimento", "feriado", "bloqueado");

        t.Find("[data-dia='2026-12-25']").Click();
        escolhas.Should().BeEmpty("o dia fechado não se escolhe");
    }

    [Fact]
    public void Digitar_continua_e_o_dia_fechado_digitado_vira_erro_que_diz_o_que_fazer()
    {
        var escolhas = new List<DateOnly?>();
        var t = Campo(escolhas, [], Agenda);
        t.Find("#dia").Change("25/12/2026");
        escolhas.Should().Equal((DateOnly?)null);
        t.Find("#dia-erro").TextContent.Should().Contain("Feriado. Escolha outro dia.");

        t.Find("#dia").Change("17/12/2026");
        escolhas.Last().Should().Be(new DateOnly(2026, 12, 17));
        t.FindAll("#dia-erro").Should().BeEmpty();
    }

    [Fact]
    public void Teclado_troca_o_mes_avisa_a_tela_e_Esc_fecha()
    {
        var meses = new List<DateOnly>();
        var t = Campo([], meses);
        t.Find("#dia").Click();
        t.Find("#dia-calendario .calendario__grade").KeyDown(new KeyboardEventArgs { Key = "PageDown" });
        meses.Should().Equal(Dia1, new DateOnly(2027, 1, 1));
        t.Find("#dia-calendario .calendario__grade").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        t.FindAll("#dia-calendario").Should().BeEmpty();
    }

    [Fact]
    public void Antes_do_minimo_o_dia_so_fica_desligado_sem_risco_nem_legenda()
    {
        IRenderedComponent<CampoData>? c = null;
        c = RenderComponent<CampoData>(p => p.Add(x => x.Rotulo, "Dia").Add(x => x.Id, "dia").Add(x => x.Valor, new DateOnly(2026, 12, 15))
            .Add(x => x.Minimo, new DateOnly(2026, 12, 15)).Add(x => x.SituacaoDoDia, d => d < new DateOnly(2026, 12, 15) ? SituacaoDoDia.SemAtendimento : SituacaoDoDia.Livre));
        c.Find("#dia").Click();
        var passado = c.Find("[data-dia='2026-12-10']");
        passado.Travado().Should().BeTrue();
        passado.ClassList.Should().NotContain("calendario__dia--riscado", "o passado não é \"sem atendimento\": só não se escolhe");
        c.FindAll("[data-legenda-do-calendario]").Should().BeEmpty();
    }

    [Fact]
    public void Nascimento_nao_abre_ao_tocar_e_a_data_digitada_fecha_o_calendario()
    {
        // v122 (B8, teste de uso da recepção): o calendário do nascimento abria em dezembro de 2026, cobria o "Cadastrar e usar"
        // e o Esc fechava o pop-out inteiro, com o que já fora digitado.
        var escolhas = new List<DateOnly?>();
        var t = RenderComponent<CampoData>(p => p.Add(x => x.Rotulo, "Nascimento").Add(x => x.Id, "nasc").Add(x => x.AbrirAoTocar, false)
            .Add(x => x.ValorChanged, v => escolhas.Add(v)));
        t.Find("#nasc").Click();
        t.FindAll("#nasc-calendario").Should().BeEmpty("tocar no campo do nascimento só põe o cursor para digitar");

        t.Find("[data-acao=abrir-calendario]").Click();
        t.FindAll("#nasc-calendario").Should().ContainSingle("o ícone continua abrindo");
        t.Find("#nasc").Change("15/03/1990");
        escolhas.Should().Equal(new DateOnly(1990, 3, 15));
        t.FindAll("#nasc-calendario").Should().BeEmpty("a data certa digitada fecha o calendário");
    }
}
