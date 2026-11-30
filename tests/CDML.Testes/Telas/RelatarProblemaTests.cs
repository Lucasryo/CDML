using Bunit;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Telas;

/// <summary>
/// v98 (plano "páginas grandes", item 15): "Algo não funcionou?" junta os passos e um desenho da tela sem nenhum texto, grava numa
/// pasta do servidor e devolve um código. Nada de dado de paciente: o endereço perde os números, a ação vale só como chave e
/// CPF, telefone e e-mail no comentário viram "•••".
/// </summary>
public sealed class RelatarProblemaTests : ContextoDasTelas, IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cdml-relatos-teste-" + Guid.NewGuid().ToString("N"));

    public RelatarProblemaTests() =>
        Services.AddSingleton(new RelatosDeProblema(_pasta, NullLogger<RelatosDeProblema>.Instance));

    private static ColetaDoNavegador Coleta(params PassoDoRelato[] passos) =>
        new(passos, [new CaixaDoDesenho(10, 20, 120, 40, "botao"), new CaixaDoDesenho(10, 80, 300, 48, "campo")], 1366, 768);

    [Theory]
    [InlineData("consultorio/atendimento/e7824c84-753c-4e70-911c-b9c0e1bc5b75?aba=mapa", "consultorio/atendimento/:id")]
    [InlineData("/recepcao/pacientes/12345#ficha", "/recepcao/pacientes/:id")]
    [InlineData("http://localhost:5000/recepcao?dia=2026-11-30&ag=9f1c", "/recepcao")]
    public void O_endereco_perde_numeros_e_tudo_depois_do_ponto_de_interrogacao(string caminho, string esperado) =>
        RelatosDeProblema.LimparCaminho(caminho).Should().Be(esperado);

    [Fact]
    public void A_acao_so_vale_como_chave_e_o_comentario_perde_cpf_telefone_e_email()
    {
        RelatosDeProblema.LimparAcao("receber").Should().Be("receber");
        RelatosDeProblema.LimparAcao("Receber de Lia Sampaio Torres").Should().Be("toque", "texto de tela nunca entra como ação");
        RelatosDeProblema.LimparAcao("e7824c84-753c-4e70-911c-b9c0e1bc5b75").Should().Be("toque", "identificador não passa como ação");
        RelatosDeProblema.LimparAcao("paciente-12345").Should().Be("toque", "número não passa como ação");
        var limpo = RelatosDeProblema.LimparTexto("Travou ao receber do 123.456.789-09, fone (21) 99876-5432, mail ana@exemplo.com");
        limpo.Should().NotContain("123.456").And.NotContain("99876").And.NotContain("ana@").And.Contain("Travou ao receber");
    }

    [Fact]
    public void O_desenho_so_tem_caixas_e_nenhum_texto()
    {
        var svg = RelatosDeProblema.Desenho(Coleta());
        svg.Should().Contain("<rect").And.NotContain("<text").And.NotContain("<foreignObject");
    }

    [Fact]
    public async Task Abrir_mostra_o_desenho_e_enviar_grava_na_pasta_e_devolve_o_codigo()
    {
        JSInterop.Setup<ColetaDoNavegador?>("cdml.relato").SetResult(Coleta(
            new PassoDoRelato("14:02:10", "/recepcao/pacientes/:id", "receber"),
            new PassoDoRelato("14:02:12", "/recepcao", "Lia Sampaio Torres")));
        var t = RenderComponent<RelatarProblema>(p => p.Add(x => x.Aberto, true));

        Esperar(t, () => t.FindAll("[data-relato-desenho] svg rect").Count == 3);
        t.Find("[data-relato-texto]").Input("O recibo não saiu para 123.456.789-09");
        await t.Find("[data-acao=enviar-relato]").ClickAsync(new());

        Esperar(t, () => t.FindAll("[data-relato-enviado]").Count == 1);
        var codigo = t.Find("[data-relato-enviado]").GetAttribute("data-relato-enviado")!;
        codigo.Should().StartWith("R-");
        var json = await File.ReadAllTextAsync(Path.Combine(_pasta, codigo + ".json"));
        json.Should().Contain("receber").And.Contain("O recibo n").And.NotContain("123.456").And.NotContain("Lia Sampaio",
            "prova negativa: o texto de tela que chega como ação é descartado");
        File.Exists(Path.Combine(_pasta, codigo + ".svg")).Should().BeTrue();
    }

    [Fact]
    public void Sem_o_desenho_do_navegador_o_relato_ainda_sai()
    {
        JSInterop.Setup<ColetaDoNavegador?>("cdml.relato").SetException(new Microsoft.JSInterop.JSException("sem js"));
        var t = RenderComponent<RelatarProblema>(p => p.Add(x => x.Aberto, true));
        Esperar(t, () => t.FindAll("[data-relato-sem-desenho]").Count == 1);
        t.Find("[data-acao=enviar-relato]").Click();
        Esperar(t, () => t.FindAll("[data-relato-enviado]").Count == 1);
    }

    [Fact]
    public void O_freio_deixa_um_relato_a_cada_30_segundos_e_dez_por_hora()
    {
        var freio = new FreioDosRelatos();
        var t0 = new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(-3));
        freio.Recusa(t0).Should().BeNull();
        freio.Contar(t0);
        freio.Recusa(t0.AddSeconds(10)).Should().Contain("meio minuto");
        for (var i = 1; i < FreioDosRelatos.PorHora; i++) { freio.Recusa(t0.AddMinutes(i)).Should().BeNull(); freio.Contar(t0.AddMinutes(i)); }
        freio.Recusa(t0.AddMinutes(20)).Should().Contain("10 relatos", "o 11º na mesma hora é recusado");
        freio.Recusa(t0.AddMinutes(61)).Should().BeNull("passada a hora do primeiro, abre uma vaga");
    }

    [Fact]
    public async Task Pasta_cheia_e_servidor_sem_pasta_recusam_com_a_frase()
    {
        Directory.CreateDirectory(_pasta);
        for (var i = 0; i < RelatosDeProblema.MaximoDeArquivos; i++) await File.WriteAllTextAsync(Path.Combine(_pasta, $"x{i}.json"), "{}");
        var cheia = await new RelatosDeProblema(_pasta, NullLogger<RelatosDeProblema>.Instance).GravarAsync("recepcao", "recepcao", null, Coleta(), DateTimeOffset.Now);
        cheia.Codigo.Should().BeNull();
        cheia.Recusa.Should().Be(RelatosDeProblema.FraseDaPastaCheia);

        var semPasta = await new RelatosDeProblema(null, NullLogger<RelatosDeProblema>.Instance).GravarAsync("recepcao", "recepcao", null, Coleta(), DateTimeOffset.Now);
        semPasta.Recusa.Should().Be(RelatosDeProblema.FraseSemPasta);
    }

    [Fact]
    public async Task So_o_dono_le_a_pasta_e_os_arquivos()
    {
        if (OperatingSystem.IsWindows()) return;
        var r = await new RelatosDeProblema(_pasta, NullLogger<RelatosDeProblema>.Instance).GravarAsync("recepcao", "recepcao", null, Coleta(), DateTimeOffset.Now);
        File.GetUnixFileMode(_pasta).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(Path.Combine(_pasta, r.Codigo + ".json")).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    void IDisposable.Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
        Dispose();
    }
}
