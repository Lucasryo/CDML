using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Recepcao;
using CDML.Testes.Acesso.Apoio;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Acesso;

/// <summary>
/// v114 (dono, 05/12/2026; proposta do Design aprovada): a antiga Recepcao.CorrigirAtendimento vira quatro permissões. Quem tinha a
/// antiga recebe as quatro na partida, sozinho (perfil e pessoa); quem a tinha retirada fica com as quatro retiradas; cada correção
/// recusa sem a sua. Sobre PostgreSQL de verdade, com dados fictícios.
/// Prova negativa: sem o HerdaDe nas quatro, a Recepção da produção (que tem a antiga) não recebe nenhuma e o primeiro teste cai; com
/// o motor ainda pedindo a antiga, quem só tem a nova é recusado e o segundo teste cai.
/// </summary>
public class CorrecoesSeparadasTests
{
    private const string Motivo = "Registrado no papel no dia (fictício)";

    private static readonly string[] Quatro = [P.CorrigirSituacao, P.MarcarAtendidoForaDoSistema, P.DesfazerAtendido, P.TrocarFormaDoAtendimento];

    [Fact]
    public void As_quatro_herdam_da_antiga_e_cada_correcao_pede_a_sua()
    {
        var catalogo = new CatalogoDePermissoes([typeof(PermissoesDaRecepcao)]);
        foreach (var codigo in Quatro)
        {
            var p = catalogo.Achar(codigo)!;
            (p.HerdaDe, p.PerfisDePartida).Should().Be((P.CorrigirAtendimento, PerfilDePartida.Gerente), codigo);
            p.Descricao.Should().NotBeNullOrWhiteSpace("a grade de acessos mostra a frase de cada uma");
        }

        CorrecoesDoGerenteNaLinha.Permissao(TipoDeCorrecao.DesfazerChegada).Should().Be(P.CorrigirSituacao);
        CorrecoesDoGerenteNaLinha.Permissao(TipoDeCorrecao.DesfazerFalta).Should().Be(P.CorrigirSituacao);
        CorrecoesDoGerenteNaLinha.Permissao(TipoDeCorrecao.DesfazerCancelamento).Should().Be(P.CorrigirSituacao);
        CorrecoesDoGerenteNaLinha.Permissao(TipoDeCorrecao.DesfazerRemarcacao).Should().Be(P.CorrigirSituacao);
        CorrecoesDoGerenteNaLinha.Permissao(TipoDeCorrecao.AtendidoForaDoSistema).Should().Be(P.MarcarAtendidoForaDoSistema);
        CorrecoesDoGerenteNaLinha.Permissao(TipoDeCorrecao.DesfazerAtendido).Should().Be(P.DesfazerAtendido);
        CorrecoesDoGerenteNaLinha.Permissao(TipoDeCorrecao.TrocarConvenio).Should().Be(P.TrocarFormaDoAtendimento);
        Enum.GetValues<TipoDeCorrecao>().Select(CorrecoesDoGerenteNaLinha.Permissao).Should().NotContain(P.CorrigirAtendimento, "a antiga não libera mais nada");
    }

    [FatoComPostgres]
    public async Task Quem_tinha_a_antiga_recebe_as_quatro_na_partida_e_quem_a_tinha_retirada_fica_sem_elas()
    {
        await using var ambiente = await AmbienteDeAcesso.CriarAsync();
        var (gestor, _, _) = await ambiente.GestorProntoAsync();
        await ambiente.SerAsync(gestor);
        var recepcao = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Partida == PerfilDePartida.Recepcao));
        var financeiro = await ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Partida == PerfilDePartida.Financeiro));
        await ambiente.UsuariosAsync(s => s.CriarAsync("Joana Recepção Fictícia", "recepcao@clinica.exemplo", recepcao.Id));
        await ambiente.UsuariosAsync(s => s.CriarAsync("Bruno Recepção Fictício", "recepcao2@clinica.exemplo", recepcao.Id));
        await ambiente.UsuariosAsync(s => s.CriarAsync("Carla Financeiro Fictícia", "financeiro@clinica.exemplo", financeiro.Id));

        // A produção de antes da v114: a Recepção com a antiga (o Master a deu), uma pessoa da Recepção com ela retirada, uma do
        // Financeiro com ela a mais; as quatro ainda não existem (nenhum perfil as tem e a partida nunca as viu).
        await ambiente.LerAsync(async b =>
        {
            foreach (var perfil in await b.Set<Perfil>().Where(p => !p.TodasAsPermissoes).ToListAsync())
            {
                var sem = perfil.Permissoes.Where(c => !Quatro.Contains(c)).ToList();
                perfil.DefinirPermissoes(perfil.Partida == PerfilDePartida.Recepcao ? [.. sem, P.CorrigirAtendimento] : sem);
            }

            var bruno = await b.Set<Usuario>().SingleAsync(u => u.Email == "recepcao2@clinica.exemplo");
            bruno.DefinirAcessos(bruno.PerfilId, [], [P.CorrigirAtendimento]);
            var carla = await b.Set<Usuario>().SingleAsync(u => u.Email == "financeiro@clinica.exemplo");
            carla.DefinirAcessos(carla.PerfilId, [P.CorrigirAtendimento], []);
            await b.Database.ExecuteSqlRawAsync("DELETE FROM cdml.acesso_permissoes_conhecidas WHERE \"Codigo\" = ANY({0})", new object[] { Quatro });
            return await b.SaveChangesAsync();
        });

        Task<int> Preparar() => ambiente.ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().PrepararAsync());
        (await Preparar()).Should().Be(4);

        Task<Perfil> Perfil(PerfilDePartida partida) => ambiente.LerAsync(b => b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Partida == partida));
        (await Perfil(PerfilDePartida.Recepcao)).Permissoes.Should().Contain(Quatro, "a Recepção da produção tinha a antiga: recebe as quatro sozinha");
        (await Perfil(PerfilDePartida.Gerente)).Permissoes.Should().Contain(Quatro, "o Gerente é perfil de partida delas");
        (await Perfil(PerfilDePartida.Financeiro)).Permissoes.Should().NotContain(Quatro);
        var bruno = await ambiente.UsuarioAsync("recepcao2@clinica.exemplo");
        bruno.PermissoesRetiradas.Should().Contain(Quatro, "quem tinha a antiga retirada fica com as quatro retiradas");
        (await ambiente.UsuarioAsync("financeiro@clinica.exemplo")).PermissoesExtras.Should().Contain(Quatro, "quem tinha a antiga a mais recebe as quatro a mais");
        (await ambiente.UsuarioAsync("recepcao@clinica.exemplo")).PermissoesRetiradas.Should().BeEmpty();

        // Uma vez só: o Master tira uma da Recepção e a partida seguinte não a devolve.
        await ambiente.LerAsync(async b =>
        {
            var r = await b.Set<Perfil>().SingleAsync(p => p.Partida == PerfilDePartida.Recepcao);
            r.DefinirPermissoes(r.Permissoes.Where(c => c != P.DesfazerAtendido));
            return await b.SaveChangesAsync();
        });
        (await Preparar()).Should().Be(0);
        (await Perfil(PerfilDePartida.Recepcao)).Permissoes.Should().NotContain(P.DesfazerAtendido, "o que o Master tirou continua tirado");
    }

    [FatoComBanco]
    public async Task Cada_correcao_recusa_sem_a_sua_e_a_antiga_sozinha_nao_libera_nada()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await T.MarcarAsync(c, T.Hoje, 9, 0, c.Com);
        var servico = a.Servico<IServicoDoAtendimento>();
        void So(params string[] permissoes) => a.Usuario.Entrar("Gerente Exemplo", [.. T.DaRecepcao, .. permissoes], Guid.NewGuid());
        var atendido = new CorrecaoDoGerente(TipoDeCorrecao.AtendidoForaDoSistema, ag, Motivo);
        var desfazer = new CorrecaoDoGerente(TipoDeCorrecao.DesfazerAtendido, ag, Motivo);

        So(P.CorrigirAtendimento);
        (await servico.CorrigirAsync(atendido)).Motivo.Should().Be(MotivoDaFalha.SemPermissao, "a antiga sozinha não libera mais nada");
        (await servico.CorrigirDiaAsync(c.Profissional, T.Hoje, Motivo)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        So(P.CorrigirSituacao, P.DesfazerAtendido, P.TrocarFormaDoAtendimento);
        (await servico.CorrigirAsync(atendido)).Motivo.Should().Be(MotivoDaFalha.SemPermissao, "marcar atendido pede a sua");
        (await servico.CorrigirDiaAsync(c.Profissional, T.Hoje, Motivo)).Motivo.Should().Be(MotivoDaFalha.SemPermissao, "o dia também");

        So(P.MarcarAtendidoForaDoSistema);
        var r = await servico.CorrigirAsync(atendido);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await servico.CorrigirAsync(desfazer)).Motivo.Should().Be(MotivoDaFalha.SemPermissao, "desfazer o atendido pede a sua");

        So(P.DesfazerAtendido);
        var d = await servico.CorrigirAsync(desfazer);
        d.Sucesso.Should().BeTrue(d.Mensagem);
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag)).Situacao.Should().NotBe(SituacaoDoAgendamento.Atendido);
        (await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.TrocarConvenio, ag, Motivo, null))).Motivo
            .Should().Be(MotivoDaFalha.SemPermissao, "a troca pela correção pede a sua");
    }

    /// <summary>
    /// v114: num banco novo todas as permissões são "novas" e, com as quatro a mais, a linha da trilha passou do teto da coluna (2000) e
    /// travava a partida. A lista longa vira "e mais N"; a curta fica inteira.
    /// </summary>
    [Fact]
    public void A_linha_das_permissoes_novas_cabe_na_trilha_mesmo_com_o_catalogo_inteiro()
    {
        var todas = Enumerable.Range(1, 300).Select(i => $"Area.PermissaoFicticia{i:000}").ToList();

        var linha = PreparacaoDoAcesso.ListaDasNovas(todas);

        linha.Length.Should().BeLessThanOrEqualTo(2000);
        linha.Should().StartWith("Permissões novas (300): Area.PermissaoFicticia001").And.MatchRegex(@"e mais \d+\.$");
        PreparacaoDoAcesso.ListaDasNovas([P.CorrigirSituacao, P.DesfazerAtendido]).Should().Be($"Permissões novas: {P.CorrigirSituacao}, {P.DesfazerAtendido}.");
    }
}
