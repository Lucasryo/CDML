using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v97 (CI da main b8056163, robôs no relógio, domingo 10h): o "Paciente novo + agendar" pelo endereço não abriu. Prova, com o
/// relógio num domingo (a clínica fechada), que nem a Agenda nem a Recepção do dia mexem no endereço antes da hora: a Agenda abre o
/// guia pelo ?acao= e só depois tira a ação; a Recepção do dia (o calendário e o ?dia= da v96) não navega ao abrir, nem ao abrir e
/// fechar o calendário. Prova negativa: com o relógio de quinta, o mesmo endereço abre o mesmo guia (o domingo não muda nada).
/// </summary>
public class AcaoPeloEnderecoNoDomingoTelaTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";

    /// <summary>Domingo, 15/11/2026, 10h em Brasília: a clínica da prévia não abre aos domingos.</summary>
    private sealed class RelogioNoDomingo : IRelogio
    {
        public DateTimeOffset Agora { get; } = new(2026, 11, 15, 10, 0, 0, TimeSpan.FromHours(-3));
        public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    private List<string> NoDomingo()
    {
        Services.AddSingleton<IRelogio, RelogioNoDomingo>();
        Services.GetRequiredService<IRelogio>().Hoje.DayOfWeek.Should().Be(DayOfWeek.Sunday);
        var navegou = new List<string>();
        Nav.LocationChanged += (_, e) => navegou.Add(e.Location);
        return navegou;
    }

    [Fact]
    public void No_domingo_a_acao_do_endereco_abre_o_guia_e_so_depois_sai_do_endereco()
    {
        var navegou = NoDomingo();
        Nav.NavigateTo("recepcao/agenda?acao=fluxo-agendar");
        navegou.Clear();

        var t = RenderComponent<Agenda>();

        Esperar(t, () => t.FindAll(Fluxo).Count == 1);
        Nav.Uri.Should().NotContain("acao=", "a ação sai do endereço depois que o guia abriu (B28), nunca antes");
        navegou.Should().ContainSingle("uma navegação só: a que tira a ação, com o guia já aberto")
            .Which.Should().NotContain("acao=");
        t.FindAll(Fluxo).Should().ContainSingle("o guia continua aberto depois que a ação sai do endereço");
    }

    [Fact]
    public void Prova_negativa_na_quinta_o_mesmo_endereco_abre_o_mesmo_guia()
    {
        Nav.NavigateTo("recepcao/agenda?acao=fluxo-agendar");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll(Fluxo).Count == 1);
        Nav.Uri.Should().NotContain("acao=");
    }

    [Fact]
    public void No_domingo_a_recepcao_do_dia_nao_mexe_no_endereco_ao_abrir_nem_com_o_calendario()
    {
        var navegou = NoDomingo();
        Nav.NavigateTo("recepcao");
        navegou.Clear();

        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-fila-lida]").Count == 1);
        navegou.Should().BeEmpty("hoje não leva ?dia= e abrir a tela não navega (lição 30: nada de NavigateTo ao abrir)");

        NaFila(t, () => t.Find("[data-acao=escolher-dia]").Click());
        Esperar(t, () => t.FindAll("[data-calendario-de=rd-dia]").Count == 1);
        NaFila(t, () => t.Find("[data-calendario-de=rd-dia]").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" }));
        Esperar(t, () => t.FindAll("[data-calendario-de=rd-dia]").Count == 0);
        navegou.Should().BeEmpty("abrir e fechar o calendário sem escolher dia não mexe no endereço");
        Nav.Uri.Should().NotContain("dia=");
    }
}
