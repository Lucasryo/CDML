using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v111: quando o recurso não pode ser lido, "O corpo no tempo" e "Antes e depois" ficam DESLIGADOS (falha fechada): nada aparece,
/// mesmo com datas e fotos de sobra. Dados fictícios.
/// </summary>
public class RecursoNaoLidoNoCorpoNoTempoTelaTests : ContextoDasTelas
{
    private sealed class RecursosQueFalham : IServicoDeRecursos
    {
        public int Perguntas { get; private set; }

        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default)
        {
            Perguntas++;
            throw new InvalidOperationException("Leitura dos recursos fora do ar (fictício).");
        }

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => throw new InvalidOperationException("Fora do ar (fictício).");

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => throw new InvalidOperationException("Fora do ar (fictício).");
    }

    private readonly RecursosQueFalham _recursos = new();

    public RecursoNaoLidoNoCorpoNoTempoTelaTests() => Services.AddSingleton<IServicoDeRecursos>(_recursos);

    private static readonly DateTimeOffset Dia3 = new(2026, 11, 3, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateTimeOffset Dia12 = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static AchadoPorRegiaoNaTela Achado(string regiao, EstadoDaRegiao estado, DateTimeOffset em)
    {
        var r = RegioesDoCorpo.Achar(regiao)!;
        return new AchadoPorRegiaoNaTela(Guid.NewGuid(), r.Chave, r.Nome, r.Ordem, "Achado fictício.", null, estado, null, "Dra. Lívia Moraes", em);
    }

    [Fact]
    public void Sem_ler_o_recurso_a_linha_do_tempo_nao_aparece()
    {
        var atendimento = new AtendimentoNaTela(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", 40, "Dra. Lívia Moraes", new DateOnly(2026, 11, 12), "Consulta", true, null,
            SituacaoDoAtendimentoClinico.EmAtendimento, Dia12, Dia12, null, null, null, SinaisVitais.Nenhum, null, null, null, [], [], [], [], [], true,
            Achados: [Achado("coracao", EstadoDaRegiao.Alterado, Dia12)]);
        var t = RenderComponent<CorpoNoTempoNoMapa>(p => p.Add(x => x.Atendimento, atendimento)
            .Add(x => x.Evolucoes, [new EvolucaoNoMapa(Guid.NewGuid(), Dia3, "Dra. Lívia Moraes", null, [Achado("figado", EstadoDaRegiao.Acompanhar, Dia3)])]));
        t.WaitForAssertion(() => _recursos.Perguntas.Should().Be(1));
        t.Markup.Trim().Should().BeEmpty("recurso não lido é recurso desligado");
    }

    [Fact]
    public void Sem_ler_o_recurso_o_antes_e_depois_nao_aparece()
    {
        AnexoNaTela Foto(string nome) => new(Guid.NewGuid(), TipoDeAnexo.Imagem, nome, null, nome + ".png", "image/png", 10, "Dra. Lívia Moraes", Dia12, null);
        var t = RenderComponent<CompararFotos>(p => p.Add(x => x.Anexos, [Foto("Lesão em agosto"), Foto("Lesão em setembro")]));
        t.WaitForAssertion(() => _recursos.Perguntas.Should().Be(1));
        t.Markup.Trim().Should().BeEmpty("recurso não lido é recurso desligado");
    }
}
