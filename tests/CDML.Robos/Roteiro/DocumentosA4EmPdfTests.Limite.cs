using CDML.Robos.Apoio;
using Xunit;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A borda de uma página: o número de pagamentos do recibo anual muda com o dado do dia, então o robô não depende dele. Abre um
/// recibo de verdade e acrescenta linhas à tabela de pagamentos, uma a uma, até o papel passar para a 2ª folha; em CADA tamanho
/// vale a regra do dono (02/12/2026): "Página X de Y" só com mais de uma página.
/// </summary>
public sealed partial class DocumentosA4EmPdfTests
{
    [FatoDoRoteiro]
    public async Task Recibo_anual_na_borda_de_uma_pagina_so_numera_com_duas()
    {
        var umaPagina = 0;
        var duas = 0;
        await RodarAsync("Documentos A4 · borda de uma página", async s =>
        {
            var p = s.Pagina;
            await p.GotoAsync("/previa/ver-como?perfil=master");
            await s.EsperarAsync();
            Assert.True(await AbrirReciboAnualAsync(s), "a prévia não tem paciente com pagamento no balcão");

            // No computador e no celular: a medida é da tela, e a regra é do papel.
            foreach (var (largura, altura) in new[] { (1366, 900), (390, 844) })
            {
                await p.SetViewportSizeAsync(largura, altura);
                var alem = 0;
                // Três linhas depois da primeira folha com 2 páginas, a borda já ficou para trás.
                for (var extras = 0; extras <= 60 && alem < 3; extras++)
                {
                    s.Passo($"recibo anual em {largura} com {extras} pagamento(s) a mais");
                    // Dois quadros: o cdml-folha.js reconta a folha no quadro seguinte à mudança.
                    await p.EvaluateAsync("""
                        extras => {
                          const corpo = document.querySelector('article.recibo-ir [data-pagamentos] tbody');
                          corpo.querySelectorAll('[data-copia]').forEach(l => l.remove());
                          for (let i = 0; i < extras; i++) {
                            const linha = corpo.rows[0].cloneNode(true); linha.setAttribute('data-copia', ''); corpo.appendChild(linha);
                          }
                          return new Promise(pronto => requestAnimationFrame(() => requestAnimationFrame(() => pronto())));
                        }
                        """, extras);
                    var paginas = await ProvarPaginaAsync(p, $"recibo-anual-ir em {largura} (+{extras} pagamentos)");
                    if (paginas == 1) umaPagina++;
                    if (paginas > 1) { duas++; alem++; }
                }
            }
        });

        Assert.True(_falhas.Count == 0, "Folha que ainda parece página da web:\n" + string.Join("\n", _falhas));
        Assert.True(umaPagina > 0 && duas > 0, $"a borda não foi cruzada: {umaPagina} tamanho(s) com 1 página, {duas} com 2");
    }
}
