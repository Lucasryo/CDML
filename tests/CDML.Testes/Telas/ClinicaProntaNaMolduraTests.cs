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
/// v98-2 (Chefe, 30/11/2026): a marca "clínica pronta" da moldura ficava para sempre no processo. Um passo da primeira
/// configuração desfeito depois (uma sala inativada, a conta do PIX apagada) não trazia o anel de volta até o sistema reiniciar.
/// Agora ela vale o mesmo que o retrato (20 s) e cai com qualquer gravação (o descarte do retrato). Sem paralelo: o cache ouve um
/// evento ESTÁTICO (CacheDosRecursos.AlgumRecursoMudou); um teste vizinho que liga um recurso apagaria a marca no meio (5d393881).
/// </summary>
[Collection(SemParalelo.Nome)]
public sealed class ClinicaProntaNaMolduraTests
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(30);

    private static readonly RoteiroAvaliado Pronto = RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica([], 3, 0, 2, 0, 12, true, [], 4));

    private sealed class RoteiroQueConta : IPrimeiraConfiguracao
    {
        public int Avaliacoes { get; private set; }

        public Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default)
        {
            Avaliacoes++;
            return Task.FromResult(Pronto);
        }
    }

    private sealed class RelogioQueAnda : IRelogio
    {
        public DateTimeOffset Agora { get; set; } = new(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(-3));

        public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);
    }

    private sealed class GestoraFixa : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();

        public string Nome => "Gestora Exemplo";

        public bool Pode(string permissao) => true;
    }

    [Fact]
    public async Task A_marca_de_pronta_vence_com_o_retrato_e_cai_com_a_gravacao()
    {
        Pronto.ProntoParaAbrir.Should().BeTrue("o roteiro de teste é o da clínica configurada");
        var roteiro = new RoteiroQueConta();
        var raiz = new ServiceCollection();
        raiz.AddSingleton<IPrimeiraConfiguracao>(roteiro);
        using var provedor = raiz.BuildServiceProvider();
        using var circuito = provedor.CreateScope();
        var relogio = new RelogioQueAnda();
        var usuario = new GestoraFixa();
        var cache = new CacheDaMoldura();
        var moldura = new LeituraDaMoldura(circuito.ServiceProvider, usuario, cache, relogio, NullLogger<LeituraDaMoldura>.Instance);

        await moldura.LerAsync().WaitAsync(Prazo);
        roteiro.Avaliacoes.Should().Be(1);

        // Dentro dos 20 s, mesmo forçando a leitura, a clínica pronta não é avaliada de novo.
        relogio.Agora += TimeSpan.FromSeconds(10);
        await moldura.LerAsync(forcar: true).WaitAsync(Prazo);
        roteiro.Avaliacoes.Should().Be(1, "dentro da validade a marca vale");

        // A marca venceu (21 s depois da avaliação; o retrato da leitura forçada ainda valeria, por isso força de novo): o anel é
        // avaliado de novo (um passo pode ter sido desfeito).
        relogio.Agora += TimeSpan.FromSeconds(11);
        await moldura.LerAsync(forcar: true).WaitAsync(Prazo);
        roteiro.Avaliacoes.Should().Be(2, "passados 20 s, a primeira configuração é avaliada de novo");

        // Uma gravação descarta o retrato e a marca: a próxima moldura avalia, mesmo dentro dos 20 s.
        cache.Invalidar(usuario.Id!.Value);
        await moldura.LerAsync().WaitAsync(Prazo);
        roteiro.Avaliacoes.Should().Be(3, "a gravação pode ter desfeito um passo da configuração");
    }

    /// <summary>Uma gravação no meio da avaliação (revisão da Qualidade do cb729931): a avaliação velha não remarca "pronta".</summary>
    private sealed class RoteiroQueGravaNoMeio(Action gravar) : IPrimeiraConfiguracao
    {
        public int Avaliacoes { get; private set; }

        public Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default)
        {
            if (++Avaliacoes == 1) gravar();   // leu "pronta"; enquanto isso, alguém desfaz um passo e o retrato cai
            return Task.FromResult(Pronto);
        }
    }

    [Fact]
    public async Task A_avaliacao_que_comecou_antes_de_uma_gravacao_nao_marca_pronta()
    {
        var usuario = new GestoraFixa();
        var cache = new CacheDaMoldura();
        var roteiro = new RoteiroQueGravaNoMeio(() => cache.Invalidar(usuario.Id!.Value));
        var raiz = new ServiceCollection();
        raiz.AddSingleton<IPrimeiraConfiguracao>(roteiro);
        using var provedor = raiz.BuildServiceProvider();
        using var circuito = provedor.CreateScope();
        var relogio = new RelogioQueAnda();
        var moldura = new LeituraDaMoldura(circuito.ServiceProvider, usuario, cache, relogio, NullLogger<LeituraDaMoldura>.Instance);

        await moldura.LerAsync().WaitAsync(Prazo);
        cache.ClinicaProntaEm(relogio.Agora).Should().BeFalse("a gravação veio depois do começo da avaliação");

        await moldura.LerAsync().WaitAsync(Prazo);
        roteiro.Avaliacoes.Should().Be(2, "a próxima moldura avalia de novo, dentro dos 20 s");
        cache.ClinicaProntaEm(relogio.Agora).Should().BeTrue("a avaliação nova, sem gravação no meio, marca");
    }
}
