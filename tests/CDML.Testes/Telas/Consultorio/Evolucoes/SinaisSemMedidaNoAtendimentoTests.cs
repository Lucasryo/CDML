using System.Reflection;
using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v116 (dono): os sinais saíram da evolução, e os cartões "Sinais de hoje" e "Sinais no tempo" da coluna da esquerda só
/// aparecem com medida: nada de caixa vazia. A prévia inventa uma série para todo paciente, então aqui a leitura dos sinais
/// volta vazia (o resto do consultório é o da prévia) para provar o "sem medida".
/// </summary>
public class SinaisSemMedidaNoAtendimentoTests : ContextoDasTelas
{
    public SinaisSemMedidaNoAtendimentoTests()
    {
        Services.AddScoped<IConsultorioV8NaTela>(sp => SemSinais.Sobre(sp.GetRequiredService<ConsultorioV8DaPrevia>().Servico(sp), _lidas));
        VerComoProfissional();
    }

    private readonly Lidas _lidas = new();

    [Fact]
    public async Task Sem_medida_nenhuma_os_cartoes_de_sinais_nao_aparecem_no_atendimento()
    {
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var linha = (await consultorio.FilaAsync()).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);

        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, r.Id!.Value));
        // Pronto quando os dois cartões já leram os sinais (antes da leitura eles também não aparecem).
        Esperar(t, () => t.FindAll("[data-campo-evolucao]").Count > 0 && _lidas.Vezes >= 2);
        t.FindAll("[data-sinais-de-hoje]").Should().BeEmpty("sem medida, o cartão não aparece no atendimento");
        t.FindAll("[data-sinais-no-tempo]").Should().BeEmpty("sem medida, o gráfico não aparece no atendimento");
        t.FindAll("[data-sem-sinais], [data-sem-medida]").Should().BeEmpty("nada de caixa vazia");

        // Controle: os mesmos cartões fora do atendimento (sem SoComMedida) mostram o vazio; logo, a leitura vazia chegou.
        var hoje = RenderComponent<CDML.Web.Telas.Consultorio.Painel.SinaisDeHoje>(p => p.Add(a => a.PacienteId, linha.PacienteId));
        Esperar(hoje, () => hoje.FindAll("[data-sem-sinais]").Count == 1);
        var tempo = RenderComponent<SinaisNoTempoDoPaciente>(p => p.Add(a => a.PacienteId, linha.PacienteId));
        Esperar(tempo, () => tempo.FindAll("[data-sem-medida]").Count == 1);
    }

    /// <summary>Quantas vezes os sinais no tempo foram lidos.</summary>
    public sealed class Lidas
    {
        private int _vezes;

        public int Vezes => Volatile.Read(ref _vezes);

        public void Mais() => Interlocked.Increment(ref _vezes);
    }

    /// <summary>O consultório da prévia, com os sinais no tempo sempre vazios.</summary>
    public class SemSinais : DispatchProxy
    {
        private IConsultorioV8NaTela _real = null!;
        private Lidas _lidas = null!;

        public static IConsultorioV8NaTela Sobre(IConsultorioV8NaTela real, Lidas lidas)
        {
            var proxy = Create<IConsultorioV8NaTela, SemSinais>();
            ((SemSinais)(object)proxy)._real = real;
            ((SemSinais)(object)proxy)._lidas = lidas;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            if (targetMethod.Name == nameof(IConsultorioV8NaTela.SinaisNoTempoAsync))
            {
                _lidas.Mais();
                return Task.FromResult<SinaisNoTempo?>(new SinaisNoTempo((Guid)args![0]!, [], [], [], []));
            }

            try { return targetMethod.Invoke(_real, args); }
            catch (TargetInvocationException e) when (e.InnerException is not null) { throw e.InnerException; }
        }
    }
}
