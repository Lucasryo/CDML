using Bunit;
using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;
using CDML.Testes.Telas;
using CDML.Web.Telas.Configuracao;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// v107 na tela (dados fictícios): o laudo mostra o título em MAIÚSCULAS no topo do corpo (não no cabeçalho), a folha põe a assinatura
/// digitalizada de quem assina acima da linha (e só a linha quando não há imagem) e a aba "Assinatura" do cadastro do profissional
/// mostra o aviso do ICP-Brasil, a prévia e o Remover.
/// </summary>
public class LaudoEAssinaturaTelaTests : ContextoDasTelas
{
    private static readonly Guid ComImagem = Guid.Parse("00000000-0000-4000-8000-000000000107");
    private static readonly Guid SemImagem = Guid.Parse("00000000-0000-4000-8000-000000000108");

    private readonly AssinaturasDeMentira _assinaturas = new();

    public LaudoEAssinaturaTelaTests() => Services.Replace(ServiceDescriptor.Scoped<IAssinaturaDoProfissional>(_ => _assinaturas));

    private IRenderedComponent<FolhaDoDocumento> Folha(Guid? assinante, bool tituloNoCorpo) => RenderComponent<FolhaDoDocumento>(p => p
        .Add(f => f.Titulo, "Ultrassonografia da tireóide")
        .Add(f => f.Paciente, "Paciente Exemplo")
        .Add(f => f.Assinante, "Dra. Ana Exemplo")
        .Add(f => f.AssinanteId, assinante)
        .Add(f => f.TituloNoCorpo, tituloNoCorpo)
        .AddChildContent("<p class=\"doc-v8__texto\">TIREÓIDE:\nLobo direito: x  x  mm</p>"));

    [Fact]
    public void O_laudo_mostra_o_titulo_em_maiusculas_no_topo_do_corpo_e_a_assinatura_acima_da_linha()
    {
        var t = Folha(ComImagem, tituloNoCorpo: true);
        Esperar(t, () => t.FindAll("[data-assinatura-imagem]").Count == 1);

        t.Find("[data-titulo-no-corpo]").TextContent.Should().Be("ULTRASSONOGRAFIA DA TIREÓIDE");
        t.FindAll(".documento-clinico__titulo").Should().BeEmpty("o título não se repete no cabeçalho");
        t.Find("[data-assinatura-imagem]").GetAttribute("src").Should().StartWith("data:image/png;base64,");
        t.FindAll("[data-assinatura-lendo]").Should().BeEmpty("a impressão só espera enquanto a imagem é lida");
    }

    [Fact]
    public void Sem_imagem_ou_fora_do_laudo_a_folha_sai_como_antes()
    {
        var t = Folha(SemImagem, tituloNoCorpo: false);
        Esperar(t, () => t.FindAll("[data-assinatura-lendo]").Count == 0);

        t.FindAll("[data-assinatura-imagem]").Should().BeEmpty("sem imagem, só a linha");
        t.FindAll("[data-titulo-no-corpo]").Should().BeEmpty();
        t.Find(".documento-clinico__titulo").TextContent.Should().Be("Ultrassonografia da tireóide", "os outros documentos mantêm o título no cabeçalho");
    }

    [Fact]
    public void A_aba_Assinatura_avisa_do_ICP_Brasil_mostra_a_previa_e_remove()
    {
        var t = RenderComponent<AssinaturaDoProfissionalNaTela>(p => p.Add(x => x.ProfissionalId, ComImagem).Add(x => x.Nome, "Dra. Ana Exemplo"));
        Esperar(t, () => t.FindAll("[data-assinatura-previa]").Count == 1);

        t.Find("[data-aviso-icp]").TextContent.Should().Contain(ImagemDaAssinatura.Aviso);
        t.Find("[data-assinatura-previa] img").GetAttribute("alt").Should().Be("Assinatura digitalizada de Dra. Ana Exemplo");
        t.Markup.Should().Contain("Trocar a imagem");

        NaFila(t, () => t.Find("[data-acao=remover-assinatura]").Click());
        Esperar(t, () => t.FindAll("[data-assinatura-previa]").Count == 0);
        _assinaturas.Removidas.Should().Equal(ComImagem);
        t.Markup.Should().Contain("Enviar a assinatura");
        t.FindAll("[data-acao=remover-assinatura]").Should().BeEmpty("sem imagem, nada a remover");
    }

    private sealed class AssinaturasDeMentira : IAssinaturaDoProfissional
    {
        private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        public List<Guid> Removidas { get; } = [];

        public Task<AssinaturaNaTela?> ImagemAsync(Guid profissionalId, CancellationToken ct = default) =>
            Task.FromResult(profissionalId == ComImagem && !Removidas.Contains(profissionalId)
                ? new AssinaturaNaTela("image/png", Png, DateTimeOffset.UnixEpoch) : null);

        public Task<Resultado> EnviarAsync(Guid profissionalId, Stream conteudo, string nomeOriginal, CancellationToken ct = default) =>
            Task.FromResult(Resultado.Ok());

        public Task<Resultado> RemoverAsync(Guid profissionalId, CancellationToken ct = default)
        {
            Removidas.Add(profissionalId);
            return Task.FromResult(Resultado.Ok());
        }
    }
}
