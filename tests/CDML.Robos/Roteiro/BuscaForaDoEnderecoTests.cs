using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v114 (LGPD, uso real; revisão da Qualidade): a busca digitada não vai ao endereço (nem na consulta, que chega ao Nginx, nem no
/// fragmento, que o Blazor 10 troca sem avisar o .NET). Num navegador de verdade, em Pacientes: a busca de chegada pelo fragmento
/// (o link de outra tela) preenche o campo; digitar tira o fragmento do endereço; apagar e dar F5 deixa o campo vazio. Só olha:
/// não grava nada. Textos fictícios.
/// </summary>
public sealed class BuscaForaDoEnderecoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Busca_digitada_fica_fora_do_endereco_e_o_F5_volta_vazio_em_1366() => PassarAsync(1366, 800);

    /// <summary>O endereço da tela sem consulta e sem fragmento: nenhuma busca nele.</summary>
    private static readonly System.Text.RegularExpressions.Regex SemBusca = new(@"/recepcao/pacientes$");

    private async Task PassarAsync(int largura, int altura)
    {
        await RodarAsync($"Busca fora do endereço em {largura}", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            var campo = p.Locator("#pa-busca");

            s.Passo("chegada com #busca= (o link de outra tela): o campo vem preenchido");
            await s.IrParaAsync("/recepcao/pacientes#busca=Fict%C3%ADcia%20Chegada");
            await Expect(campo).ToHaveValueAsync("Fictícia Chegada", new() { Timeout = 15_000 });

            s.Passo("digitar troca a busca e tira o fragmento do endereço");
            await campo.FillAsync("Ana Fictícia");
            await Expect(p).ToHaveURLAsync(SemBusca, new() { Timeout = 15_000 });

            s.Passo("apagar a busca e dar F5: o campo volta vazio e o endereço sem busca");
            await campo.FillAsync(string.Empty);
            await Expect(p).ToHaveURLAsync(SemBusca, new() { Timeout = 15_000 });
            await p.ReloadAsync();
            await s.EsperarAsync();
            await Expect(campo).ToHaveValueAsync(string.Empty, new() { Timeout = 15_000 });
            Assert.DoesNotContain("busca", p.Url, StringComparison.Ordinal);

            s.Passo("digitar, sem apagar, e dar F5: a busca digitada não sobrevive (fica só na tela)");
            await campo.FillAsync("Ana Fictícia");
            await Expect(p).ToHaveURLAsync(SemBusca, new() { Timeout = 15_000 });
            await p.ReloadAsync();
            await s.EsperarAsync();
            await Expect(campo).ToHaveValueAsync(string.Empty, new() { Timeout = 15_000 });
        }, largura, altura);
    }
}
