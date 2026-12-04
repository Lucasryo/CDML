using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Gestao;
using CDML.Aplicacao.Situacao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Situacao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Situacao;

/// <summary>
/// v113, caixa de erros num PostgreSQL de verdade (o caminho da clínica: tabela ErrosDoSistema, índice único da assinatura e a
/// marca de versão da linha). A mesma assinatura é sempre UMA linha com a soma, também com vários gravadores ao mesmo tempo;
/// o resolvido que volta reabre; quem não tem a permissão não lê nem resolve. Dados fictícios.
/// </summary>
public class CaixaDeErrosNoBancoTests
{
    private static readonly string[] SoASituacao = [PermissoesDaGestao.VerSituacao];

    private static ErroVisto Visto(char letra, long vezes, DateTimeOffset quando, string tela = "/recepcao") =>
        new(new string(letra, 64), "InvalidOperationException", "ServicoFicticio.FazerAsync", "CDML.Aplicacao.Ficticio.ServicoFicticio.FazerAsync", tela, "1.0.0+abc1234", vezes, quando, quando);

    /// <summary>O serviço como o gravador de fundo o usa: um escopo novo (uma conexão) a cada vez.</summary>
    private static ServicoDaCaixaDeErros Caixa(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    [FatoComBanco]
    public async Task A_mesma_assinatura_e_uma_linha_so_com_a_soma_e_a_ultima_tela()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 4));
        a.Usuario.Entrar("Tarefa de fundo fictícia", []);   // somar é do sistema: não pede permissão
        var antes = a.Relogio.Agora.AddHours(-2);

        await Caixa(a).SomarAsync([Visto('a', 3, antes), Visto('b', 1, antes)]);
        await Caixa(a).SomarAsync([Visto('a', 4, antes.AddMinutes(10), "/recepcao/caixa")]);

        var linhas = await a.Banco().Set<ErroDoSistema>().AsNoTracking().OrderBy(e => e.Assinatura).ToListAsync();
        linhas.Should().HaveCount(2, "uma linha por assinatura, não uma por vez");
        linhas[0].Contagem.Should().Be(7);
        linhas[0].PrimeiraVez.Should().Be(antes);
        linhas[0].UltimaVez.Should().Be(antes.AddMinutes(10));
        linhas[0].Tela.Should().Be("/recepcao/caixa", "fica a tela da última vez");
        linhas[1].Contagem.Should().Be(1);
    }

    [FatoComBanco]
    public async Task Varios_gravadores_ao_mesmo_tempo_gravam_uma_linha_e_nao_perdem_contagem()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 4));
        a.Usuario.Entrar("Tarefa de fundo fictícia", []);
        var quando = a.Relogio.Agora.AddHours(-1);
        // Cada um num escopo próprio (uma conexão cada), como dois servidores no ar na troca de versão. O que se espera (ainda NÃO
        // rodado, nem a prova negativa de tirar a marca de versão): sem o índice único ficariam várias linhas; sem a marca de versão
        // e a nova tentativa, a contagem sairia menor ou uma chamada lançaria. Se o banco enfileirar as quatro, o teste passa sem
        // exercitar a repetição: ele não mascara, mas também não a prova sozinho.
        var gravadores = Enumerable.Range(0, 4).Select(_ => Caixa(a)).ToList();

        await Task.WhenAll(gravadores.Select(g => g.SomarAsync([Visto('c', 2, quando)])));
        await Task.WhenAll(gravadores.Select(_ => Caixa(a).SomarAsync([Visto('c', 1, quando.AddMinutes(1))])));

        var linha = await a.Banco().Set<ErroDoSistema>().AsNoTracking().SingleAsync();
        linha.Contagem.Should().Be(12, "quatro vezes 2 e quatro vezes 1, sem perder nenhuma");
    }

    [FatoComBanco]
    public async Task Resolver_deixa_trilha_e_o_erro_que_volta_reabre()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 4));
        a.Usuario.Entrar("Marta Master Fictícia", SoASituacao);
        await Caixa(a).SomarAsync([Visto('d', 2, a.Relogio.Agora.AddHours(-3))]);
        var id = (await Caixa(a).ListarAsync(false)).Erros.Should().ContainSingle().Subject.Id;

        (await Caixa(a).ResolverAsync(id)).Sucesso.Should().BeTrue();
        (await Caixa(a).ResolverAsync(id)).Sucesso.Should().BeTrue("a segunda aba não quebra: já estava resolvido");

        var aberta = await Caixa(a).ListarAsync(false);
        aberta.Abertos.Should().Be(0);
        aberta.Resolvidos.Should().Be(1);
        aberta.Erros.Should().BeEmpty("resolvido sai da lista dos abertos");
        var comResolvidos = (await Caixa(a).ListarAsync(true)).Erros.Should().ContainSingle().Subject;
        comResolvidos.ResolvidoPor.Should().Be("Marta Master Fictícia");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().CountAsync(r => r.Acao == "sistema.erro-resolvido" && r.EntidadeId == id))
            .Should().Be(1, "uma trilha só, mesmo com dois cliques");

        // O erro acontece de novo, depois de resolvido: reabre sozinho.
        await Caixa(a).SomarAsync([Visto('d', 1, a.Relogio.Agora.AddMinutes(5))]);
        var reaberto = (await Caixa(a).ListarAsync(false)).Erros.Should().ContainSingle().Subject;
        reaberto.Vezes.Should().Be(3);
        reaberto.Reaberturas.Should().Be(1);
        reaberto.ResolvidoEm.Should().BeNull();
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_nao_le_nem_resolve_e_a_lista_vem_da_mais_recente()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 12, 4));
        var base0 = a.Relogio.Agora.AddHours(-5);
        await Caixa(a).SomarAsync([Visto('e', 1, base0), Visto('f', 1, base0.AddHours(1)), Visto('g', 1, base0.AddHours(2))]);

        a.Usuario.Entrar("Gerente Fictícia", UsuarioFalso.TodasAsPermissoes);   // tudo do financeiro, menos a situação do sistema
        await FluentActions.Awaiting(() => Caixa(a).ListarAsync(false)).Should().ThrowAsync<UnauthorizedAccessException>();
        var qualquer = await a.Banco().Set<ErroDoSistema>().AsNoTracking().Select(e => e.Id).FirstAsync();
        (await Caixa(a).ResolverAsync(qualquer)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<ErroDoSistema>().AsNoTracking().CountAsync(e => e.ResolvidoEm != null)).Should().Be(0, "a recusa não gravou nada");

        a.Usuario.Entrar("Marta Master Fictícia", SoASituacao);
        var lista = await Caixa(a).ListarAsync(false);
        lista.Abertos.Should().Be(3);
        lista.Erros.Select(e => e.UltimaVez).Should().BeInDescendingOrder();
        (await Caixa(a).ResolverAsync(Guid.NewGuid())).Sucesso.Should().BeFalse("erro que não existe: a frase diz para recarregar");
    }
}
