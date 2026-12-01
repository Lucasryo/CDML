using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Testes.Telas.Apoio;
using CDML.Web.Contratos;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Telas;

/// <summary>
/// CI do #317 (30/11/2026, FluxosDaOnda1Tests.Termine_a_configuracao_no_inicio_e_no_trilho_leva_ao_proximo_passo): na prévia, o
/// "ver como Master" e o "primeiro uso" mudam o que a MESMA pessoa vê, mas a moldura guardava o retrato dela por 20 s e a marca
/// "clínica pronta" para sempre. O anel do trilho não aparecia (o retrato era o do perfil anterior, ou a clínica já tinha sido dada
/// como pronta). <see cref="CacheDaMoldura.RecomecarNaPrevia"/> descarta os dois; os dois endereços da prévia o chamam.
/// Roda sem paralelo: o cache assina um evento ESTÁTICO (CacheDosRecursos.AlgumRecursoMudou) que apaga os retratos de todos os
/// caches; um teste vizinho que liga um recurso apagava o retrato guardado no meio deste (CI do qualidade/v98-2 f0a32130).
/// </summary>
[Collection(SemParalelo.Nome)]
public sealed class MolduraNaPreviaTests
{
    private sealed class Master : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();

        public string Nome => "Master Exemplo";

        public bool Pode(string permissao) => true;
    }

    /// <summary>A primeira configuração da prévia: pronta, até o "primeiro uso" desfazer um passo.</summary>
    private sealed class Configuracao : IPrimeiraConfiguracao
    {
        public bool Pronta { get; set; } = true;

        public Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default) => Task.FromResult(new RoteiroAvaliado(
        [
            new PassoDaConfiguracao("clinica", "Dados da clínica", SituacaoDoPasso.Pronto, "Pronto.", "configuracao/clinica"),
            new PassoDaConfiguracao("balcao", "Balcão", Pronta ? SituacaoDoPasso.Pronto : SituacaoDoPasso.Falta, "Falta o balcão.", "configuracao/balcao"),
        ]));
    }

    [Fact]
    public async Task Depois_do_primeiro_uso_a_moldura_le_de_novo_e_o_anel_volta()
    {
        var configuracao = new Configuracao();
        var servicos = new ServiceCollection().AddSingleton<IPrimeiraConfiguracao>(configuracao).BuildServiceProvider();
        var cache = new CacheDaMoldura();
        var moldura = new LeituraDaMoldura(servicos, new Master(), cache, new RelogioParado(), NullLogger<LeituraDaMoldura>.Instance);

        var antes = await moldura.LerAsync();
        antes.Roteiro.Should().NotBeNull();
        antes.Roteiro!.ProntoParaAbrir.Should().BeTrue();
        cache.ClinicaProntaEm(new RelogioParado().Agora).Should().BeTrue();

        configuracao.Pronta = false;   // o "primeiro uso" da prévia apaga a configuração do balcão
        (await moldura.LerAsync()).Should().BeSameAs(antes, "controle: sem recomeçar, volta o retrato guardado, que diz pronta");
        (await moldura.LerAsync(forcar: true)).Roteiro.Should().BeNull("controle: com a clínica marcada pronta, o anel nem é avaliado");

        cache.RecomecarNaPrevia();

        cache.ClinicaProntaEm(new RelogioParado().Agora).Should().BeFalse();
        var depois = await moldura.LerAsync();
        depois.Roteiro.Should().NotBeNull("o anel volta a ser avaliado");
        depois.Roteiro!.Prontos.Should().Be(1);
        depois.Roteiro.ProntoParaAbrir.Should().BeFalse();
    }

    [Fact]
    public void Os_dois_enderecos_da_previa_recomecam_a_moldura()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        raiz.Should().NotBeNull("o teste roda dentro do repositório");
        var codigo = File.ReadAllText(Path.Combine(raiz!.FullName, "src", "CDML.Web", "Previa", "VerComoNaPrevia.cs"));

        // ver-como (troca de perfil) e primeiro-uso (e o desfazer dele): um descarte depois de cada um.
        codigo.Split("RecomecarNaPrevia()").Length.Should().Be(3, "o ver-como e o primeiro-uso chamam CacheDaMoldura.RecomecarNaPrevia");
    }
}
