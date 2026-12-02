using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v102 (Chefe, 02/12/2026): a leitura de APOIO (as opções de um filtro ou de um campo) vem depois da principal, com prazo, e a
/// falha aparece junto do que ela completa, com "Tentar de novo". Antes, os convênios de Pacientes eram lidos antes da lista, sem
/// prazo: com o banco lento, a lista ficava em "carregando" até 30 s e a falha era só um aviso no registro. Sobre a prévia.
/// </summary>
public class LeiturasDeApoioTests : ContextoDasTelas
{
    private static readonly TimeSpan Curto = TimeSpan.FromMilliseconds(300);

    /// <summary>Como a leitura de apoio responde agora: normal, falhando, ou nunca (o banco travado).</summary>
    private enum Modo { Normal, Falha, Nunca }

    private Modo _modo;

    private void ApoioCom(Modo modo, TimeSpan prazo)
    {
        _modo = modo;
        Services.Replace(ServiceDescriptor.Singleton(new PrazoDasLeiturasDeApoio(prazo)));
        Interceptar<IPacientesNaTela>(nameof(IPacientesNaTela.ConveniosAsync));
        Interceptar<IPendenciasNaTela>(nameof(IPendenciasNaTela.ProfissionaisAsync));
    }

    private void Interceptar<T>(string metodo) where T : class
    {
        var original = Services.Last(d => d.ServiceType == typeof(T));
        Services.Replace(ServiceDescriptor.Scoped<T>(sp => ApoioQueFalha.Criar(
            (T)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!)), metodo, () => _modo)));
    }

    // ───── A classe ─────

    [Fact]
    public async Task A_leitura_de_apoio_le_falha_sem_lancar_e_desiste_no_prazo_mesmo_quando_o_servico_ignora_o_token()
    {
        var ok = new LeituraDeApoio<IReadOnlyList<int>>([]);
        (await ok.LerAsync(_ => Task.FromResult<IReadOnlyList<int>>([1, 2]), Curto)).Should().BeTrue();
        (ok.Valor.Count, ok.Falhou, ok.Lida).Should().Be((2, false, true));

        Exception? registrada = null;
        var falha = new LeituraDeApoio<IReadOnlyList<int>>([]);
        (await falha.LerAsync(_ => throw new InvalidOperationException("banco fora"), Curto, ex => registrada = ex)).Should().BeFalse();
        (falha.Valor.Count, falha.Falhou).Should().Be((0, true));
        registrada.Should().BeOfType<InvalidOperationException>();

        // O serviço que nunca responde e ignora o token (a espera da vaga de conexão): o prazo vale assim mesmo.
        var travada = new LeituraDeApoio<IReadOnlyList<int>>([9]);
        (await travada.LerAsync(_ => new TaskCompletionSource<IReadOnlyList<int>>().Task, Curto, ex => registrada = ex)).Should().BeFalse();
        (travada.Valor.Single(), travada.Falhou).Should().Be((9, true), "falhou: fica o valor de antes");
        registrada.Should().BeOfType<TimeoutException>().Which.Message.Should().Contain("passou de");

        (await LeituraDeApoio.ComPrazoAsync(_ => new TaskCompletionSource<bool>().Task, true, Curto)).Should().BeTrue("sem resposta, o de sempre");
    }

    [Fact]
    public async Task A_leitura_de_apoio_de_quem_saiu_da_tela_termina_em_silencio_sem_frase_nem_aviso()
    {
        // CI ac37419d: o escopo da conexão descartado no meio da leitura não é falha (antes, a exceção escapava e virava fail).
        Exception? registrada = null;
        var saiu = new LeituraDeApoio<IReadOnlyList<int>>([7]);
        (await saiu.LerAsync(_ => throw new ObjectDisposedException("IServiceProvider"), Curto, ex => registrada = ex)).Should().BeFalse();
        (await saiu.LerAsync(_ => throw new OperationCanceledException(), Curto, ex => registrada = ex)).Should().BeFalse();
        (saiu.Valor.Single(), saiu.Falhou, registrada).Should().Be((7, false, (Exception?)null));
    }

    // ───── Pacientes ─────

    /// <summary>O apoio que nunca responde, com um prazo longo (60 s): a lista tem de chegar antes dele, na espera do teste (5 s).</summary>
    private static readonly TimeSpan Longo = TimeSpan.FromSeconds(60);

    [Fact]
    public void Pacientes_com_o_banco_travado_nos_convenios_mostra_a_lista_sem_esperar_por_eles()
    {
        ApoioCom(Modo.Nunca, Longo);
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("[data-falha-de-apoio]").Should().BeEmpty("os convênios ainda estão no prazo");
    }

    [Fact]
    public void Pacientes_com_os_convenios_travados_alem_do_prazo_diz_que_nao_leu_e_a_lista_continua()
    {
        ApoioCom(Modo.Nunca, Curto);
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("[data-falha-de-apoio=pa-convenios]").Count == 1);
        t.Find("[data-falha-de-apoio=pa-convenios]").TextContent.Should().Contain("Não consegui ler os convênios").And.Contain("Tentar de novo");
        t.FindAll("tr[data-linha]").Should().NotBeEmpty("a lista continua");
    }

    [Fact]
    public void Pacientes_convenios_que_falham_aparecem_no_filtro_e_tentar_de_novo_le_e_tira_a_frase()
    {
        ApoioCom(Modo.Falha, Curto);
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("[data-falha-de-apoio=pa-convenios]").Count == 1);
        t.FindAll("tr[data-linha]").Should().NotBeEmpty();

        _modo = Modo.Normal;
        NaFila(t, () => t.Find("[data-acao=ler-pa-convenios-de-novo]").Click());
        Esperar(t, () => t.FindAll("[data-falha-de-apoio]").Count == 0);
    }

    [Fact]
    public void Na_carteirinha_sem_os_convenios_o_campo_diz_que_nao_leu_e_tentar_de_novo_traz_as_opcoes()
    {
        ApoioCom(Modo.Falha, Curto);
        var t = RenderComponent<Pacientes>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => NaLista(t, "tr[data-linha]", l => l.TextContent.Contains("José Roberto Alves", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("[data-acao=incluir-carteirinha]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=incluir-carteirinha]").Click());

        Esperar(t, () => t.FindAll("[data-falha-de-apoio=ct-convenios]").Count == 1);
        _modo = Modo.Normal;
        NaFila(t, () => t.Find("[data-acao=ler-ct-convenios-de-novo]").Click());
        Esperar(t, () => t.FindAll("[data-falha-de-apoio=ct-convenios]").Count == 0);
        NaFila(t, () => t.Find("#ct-convenio").Click());
        Esperar(t, () => t.FindAll("[data-escolha-popout=ct-convenio] [data-opcao]").Any(o => o.TextContent.Contains("Convênio Fictício", StringComparison.Ordinal)));
    }

    // ───── A agenda e os recados ─────

    [Fact]
    public void Agenda_com_os_convenios_travados_mostra_a_grade_antes_do_apoio()
    {
        ApoioCom(Modo.Nunca, Longo);
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll("[data-grade-lida]").Count > 0);
        t.FindAll("[data-falha-de-apoio]").Should().BeEmpty("os convênios ainda estão no prazo");
    }

    [Fact]
    public void Recados_sem_os_profissionais_do_filtro_mostram_os_recados_e_a_frase_com_tentar_de_novo()
    {
        ApoioCom(Modo.Falha, Curto);
        var t = RenderComponent<RecadosEPendencias>();
        Esperar(t, () => t.FindAll("[data-falha-de-apoio=rc-profissionais]").Count == 1);
        t.Find("[data-falha-de-apoio=rc-profissionais]").TextContent.Should().Contain("Não consegui ler os profissionais do filtro");

        _modo = Modo.Normal;
        NaFila(t, () => t.Find("[data-acao=ler-rc-profissionais-de-novo]").Click());
        Esperar(t, () => t.FindAll("[data-falha-de-apoio]").Count == 0);
    }
}

/// <summary>Cria o <see cref="ApoioQueFalha{T}"/> por cima do serviço real.</summary>
public static class ApoioQueFalha
{
    public static T Criar<T>(T real, string metodo, Func<object> modo) where T : class
    {
        var p = DispatchProxy.Create<T, ApoioQueFalha<T>>();
        ((ApoioQueFalha<T>)(object)p).Ligar(real, metodo, modo);
        return p;
    }
}

/// <summary>Por cima do serviço da prévia, um método de apoio que falha ou nunca responde (o resto passa direto).</summary>
public class ApoioQueFalha<T> : DispatchProxy where T : class
{
    private T? _real;
    private string? _metodo;
    private Func<object>? _modo;

    internal void Ligar(T real, string metodo, Func<object> modo) => (_real, _metodo, _modo) = (real, metodo, modo);

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name == _metodo && _modo!().ToString() is ("Falha" or "Nunca") and var modo)
        {
            var tipo = targetMethod.ReturnType.GetGenericArguments()[0];
            var fonte = Activator.CreateInstance(typeof(TaskCompletionSource<>).MakeGenericType(tipo))!;
            if (modo == "Falha")
                fonte.GetType().GetMethod(nameof(TaskCompletionSource<int>.SetException), [typeof(Exception)])!.Invoke(fonte, [new InvalidOperationException("banco fora (teste)")]);
            return fonte.GetType().GetProperty(nameof(TaskCompletionSource<int>.Task))!.GetValue(fonte);
        }

        return targetMethod.Invoke(_real, args);
    }
}
