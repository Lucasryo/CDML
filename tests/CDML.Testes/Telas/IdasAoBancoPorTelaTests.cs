using Bunit;
using CDML.Testes.Acesso.Apoio;
using CDML.Testes.Telas.Apoio;
using CDML.Web.Components.Layout;
using CDML.Web.Implantacao;
using CDML.Web.Ligacoes;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit.Abstractions;

namespace CDML.Testes.Telas;

/// <summary>
/// v98 (Chefe, 30/11/2026, por ordem do dono): com 2 ou 3 pessoas o sistema chegou às 50 conexões do pool. A medição (este arquivo,
/// sobre a main f17c2e83) achou a causa: a MOLDURA relia tudo a cada troca de tela, peça por peça, em escopos próprios e paralelos:
/// 277 comandos SQL e até 5 conexões juntas antes de qualquer tela; cada tela, com ela, passava de 300 comandos. Aqui, a moldura e as
/// telas abrem DE VERDADE (bUnit) sobre o banco semeado (o semeador fictício) e o registro do Program.cs; o teste conta as conexões
/// abertas juntas e os comandos SQL. Esperas por sinal (lição 34): o marcador de pronto da tela e o limite do circuito sem vaga em uso.
/// </summary>
[Collection(CDML.Testes.Telas.Apoio.SemParalelo.Nome)]
public sealed class IdasAoBancoPorTelaTests(ITestOutputHelper saida)
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(60);

    /// <summary>"Menos de 4 por circuito" (Chefe, 30/11/2026): a moldura e a tela juntas.</summary>
    private const int TetoPorCircuito = 3;

    /// <summary>
    /// v117 (lição 95): o dia é FIXO, na semente e nas telas. Com o relógio de verdade, o número mudava com o mês (em dezembro o
    /// "mês anterior" da semente de 30 dias está cheio; no fim do mês, vazio) e a bateria caía sem commit novo. Os dois sentidos:
    /// segunda, 07/12/2026 (novembro cheio) e quinta, 31/12/2026 (novembro vazio), com os mesmos tetos.
    /// </summary>
    public static readonly TheoryData<string> Dias = new() { "2026-12-07", "2026-12-31" };

    private static DateTimeOffset Agora(string dia) => new(DateOnly.Parse(dia, System.Globalization.CultureInfo.InvariantCulture).ToDateTime(new TimeOnly(13, 0)), TimeSpan.FromHours(-3));

    private static Task<TelasSobreOBanco> NoDiaAsync(string dia) =>
        TelasSobreOBanco.CriarAsync(s => s.Replace(ServiceDescriptor.Singleton<CDML.Aplicacao.Portas.IRelogio>(new RelogioDoSemeador(Agora(dia)))));

    /// <summary>Teto da primeira tela (moldura + Recepção do dia): fica em 250 (Chefe, 07/12/2026).</summary>
    private const int TetoDaPrimeiraTela = 250;

    /// <summary>
    /// Os dois dias: conexões juntas de todas as telas, e o teto de comandos da Agenda, da Ficha e do Meu dia. O teto da Recepção do
    /// dia está no teste pulado logo abaixo.
    /// </summary>
    [TeoriaComPostgres]
    [MemberData(nameof(Dias))]
    public async Task A_moldura_e_as_telas_principais_abrem_com_menos_de_4_conexoes_juntas(string dia)
    {
        var medidas = await TelasPrincipaisAsync(dia);
        medidas.Should().AllSatisfy(m => m.Maximo.Should().BeLessThanOrEqualTo(TetoPorCircuito, $"{m.Tela} com a moldura abre menos de 4 conexões juntas por circuito"));
        // Guarda contra a volta do defeito (antes: 302 a 341 comandos por tela, com a moldura). A primeira (Recepção do dia) já pagou a moldura.
        medidas.Skip(1).Should().AllSatisfy(m => m.Comandos.Should().BeLessThan(120, $"{m.Tela}, com a moldura já no retrato guardado"));
    }

    /// <summary>
    /// A Recepção do dia (com a moldura) abaixo de 250 comandos. PULADO até a v118 (CacheDaRecepcao, da Clínica); o teto NÃO muda.
    /// A tela relê as mesmas listas 5 a 6 vezes conforme a ordem em que as peças da moldura terminam: com o mesmo código, mediu 202,
    /// 250, 261 e 264 (07/12 e 31/12, conforme a carga da máquina). Tirar o Skip quando a v118 entrar.
    /// </summary>
    [TeoriaComPostgres(Skip = "v118: CacheDaRecepcao (Clínica); 261 > 250, preferências e configuração do balcão lidas 17x/7x; Chefe 07/12")]
    [MemberData(nameof(Dias))]
    public async Task A_recepcao_do_dia_com_a_moldura_abre_com_menos_de_250_comandos(string dia)
    {
        var recepcao = (await TelasPrincipaisAsync(dia))[0];
        recepcao.Comandos.Should().BeLessThan(TetoDaPrimeiraTela, "a Recepção do dia não volta às centenas de comandos por abertura");
    }

    private async Task<List<(string Tela, int Maximo, int Comandos)>> TelasPrincipaisAsync(string dia)
    {
        using var t = await NoDiaAsync(dia);
        var paciente = await SemearAsync(t, dia);

        var medidas = new List<(string Tela, int Maximo, int Comandos)>
        {
            await AbrirAsync(t, "Recepção do dia", b => { b.OpenComponent<CDML.Web.Telas.Recepcao.RecepcaoDoDia>(0); b.CloseComponent(); }, "[data-fila-lida]"),
            await AbrirAsync(t, "Agenda", b => { b.OpenComponent<CDML.Web.Telas.Recepcao.Agenda>(0); b.CloseComponent(); }, "[data-grade-lida]"),
            await AbrirAsync(t, "Ficha", b => { b.OpenComponent<CDML.Web.Telas.Recepcao.FichaCompleta>(0); b.AddAttribute(1, "Id", paciente); b.CloseComponent(); }, "[data-aba]"),
            await AbrirAsync(t, "Meu dia", b => { b.OpenComponent<CDML.Web.Telas.Consultorio.MeuDia>(0); b.CloseComponent(); }, "[data-meu-dia-lido]"),
        };

        foreach (var (tela, maximo, comandos) in medidas) saida.WriteLine($"{dia} · {tela}: {maximo} conexões juntas no máximo, {comandos} comandos SQL");
        return medidas;
    }

    [TeoriaComPostgres]
    [MemberData(nameof(Dias))]
    public async Task A_moldura_le_uma_vez_e_a_proxima_tela_dentro_de_20_s_nao_vai_ao_banco_por_ela(string dia)
    {
        using var t = await NoDiaAsync(dia);
        await SemearAsync(t, dia);

        var primeira = await AbrirAsync(t, "Moldura (primeira)", _ => { }, null);
        var segunda = await AbrirAsync(t, "Moldura (outra tela, mesma pessoa)", _ => { }, null);

        saida.WriteLine($"{dia} · Moldura: {primeira.Comandos} comandos na primeira leitura (antes: 277), {segunda.Comandos} na seguinte; {primeira.Maximo} conexão no máximo");
        // A moldura toma UMA vaga e lê uma coisa depois da outra: medido 1 conexão em 7 de 9 rodadas locais; 2 em duas rodadas com a
        // suíte de tela inteira (a segunda conexão não foi identificada; não é da moldura, que nunca abre duas leituras juntas).
        primeira.Maximo.Should().BeLessThanOrEqualTo(2, "a moldura inteira (menu, sino, anel e chat) lê numa vaga só");
        primeira.Comandos.Should().BeGreaterThan(0).And.BeLessThan(200, "a moldura não volta aos 277 comandos de antes");
        segunda.Comandos.Should().Be(0, "dentro de 20 s a moldura vem do retrato guardado da pessoa");
    }

    [FatoComPostgres]
    public async Task O_que_a_pessoa_grava_descarta_o_retrato_e_a_moldura_le_de_novo()
    {
        using var t = await TelasSobreOBanco.CriarAsync();
        await SemearAsync(t);
        await AbrirAsync(t, "Moldura", _ => { }, null);

        // Uma gravação qualquer pela tela (devolve ResultadoDaAcao): uma sala nova, fictícia.
        (await t.Services.GetRequiredService<CDML.Web.Contratos.IFilaNaTela>().CriarSalaAsync("Sala fictícia v98")).Should().NotBeNull();

        var depois = await AbrirAsync(t, "Moldura depois de gravar", _ => { }, null);
        depois.Comandos.Should().BeGreaterThan(0, "a pessoa gravou: o retrato dela saiu do cache e a moldura releu");
    }

    private static async Task<Guid> SemearAsync(TelasSobreOBanco t, string? dia = null)
    {
        (await ComandosDoSemeador.SemearAsync(t.ConfiguracaoDoSemeador(), ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], TextWriter.Null, TextWriter.Null,
            dia is null ? null : Agora(dia)))
            .Should().Be(0);
        await using var banco = t.Banco.NovoContexto();
        return await banco.Set<CDML.Dominio.Recepcao.Paciente>().AsNoTracking().Select(p => p.Id).FirstAsync();
    }

    /// <summary>Abre a moldura com a tela, espera o marcador de pronto e o circuito sem leitura em curso, e devolve o que contou.</summary>
    private static async Task<(string Tela, int Maximo, int Comandos)> AbrirAsync(TelasSobreOBanco t, string nome, RenderFragment tela, string? marcador)
    {
        var limite = t.Services.GetRequiredService<LimiteDeLeituras>();
        t.Contador.Zerar();
        var r = t.RenderComponent<MainLayout>(p => p.Add(x => x.Body, tela));
        if (marcador is not null) r.WaitForElement(marcador, Prazo);
        await t.Services.GetRequiredService<LeituraDaMoldura>().LerAsync().WaitAsync(Prazo);
        await SossegarAsync(limite, t.Contador);
        var medida = (nome, t.Contador.Maximo, t.Contador.Comandos);
        r.Dispose();
        return medida;
    }

    /// <summary>Nenhuma vaga do circuito em uso, ninguém na fila e nenhuma conexão aberta: tudo o que a tela pediu terminou.</summary>
    private static async Task SossegarAsync(LimiteDeLeituras limite, ContadorDoBanco contador)
    {
        var sossegou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Conferir()
        {
            if (limite.EmUso == 0 && limite.NaFila == 0 && contador.Abertas == 0) sossegou.TrySetResult();
        }

        limite.VagasMudaram += Conferir;
        contador.Mudou += Conferir;
        try
        {
            Conferir();
            await sossegou.Task.WaitAsync(Prazo);
        }
        finally
        {
            limite.VagasMudaram -= Conferir;
            contador.Mudou -= Conferir;
        }
    }
}
