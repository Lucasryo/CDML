using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Gestao;
using CDML.Aplicacao.Situacao;
using CDML.Dominio.Situacao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Situacao.RecusasVisiveis;

/// <summary>
/// v114 (Bloco 3i, recusas visíveis) num PostgreSQL de verdade: a recusa devolvida por um serviço de verdade é contada com a
/// operação e o perfil; a leitura negada também; a mesma recusa no mesmo dia é UMA linha com a soma (também com vários gravadores
/// ao mesmo tempo); outro dia é outra linha; a lista traz o total por dia e só o Master lê. Dados fictícios.
/// </summary>
public class RecusasNoBancoTests
{
    private static readonly string[] SoASituacao = [PermissoesDaGestao.VerSituacao];

    private static ServicoDasRecusas Recusas(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static RecusaVista Vista(DateOnly dia, string frase, DateTimeOffset quando, string perfil = "Recepção") =>
        RecusaVista.De(new RecusaOuvida(dia, "Regra", frase, "data", "ServicoFicticio.FazerAsync", perfil, quando), "/recepcao/agenda");

    [FatoComBanco]
    public async Task A_recusa_de_um_servico_de_verdade_e_a_leitura_negada_sao_contadas_com_operacao_e_perfil()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 5));
        var ouvidas = new List<RecusaOuvida>();
        using var _ = RecusasDoSistema.OuvirNesteFluxo(new Ouvido(ouvidas));
        a.Usuario.Entrar("Rita Recepção Fictícia", []);
        a.Usuario.Perfil = "Recepção";
        var caixa = new ServicoDaCaixaDeErros(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

        (await caixa.ResolverAsync(Guid.NewGuid())).Sucesso.Should().BeFalse();
        var ler = () => caixa.ListarAsync(false);
        await ler.Should().ThrowAsync<UnauthorizedAccessException>();
        a.Usuario.Entrar("Marta Master Fictícia", SoASituacao);
        a.Usuario.Perfil = "Master";
        (await caixa.ResolverAsync(Guid.NewGuid())).Motivo.Should().Be(CDML.Aplicacao.Financeiro.MotivoDaFalha.NaoEncontrado);

        ouvidas.Select(o => (o.Motivo, o.Operacao, o.Perfil, o.Dia)).Should().Equal(
            ("Sem permissão", "ServicoDaCaixaDeErros.ResolverAsync", "Recepção", a.Relogio.Hoje),
            ("Sem permissão", "ServicoDaCaixaDeErros.ListarAsync", "Recepção", a.Relogio.Hoje),
            ("Não encontrado", "ServicoDaCaixaDeErros.ResolverAsync", "Master", a.Relogio.Hoje));
        ouvidas[2].Frase.Should().Be("Erro não encontrado: recarregue a lista.");
    }

    [FatoComBanco]
    public async Task A_mesma_recusa_no_mesmo_dia_e_uma_linha_e_outro_dia_e_outra()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 5));
        a.Usuario.Entrar("Tarefa de fundo fictícia", []);   // somar é do sistema: não pede permissão
        var hoje = a.Relogio.Hoje;
        var q = a.Relogio.Agora.AddHours(-3);

        await Recusas(a).SomarAsync([Vista(hoje, "A data não pode ser futura.", q), Vista(hoje.AddDays(-1), "A data não pode ser futura.", q.AddDays(-1))]);
        await Recusas(a).SomarAsync([Vista(hoje, "A data não pode ser futura.", q.AddMinutes(30)), Vista(hoje, "A data não pode ser futura.", q.AddMinutes(-30))]);

        var linhas = await a.Banco().Set<RecusaDoDia>().AsNoTracking().OrderBy(r => r.Dia).ToListAsync();
        linhas.Should().HaveCount(2);
        linhas[1].Contagem.Should().Be(3);
        linhas[1].PrimeiraVez.Should().Be(q.AddMinutes(-30));
        linhas[1].UltimaVez.Should().Be(q.AddMinutes(30));
        linhas[1].Tela.Should().Be("/recepcao/agenda");
        linhas[1].Perfil.Should().Be("Recepção");
    }

    [FatoComBanco]
    public async Task Varios_gravadores_ao_mesmo_tempo_nao_perdem_contagem()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 5));
        a.Usuario.Entrar("Tarefa de fundo fictícia", []);
        var v = Vista(a.Relogio.Hoje, "Informe o valor.", a.Relogio.Agora.AddHours(-1)) with { Vezes = 2 };

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Recusas(a).SomarAsync([v])));

        (await a.Banco().Set<RecusaDoDia>().AsNoTracking().SingleAsync()).Contagem.Should().Be(8);
    }

    [FatoComBanco]
    public async Task A_lista_traz_o_total_por_dia_as_mais_frequentes_primeiro_e_so_o_master_le()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 5));
        a.Usuario.Entrar("Tarefa de fundo fictícia", []);
        var hoje = a.Relogio.Hoje;
        var q = a.Relogio.Agora.AddHours(-2);
        await Recusas(a).SomarAsync([
            Vista(hoje, "Informe o valor.", q) with { Vezes = 2 }, Vista(hoje, "A data não pode ser futura.", q) with { Vezes = 5 },
            Vista(hoje.AddDays(-2), "Informe o valor.", q.AddDays(-2), "Médico"), Vista(hoje.AddDays(-9), "Antiga.", q.AddDays(-9)),
        ]);

        var ler = () => Recusas(a).ListarAsync(7);
        await ler.Should().ThrowAsync<UnauthorizedAccessException>("só o Master lê as recusas");

        a.Usuario.Entrar("Marta Master Fictícia", SoASituacao);
        var lista = await Recusas(a).ListarAsync(7);
        lista.Dias.Should().Equal(new RecusasNoDia(hoje, 7, 2), new RecusasNoDia(hoje.AddDays(-2), 1, 1));
        lista.Recusas.Select(r => (r.Dia, r.Frase, r.Vezes)).Should().Equal(
            (hoje, "A data não pode ser futura.", 5L), (hoje, "Informe o valor.", 2L), (hoje.AddDays(-2), "Informe o valor.", 1L));
        lista.Recusas[2].Perfil.Should().Be("Médico");
        (await Recusas(a).ListarAsync(30)).Dias.Should().HaveCount(3, "com 30 dias a de 9 dias atrás entra");
    }

    private sealed class Ouvido(List<RecusaOuvida> lista) : IOuvidoDasRecusas
    {
        public void Ouvir(RecusaOuvida recusa) => lista.Add(recusa);
    }
}
