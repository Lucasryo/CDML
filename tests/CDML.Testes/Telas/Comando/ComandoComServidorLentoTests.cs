using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v115 (revisão de design, 06/12): com o servidor carregado, o Ctrl K perdia letras ("Bianca Furtado Reis" virava "Biacureis").
/// O campo era redesenhado pelo servidor com o texto de uma tecla atrás enquanto a busca demorava. Agora o que a pessoa digita
/// fica no navegador. A busca espera a pessoa parar de digitar e vai ao servidor só com a última versão.
/// Prova negativa: com <c>value="@_termo"</c> e sem a espera, o campo sai com "Be" ou "Ben" e a busca recebe as três versões.
/// </summary>
public class ComandoComServidorLentoTests : ContextoDasTelas
{
    private readonly List<string> _buscados = [];
    private readonly TaskCompletionSource _liberar = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void BuscaLenta()
    {
        var original = Services.Last(d => d.ServiceType == typeof(IPacientesNaTela));
        Services.Replace(ServiceDescriptor.Scoped<IPacientesNaTela>(sp =>
        {
            var real = (IPacientesNaTela)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!));
            return PacientesLentos.Criar(real, _buscados, _liberar.Task);
        }));
    }

    [Fact]
    public void Digitando_com_a_busca_lenta_o_campo_nao_volta_atras_e_so_a_ultima_versao_vai_ao_servidor()
    {
        BuscaLenta();
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));

        foreach (var parcial in new[] { "Be", "Ben", "Bento" })
        {
            NaFila(c, () => c.Find(".comando__busca input").Input(parcial));
        }

        (c.Find(".comando__busca input").GetAttribute("value") ?? string.Empty).Should().BeEmpty(
            "o que a pessoa digitou mora no navegador: o servidor não reescreve o campo com uma versão velha do texto");
        SpinWait.SpinUntil(() => { lock (_buscados) return _buscados.Count > 0; }, Prazo).Should().BeTrue("a busca sai depois da espera curta, sem nova tecla");
        _liberar.SetResult();
        Esperar(c, () => c.FindAll("[data-comando-item=Pacientes]").Count > 0);

        _buscados.Should().Equal(["Bento"], "digitando rápido, a busca espera a última tecla e pergunta uma vez só");
        c.FindAll("[data-comando-item=Pacientes]")[0].TextContent.Should().Contain("Bento");
        (c.Find(".comando__busca input").GetAttribute("value") ?? string.Empty).Should().BeEmpty("nem depois da resposta");
    }

    [Fact]
    public void Pergunta_pronta_nao_fica_no_campo_depois_de_fechar_e_abrir()
    {
        // Nota da Qualidade (v115): o Comando fica montado no layout; fechar limpava o termo mas não o texto posto no campo.
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        Esperar(c, () => c.FindAll("[data-comando-item=Pergunte]").Count > 0);
        NaFila(c, () => c.FindAll("[data-comando-item=Pergunte]")[0].Click());
        Esperar(c, () => !string.IsNullOrEmpty(c.Find(".comando__busca input").GetAttribute("value")));
        c.SetParametersAndRender(p => p.Add(x => x.Aberto, false));
        c.SetParametersAndRender(p => p.Add(x => x.Aberto, true));
        Esperar(c, () => c.FindAll("[data-comando-item=Pergunte]").Count > 0);
        (c.Find(".comando__busca input").GetAttribute("value") ?? string.Empty).Should().BeEmpty("reaberto, o campo começa vazio");
        c.FindAll("[data-comando-item=Pergunte]").Should().NotBeEmpty("e a lista volta sem filtro, com as perguntas prontas");
    }

    [Fact]
    public void Na_recepcao_o_nada_encontrado_so_sugere_o_que_ela_acha()
    {
        // v115 (robô do CI): a recepção não abre Documentos; "receita" não pode ser o exemplo do vazio dela.
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        Esperar(c, () => c.FindAll("[data-comando-item=Pergunte]").Count > 0);
        // v118: ela imprime os emitidos, então "receita" a leva a Documentos emitidos ("imprimir receita"), nunca a Documentos.
        NaFila(c, () => c.Find(".comando__busca input").Input("receita"));
        Esperar(c, () => c.FindAll("[data-comando-item='Ir para']").Count > 0);
        c.FindAll("[data-comando-item='Ir para']").Select(i => i.GetAttribute("href")).Should().Equal("consultorio/documentos/emitidos");
        NaFila(c, () => c.Find(".comando__busca input").Input("encaminhamento"));
        Esperar(c, () => c.FindAll("[data-comando-vazio]").Count == 1);
        c.Find("[data-comando-exemplos]").TextContent.Should().NotContain("receita").And.Contain("agendar").And.Contain("marcar Ana amanhã 14h");
        NaFila(c, () => c.Find(".comando__busca input").Input("chegada"));
        c.FindAll("[data-comando-item='Ir para']").Should().Contain(i => i.GetAttribute("href") == "recepcao" && i.TextContent.Contains("chegada"),
            "a palavra do dia da recepção acha a tela na hora, sem esperar a busca de pacientes");
    }

    [Fact]
    public void As_telas_filtram_na_hora_sem_esperar_o_servidor()
    {
        BuscaLenta();
        var c = RenderComponent<Comando>(p => p.Add(x => x.Aberto, true));
        NaFila(c, () => c.Find(".comando__busca input").Input("agenda"));
        c.FindAll("[data-comando-item='Ir para']").Should().Contain(i => i.GetAttribute("href") == "recepcao/agenda",
            "a lista de telas é filtrada no próprio componente, sem a espera da busca de pacientes");
        _liberar.SetResult();
    }
}

/// <summary>A busca de pacientes que só responde quando o teste libera; o resto passa direto ao serviço da prévia.</summary>
public class PacientesLentos : DispatchProxy
{
    private IPacientesNaTela? _real;
    private List<string>? _buscados;
    private Task? _liberar;

    public static IPacientesNaTela Criar(IPacientesNaTela real, List<string> buscados, Task liberar)
    {
        var p = Create<IPacientesNaTela, PacientesLentos>();
        var c = (PacientesLentos)(object)p;
        (c._real, c._buscados, c._liberar) = (real, buscados, liberar);
        return p;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name != nameof(IPacientesNaTela.BuscarAsync)) return targetMethod.Invoke(_real, args);
        var texto = (string?)args![0] ?? string.Empty;
        lock (_buscados!) _buscados.Add(texto);
        return BuscarDepoisAsync(texto, (CancellationToken)args[1]!);
    }

    private async Task<IReadOnlyList<PacienteNaLista>> BuscarDepoisAsync(string texto, CancellationToken ct)
    {
        await _liberar!.ConfigureAwait(false);
        return await _real!.BuscarAsync(texto, ct).ConfigureAwait(false);
    }
}
