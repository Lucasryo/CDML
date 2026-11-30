using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Telas;

/// <summary>
/// v98-2 (Chefe, 30/11/2026): a marca "clínica pronta" da moldura ficava para sempre no processo. Um passo da primeira
/// configuração desfeito depois (uma sala inativada, a conta do PIX apagada) não trazia o anel de volta até o sistema reiniciar.
/// Agora ela vale o mesmo que o retrato (20 s) e cai com qualquer gravação (o descarte do retrato).
/// </summary>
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
}
