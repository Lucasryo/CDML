using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// B44 (Bot Gerente, produção de teste, 19/11): salvar duas grades seguidas e abrir a terceira derrubava a Agenda. Aqui, sobre a
/// prévia (o motor de verdade): as três aberturas e os dois salvamentos seguidos, sem cair e sem leitura em paralelo.
/// </summary>
public class GradesSeguidasTests : ContextoDasTelas
{
    [Fact]
    public async Task B44_salva_duas_grades_seguidas_e_abre_a_terceira_sem_cair()
    {
        var profissionais = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Take(3).ToList();
        profissionais.Should().HaveCountGreaterThanOrEqualTo(2, "a prévia tem mais de um profissional");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-menu-da-linha=configurar]").Count == 1);

        void AbrirPeloMenu()
        {
            NaFila(t, () => t.Find("[data-menu-da-linha=configurar]").Click());
            Esperar(t, () => t.FindAll("[data-item-do-menu=grade]").Count == 1);
            NaFila(t, () => t.Find("[data-item-do-menu=grade]").Click());
            Esperar(t, () => t.FindAll("[data-flutuante=grade] #gr-profissional").Count == 1);
        }

        foreach (var p in profissionais.Take(2))
        {
            AbrirPeloMenu();
            NaFila(t, () => t.FindComponents<CDML.Web.Design.CampoEscolha>().First(c => c.Instance.Id == "gr-profissional").Instance.ValorChanged.InvokeAsync(p.ProfissionalId.ToString()));
            Esperar(t, () => t.FindAll("#gr-duracao").Count == 1);
            NaFila(t, () => t.Find("[data-acao=salvar-grade]").Click());
            Esperar(t, () => t.FindAll("[data-flutuante=grade]").Count == 0);
        }

        AbrirPeloMenu();
        t.Markup.Should().NotContain("Algo falhou");
    }
}
