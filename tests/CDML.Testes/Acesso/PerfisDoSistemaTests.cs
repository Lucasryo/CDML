using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using FluentAssertions;

namespace CDML.Testes.Acesso;

/// <summary>
/// A classificação das permissões (operação × administração) e o que cada perfil de partida recebe. Sem banco: é a regra
/// pura que a preparação do acesso, a tela de acessos e a prévia "ver como" usam.
/// </summary>
public class PerfisDoSistemaTests
{
    private static readonly CatalogoDePermissoes Catalogo = new(CatalogoDePermissoes.AssembliesDoSistema()
        .Concat([typeof(PerfisDoSistema).Assembly, typeof(Perfil).Assembly]).Distinct());

    /// <summary>Um módulo que ainda vai chegar: nada nele é declarado para o Gerente, e ele o recebe assim mesmo.</summary>
    public static class PermissoesDeModuloNovo
    {
        [Permissao("Estoque", "ver")]
        public const string Ver = "Estoque.Ver";

        [Permissao("Estoque", "baixar", PerfisDePartida = PerfilDePartida.Recepcao)]
        public const string Baixar = "Estoque.Baixar";
    }

    [Fact]
    public void A_administracao_e_exatamente_esta_lista_e_o_resto_e_operacao()
    {
        // Revisor: permissão nova que for de administração (acessos, integração, configuração da clínica) entra em
        // ClassificacaoDasPermissoes, e esta lista muda junto, no mesmo PR.
        Catalogo.Todas.Where(p => ClassificacaoDasPermissoes.EhAdministracao(p.Codigo)).Select(p => p.Codigo)
            .Should().BeEquivalentTo("Acessos.Gerenciar", "Acessos.VerHistorico", "Financeiro.Configurar", "Cobranca.ConfigurarRegua");
        Catalogo.Todas.Where(p => ClassificacaoDasPermissoes.SoDoMaster(p.Codigo)).Select(p => p.Codigo)
            .Should().BeEquivalentTo("Acessos.Gerenciar", "Acessos.VerHistorico");
        ClassificacaoDasPermissoes.ConfiguracaoSensivel.Should().OnlyContain(c => Catalogo.Existe(c), "a lista não pode citar permissão que não existe");
    }

    [Fact]
    public void Gerente_recebe_toda_a_operacao_e_nada_de_administracao()
    {
        var gerente = PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, Catalogo);

        gerente.Should().BeEquivalentTo(Catalogo.Codigos.Where(c => !ClassificacaoDasPermissoes.EhAdministracao(c)));
        gerente.Should().Contain(["Financeiro.Pagar", "Financeiro.Estornar", "Financeiro.ReabrirMes", "Faturamento.Configurar", "Faturamento.AprovarPerda", "Analise.DefinirMeta"]);
        gerente.Should().NotContain(["Acessos.Gerenciar", "Acessos.VerHistorico", "Financeiro.Configurar", "Cobranca.ConfigurarRegua"]);
    }

    [Fact]
    public void Permissao_de_modulo_novo_chega_ao_Gerente_sem_ser_declarada_para_ele()
    {
        var catalogo = new CatalogoDePermissoes([typeof(PermissoesDeModuloNovo), typeof(PermissoesDoAcesso)]);

        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, catalogo).Should().BeEquivalentTo("Estoque.Ver", "Estoque.Baixar");
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, catalogo).Should().BeEquivalentTo("Estoque.Baixar");
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Profissional, catalogo).Should().BeEmpty();
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Nenhum, catalogo).Should().BeEmpty("perfil criado pela clínica não recebe nada sozinho");
    }

    [Fact]
    public void Administrar_acessos_nao_chega_a_perfil_de_partida_nem_se_declarado()
    {
        var declarada = new PermissaoDeclarada("Acessos.Novo", "Acessos", "Usuários e acessos", "novo", null, PerfilDePartida.Financeiro | PerfilDePartida.Gerente);

        foreach (var (_, partida) in PerfisDoSistema.DePartida)
            PerfisDoSistema.Recebe(partida, declarada).Should().BeFalse($"{partida} não administra acessos");
    }

    [Fact]
    public void Recepcao_e_profissional_nao_recebem_nada_de_dinheiro()
    {
        string[] dinheiro = ["Financeiro.", "Faturamento.", "Cobranca.", "Analise.", "Cadastros.", "Particular."];
        foreach (var partida in new[] { PerfilDePartida.Recepcao, PerfilDePartida.Profissional })
            PerfisDoSistema.PermissoesDePartida(partida, Catalogo).Where(c => dinheiro.Any(d => c.StartsWith(d, StringComparison.Ordinal)))
                .Should().BeEmpty($"{partida} não recebe permissão de finanças (decisão do dono, 15/11/2026; o balcão é permissão da própria recepção)");
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Profissional, Catalogo).Where(c => c is not ("Recepcao.VerPropriaAgenda" or "Recepcao.Chamar"))
            .Should().NotContain(c => c.StartsWith("Recepcao.", StringComparison.Ordinal), "o profissional vê só a própria agenda (e chama os próprios pacientes), não a recepção");
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.PainelDeChamada, Catalogo).Should().Equal(["Recepcao.VerPainel"], "a TV da sala de espera só abre o painel");
    }

    [Fact]
    public void Cada_perfil_tem_a_frase_do_que_ve()
    {
        PerfisDoSistema.DePartida.Select(p => p.Nome).Should().Equal("Gerente", "Financeiro", "Faturamento", "Recepção", "Profissional", "Painel de chamada");
        PerfisDoSistema.OQueVe(PerfilDePartida.Nenhum, todasAsPermissoes: true).Should().Contain("único que administra");
        PerfisDoSistema.OQueVe(PerfilDePartida.Recepcao, false).Should().Contain("Só o valor da cobrança dela");
        PerfisDoSistema.OQueVe(PerfilDePartida.Gerente, false).Should().Contain("Não administra acessos");
        PerfisDoSistema.DePartida.Select(p => PerfisDoSistema.OQueVe(p.Partida, false)).Should().OnlyHaveUniqueItems();
    }
}
