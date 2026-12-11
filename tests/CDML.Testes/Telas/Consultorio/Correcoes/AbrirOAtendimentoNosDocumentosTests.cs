using System.Reflection;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v118 (D2, errei-e-agora): em Consultório › Documentos, um paciente FINALIZADO cujo atendimento não foi lido aparecia como
/// "ainda não está em atendimento", e "Abrir o atendimento" respondia "Nada foi gravado. Corrija o campo marcado." sem campo.
/// Agora: leitura que falhou diz que falhou (com Tentar de novo); finalizado sem leitura oferece só emitir sem atendimento.
/// </summary>
public class AbrirOAtendimentoNosDocumentosTests : ContextoDasTelas
{
    /// <summary>Como o AtendimentoAsync responde agora: normal, nulo (sem leitura do prontuário) ou falhando.</summary>
    private string _modo = "Normal";

    public AbrirOAtendimentoNosDocumentosTests()
    {
        var original = Services.Last(d => d.ServiceType == typeof(IConsultorioNaTela));
        Services.Replace(ServiceDescriptor.Scoped<IConsultorioNaTela>(sp =>
            AtendimentoQueResponde.Criar((IConsultorioNaTela)original.ImplementationFactory!(sp), () => _modo)));
        VerComoProfissional();
    }

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

    private async Task<string> FinalizadoAsync()
    {
        var fila = await Servico.FilaAsync();
        // Finalizado COM registro clínico: os da semente (sem registro) nem chegam a ler o atendimento, e o teste passaria sem ler.
        var linha = fila.Linhas.FirstOrDefault(l => l.Situacao == SituacaoDoAtendimentoClinico.Finalizado && l.AtendimentoId is not null);
        if (linha is not null) return linha.Paciente;
        var aguardando = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Servico.IniciarAsync(aguardando.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        (await Servico.FinalizarAsync(r.Id!.Value, new EvolucaoInformada(null, null, null, "Evolução fictícia do teste.", null))).Resultado.Ok.Should().BeTrue();
        return aguardando.Paciente;
    }

    [Fact]
    public async Task Finalizado_sem_leitura_do_atendimento_nao_oferece_abrir_e_deixa_emitir_sem_atendimento()
    {
        var paciente = await FinalizadoAsync();
        _modo = "Nulo";
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"[data-paciente='{paciente}']").Count > 0);
        NaFila(t, () => t.Find($"[data-paciente='{paciente}']").Click());

        Esperar(t, () => t.FindAll("[data-atendimento-finalizado]").Count == 1);
        t.Find("[data-atendimento-finalizado]").TextContent.Should().Contain("já foi finalizado");
        t.FindAll("[data-sem-atendimento]").Should().BeEmpty("finalizado não é \"ainda não está em atendimento\"");
        t.FindAll("[data-acao=abrir-para-emitir]").Should().BeEmpty("atendimento finalizado não se reabre");
        t.FindAll("[data-atendimento-finalizado] [data-acao=novo-documento-do-paciente]").Should().ContainSingle();
    }

    [Fact]
    public async Task Leitura_do_atendimento_que_falha_diz_que_falhou_e_tentar_de_novo_le()
    {
        var paciente = await FinalizadoAsync();
        _modo = "Falha";
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"[data-paciente='{paciente}']").Count > 0);
        NaFila(t, () => t.Find($"[data-paciente='{paciente}']").Click());

        Esperar(t, () => t.FindAll("[data-atendimento-nao-lido]").Count == 1);
        t.FindAll("[data-sem-atendimento], [data-acao=abrir-para-emitir]").Should().BeEmpty("\"não consegui ler\" não se parece com \"não há\"");

        _modo = "Normal";
        NaFila(t, () => t.Find("[data-acao=ler-atendimento-de-novo]").Click());
        Esperar(t, () => t.FindAll("[data-atendimento-nao-lido]").Count == 0);
        t.Markup.Should().Contain("já foi finalizado", "lido, o atendimento finalizado mostra os documentos para reimprimir");
    }
}

/// <summary>Por cima do consultório da prévia: o AtendimentoAsync responde nulo ou falha; o resto passa direto.</summary>
public class AtendimentoQueResponde : DispatchProxy
{
    private IConsultorioNaTela? _real;
    private Func<string>? _modo;

    public static IConsultorioNaTela Criar(IConsultorioNaTela real, Func<string> modo)
    {
        var p = Create<IConsultorioNaTela, AtendimentoQueResponde>();
        var proxy = (AtendimentoQueResponde)(object)p;
        (proxy._real, proxy._modo) = (real, modo);
        return p;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        if (targetMethod.Name == nameof(IConsultorioNaTela.AtendimentoAsync))
        {
            switch (_modo!())
            {
                case "Nulo": return Task.FromResult<AtendimentoNaTela?>(null);
                case "Falha": return Task.FromException<AtendimentoNaTela?>(new InvalidOperationException("banco fora (teste)"));
            }
        }

        return targetMethod.Invoke(_real, args);
    }
}
