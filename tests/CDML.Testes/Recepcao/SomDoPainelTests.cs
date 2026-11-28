using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao;

/// <summary>
/// O som do painel da TV. Causa do defeito: o desbloqueio do áudio ia ao servidor e voltava, fora do toque; o JS dizia
/// "ligado" sem o áudio rodar e o toque saía calado. Agora o JS desbloqueia no próprio toque e diz a verdade; aqui, a parte
/// do servidor: cada chamada nova toca uma vez, com nome e sala, inclusive a rechamada da mesma pessoa.
/// </summary>
public class SomDoPainelTests : ContextoDasTelas
{
    private static readonly DateTimeOffset Dez = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static ChamadaNoPainel C(string nome, string sala, int minutos) => new(Guid.NewGuid(), nome, sala, Dez.AddMinutes(minutos));

    [Fact]
    public void Regra_toca_so_o_que_nao_foi_anunciado_e_rechamada_e_nova()
    {
        var ana1 = C("Ana P.", "Sala 1", 0);
        var ja = new HashSet<Guid> { ana1.ChamadaId };
        var ana2 = C("Ana P.", "Sala 1", 3); // rechamada: outra chamada, mesmo nome
        var bruno = C("Bruno R.", "Sala 2", 2);

        var novas = ChamadasNovasDoPainel.Novas(new PainelDeChamada(new DateOnly(2026, 11, 12), [ana2, bruno, ana1]), ja);

        novas.Should().Equal([bruno, ana2], "as duas novas, da mais antiga para a mais nova; a primeira chamada da Ana não repete");
        ChamadasNovasDoPainel.Novas(new PainelDeChamada(new DateOnly(2026, 11, 12), [ana2, bruno, ana1]), new HashSet<Guid> { ana1.ChamadaId, ana2.ChamadaId, bruno.ChamadaId })
            .Should().BeEmpty();
    }

    [Fact]
    public void Painel_toca_e_anuncia_cada_chamada_nova_inclusive_a_rechamada()
    {
        var fila = new FilaFalsa();
        fila.Chamadas.Add(C("Ana P.", "Sala 1", 0));
        Services.AddSingleton<IFilaNaTela>(fila);
        JSInterop.Setup<bool>("cdmlPainel.ativar").SetResult(true);
        JSInterop.Setup<bool>("cdmlPainel.tocar", _ => true).SetResult(true);

        var t = RenderComponent<PainelDeChamadaTv>(p => p.Add(x => x.Intervalo, TimeSpan.FromMilliseconds(50)));
        Esperar(t, () => t.FindAll("[data-ultima]").Count == 1);
        t.Find("[data-painel]").Click();
        Esperar(t, () => t.FindAll("[data-som-ligado]").Count == 1);
        Tocadas().Should().BeEmpty("o que já estava na tela ao abrir não toca");

        fila.Chamadas.Insert(0, C("Ana P.", "Sala 1", 4));
        Esperar(t, () => Tocadas().Count == 1);
        Tocadas()[0].Should().Equal("Ana P.", "Sala 1");

        fila.Chamadas.Insert(0, C("Ana P.", "Sala 1", 6));
        Esperar(t, () => Tocadas().Count == 2);
    }

    [Fact]
    public void Navegador_que_recusa_o_audio_volta_a_pedir_o_toque_em_vez_de_dizer_som_ligado()
    {
        var fila = new FilaFalsa();
        Services.AddSingleton<IFilaNaTela>(fila);
        JSInterop.Setup<bool>("cdmlPainel.ativar").SetResult(true);
        JSInterop.Setup<bool>("cdmlPainel.tocar", _ => true).SetResult(false);

        var t = RenderComponent<PainelDeChamadaTv>(p => p.Add(x => x.Intervalo, TimeSpan.FromMilliseconds(50)));
        Esperar(t, () => t.FindAll("[data-estado=vazio]").Count == 1);
        t.Find("[data-painel]").Click();
        Esperar(t, () => t.FindAll("[data-som-ligado]").Count == 1);

        fila.Chamadas.Add(C("Caio M.", "Sala 3", 1));
        Esperar(t, () => t.FindAll("[data-som-desligado]").Count == 1);
    }

    [Fact]
    public void A_tv_que_ja_ligou_o_som_religa_sozinha_ao_abrir_e_o_botao_grande_some()
    {
        Services.AddSingleton<IFilaNaTela>(new FilaFalsa());
        JSInterop.Setup<bool>("cdmlPainel.religar").SetResult(true);

        var t = RenderComponent<PainelDeChamadaTv>();

        Esperar(t, () => t.FindAll("[data-som-ligado]").Count == 1);
        t.FindAll("[data-acao=ligar-som]").Should().BeEmpty();
    }

    [Fact]
    public void O_botao_grande_liga_o_som_e_some()
    {
        Services.AddSingleton<IFilaNaTela>(new FilaFalsa());
        JSInterop.Setup<bool>("cdmlPainel.ativar").SetResult(true);

        var t = RenderComponent<PainelDeChamadaTv>();
        Esperar(t, () => t.FindAll("[data-acao=ligar-som]").Count == 1);
        t.Find("[data-acao=ligar-som]").Click();

        Esperar(t, () => t.FindAll("[data-som-ligado]").Count == 1 && t.FindAll("[data-acao=ligar-som]").Count == 0);
    }

    private List<object?[]> Tocadas() =>
        JSInterop.Invocations.Where(i => i.Identifier == "cdmlPainel.tocar").Select(i => i.Arguments.ToArray()).ToList();

    private sealed class FilaFalsa : IFilaNaTela
    {
        public List<ChamadaNoPainel> Chamadas { get; } = [];

        public Task<PainelDeChamada> PainelAsync(CancellationToken ct = default) =>
            Task.FromResult(new PainelDeChamada(new DateOnly(2026, 11, 12), Chamadas.OrderByDescending(c => c.Em).ToList()));

        public Task<IReadOnlyList<SalaNaRecepcao>> SalasAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ConfiguracaoDaChamada> ConfiguracaoAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> ChamarAsync(Guid agendamentoId, Guid? salaId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> MarcarPrioridadeAsync(Guid agendamentoId, CondicaoDePrioridade condicoes, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> ChegadaSemHorarioAsync(DadosDaChegadaSemHorario dados, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> RegistrarSaidaAsync(Guid agendamentoId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> CriarSalaAsync(string? nome, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> RenomearSalaAsync(Guid salaId, string? nome, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> AtivarSalaAsync(Guid salaId, bool ativa, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> DefinirAtendimentoAsync(Guid profissionalId, bool porOrdemDeChegada, Guid? salaPadraoId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ResultadoDaAcao> DefinirLimitesAsync(int? limiteDeEspera, int? toleranciaDeAtraso, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<HorarioDaClinicaNaTela> HorarioDaClinicaAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<ResultadoDaAcao> DefinirHorarioDaClinicaAsync(HorarioDaClinicaNaTela horario, CancellationToken ct = default) => throw new NotSupportedException();
    }

    /// <summary>Defeito visto pelo dono (19/11/2026): toda tecla em qualquer tela apitava. O som só se desbloqueia na tela do painel, uma vez.</summary>
    [Fact]
    public void O_som_so_desbloqueia_na_tela_do_painel_e_tecla_fora_dele_nao_apita()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "CDML.sln"))) raiz = raiz.Parent;
        var js = File.ReadAllText(Path.Combine(raiz!.FullName, "src", "CDML.Web", "wwwroot", "js", "cdml-painel-de-chamada.js"));
        js.Should().Contain("if (naTelaDoPainel()) desbloquear();", "o desbloqueio só roda com o painel na tela");
        js.Should().NotContain("tipo === 'keydown'", "tecla em outra tela não pode apitar");
        js.Should().Contain("if (!ctx || ctx.state === 'running') return;", "já desbloqueado, não toca de novo");
    }
}
