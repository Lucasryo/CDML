using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Testes.Telas;

/// <summary>
/// As portas juntadas da Clínica (ADENDO v88, dono, 28/11/2026): toda visão é uma tela que existe, ninguém vê a aba da tela que não
/// pode abrir, nenhuma tela fica em duas portas (nem nas do Chefe) e as rotas velhas continuam abrindo. Dados fictícios.
/// </summary>
public class PortasDaClinicaTests : ContextoDasTelas
{
    private sealed class Pessoa(Func<string, bool> pode) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Pessoa de teste";
        public bool Pode(string permissao) => pode(permissao);
    }

    [Fact]
    public void Toda_visao_e_uma_tela_que_existe_e_sem_permissao_nenhuma_abre()
    {
        var visoes = PortasDaClinica.Todos.SelectMany(g => g.Visoes).ToList();
        visoes.Should().OnlyContain(v => PermissaoDasTelas.PodeAbrir(new Pessoa(_ => true), v.Endereco), "toda visão aponta para uma tela do sistema");
        visoes.Where(v => PermissaoDasTelas.PodeAbrir(new Pessoa(_ => false), v.Endereco)).Should().BeEmpty();
    }

    [Fact]
    public void Nenhuma_tela_esta_em_duas_portas_nem_nas_do_Chefe() =>
        PortasDaClinica.Todos.Concat(PortasDaAnaliseEGestao.Todos).SelectMany(g => g.Visoes).GroupBy(v => v.Endereco.Split('?')[0])
            .Where(g => g.Count() > 1).Should().BeEmpty();

    [Theory]
    [InlineData("recepcao/pedidos-do-portal", true)]
    [InlineData("/recepcao/agenda?visao=semana", true)]
    [InlineData("recepcao", false)]
    public void O_item_da_Agenda_acende_nos_pedidos_do_portal(string endereco, bool esperado) =>
        PortasDaClinica.Agenda.Contem(endereco).Should().Be(esperado);

    [Fact]
    public void As_rotas_velhas_continuam_abrindo_a_mesma_tela()
    {
        var todos = new Pessoa(_ => true);
        foreach (var velha in new[] { "configuracao/profissionais", "recepcao/exames-de-imagem", "exames/importar", "acessos", "minha-agenda", "recepcao/mesa" })
            PermissaoDasTelas.PodeAbrir(todos, velha).Should().BeTrue($"{velha} é favorito e link de aviso: não pode quebrar");
    }

    [Fact]
    public void A_aba_so_aparece_para_quem_abre_a_tela_e_com_uma_so_a_barra_some()
    {
        // A recepção vê a Agenda e os pedidos do portal; o contador aparece na aba dos pedidos.
        Services.AddScoped<IUsuarioAtual>(_ => new Pessoa(p => p is P.Ver));
        var r = RenderComponent<PortaComVisoes>(x => x.Add(c => c.Grupo, PortasDaClinica.Agenda).Add(c => c.Ativa, "agenda")
            .Add(c => c.Contagens, new Dictionary<string, int> { ["pedidos"] = 3 }));
        r.FindAll("[data-porta=agenda] a").Select(a => a.TextContent.Trim()).Should().Equal("Agenda", "Pedidos do portal 3");
        r.Find("[data-porta=agenda] a[aria-current=page]").GetAttribute("href").Should().Be("recepcao/agenda");

        // Prova negativa: quem não tem a Recepção não vê a aba da Mesa nem das Salas, e sem duas abas a barra some.
        using var outro = new ContextoDasTelas();
        outro.Services.AddScoped<IUsuarioAtual>(_ => new Pessoa(p => p is CDML.Aplicacao.Consultorio.PermissoesDoConsultorio.Atender));
        outro.RenderComponent<PortaComVisoes>(x => x.Add(c => c.Grupo, PortasDaClinica.RecepcaoDoDia).Add(c => c.Ativa, "lista"))
            .FindAll("[data-porta]").Should().BeEmpty();
        var doMedico = outro.RenderComponent<PortaComVisoes>(x => x.Add(c => c.Grupo, PortasDaClinica.Documentos).Add(c => c.Ativa, "emitir"));
        doMedico.FindAll("[data-porta=documentos] a").Select(a => a.TextContent.Trim()).Should().Equal("Documentos", "Documentos emitidos", "Conferir documento");   // v118: o profissional vê os emitidos dele
    }
}
