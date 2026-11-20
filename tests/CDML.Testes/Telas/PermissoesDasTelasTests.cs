using System.Reflection;
using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Entrada.Sessao;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Telas;

/// <summary>Primeira barreira: a página exige a permissão; segunda: o botão só aparece para quem pode. O serviço confere de novo.</summary>
public sealed class PermissoesDasTelasTests : ContextoDasTelas
{
    private sealed class SoVer : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa Fictícia Só Leitura";
        public bool Pode(string permissao) => permissao == P.Ver;
    }

    [Fact]
    public void Toda_tela_do_financeiro_exige_uma_permissao()
    {
        var paginas = typeof(Painel).Assembly.GetTypes()
            .Where(t => t.Namespace?.StartsWith("CDML.Web.Telas", StringComparison.Ordinal) == true && t.GetCustomAttributes<RouteAttribute>().Any()); // uma tela pode ter mais de um endereço (a impressão sem atendimento)
        paginas.Should().NotBeEmpty();
        foreach (var p in paginas)
            p.GetCustomAttributes<ExigePermissaoAttribute>().Should().NotBeEmpty($"{p.Name} abre só para quem tem permissão");
        typeof(TelaDoCaixa).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao.Should().Be(P.OperarCaixa);
        typeof(TelaDoPacote).GetCustomAttribute<ExigePermissaoAttribute>()!.Permissao.Should().Be(P.Exportar);
    }

    [Fact]
    public void Quem_so_ve_nao_recebe_botao_de_lancar_aprovar_pagar_nem_fechar_o_mes()
    {
        Services.AddScoped<IUsuarioAtual, SoVer>();

        var pagar = RenderComponent<ContasAPagar>();
        Esperar(pagar, () => pagar.FindAll("tbody tr").Count > 0);
        pagar.FindAll("[data-acao=lancar], [data-acao=aprovar], [data-acao=pagar]").Should().BeEmpty();

        var fechamento = RenderComponent<TelaDoFechamento>();
        Esperar(fechamento, () => fechamento.FindAll("[data-estado=carregando]").Count == 0);
        fechamento.FindAll("[data-acao=fechar-mes], [data-acao=reabrir]").Should().BeEmpty();
    }
}
