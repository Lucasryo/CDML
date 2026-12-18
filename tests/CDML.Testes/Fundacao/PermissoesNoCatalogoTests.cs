using System.Reflection;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using FluentAssertions;

namespace CDML.Testes.Fundacao;

/// <summary>
/// Permissão que o serviço confere e o catálogo não conhece é permissão que o gestor não consegue dar:
/// a função existe e ninguém além do Gestor a alcança. Achado na integração da etapa 1.
/// </summary>
public class PermissoesNoCatalogoTests
{
    private static readonly CatalogoDePermissoes Catalogo = new(CatalogoDePermissoes.AssembliesDoSistema()
        .Concat([typeof(PermissoesDoFinanceiro).Assembly, typeof(PermissoesDoAcesso).Assembly]).Distinct());

    public static IEnumerable<object[]> ClassesDePermissao() =>
    [
        [typeof(PermissoesDoFinanceiro)],
        [typeof(PermissoesDoAcesso)],
        [typeof(PermissoesDaRecepcao)],
        [typeof(PermissoesDoParticular)],
        [typeof(PermissoesDasPendencias)],
        [typeof(CDML.Aplicacao.Gestao.PermissoesDaGestao)],
    ];

    [Theory]
    [MemberData(nameof(ClassesDePermissao))]
    public void Toda_constante_de_permissao_esta_no_catalogo(Type classe)
    {
        var codigos = classe.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(c => c.IsLiteral && c.FieldType == typeof(string))
            .Select(c => (string)c.GetRawConstantValue()!)
            .ToList();

        codigos.Should().NotBeEmpty();
        codigos.Where(c => !Catalogo.Existe(c)).Should().BeEmpty("cada constante precisa de [Permissao] para o gestor poder concedê-la");
    }

    [Fact]
    public void Perfis_de_partida_do_financeiro_vem_dos_atributos()
    {
        PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"].Should().Contain([PermissoesDoFinanceiro.Pagar, PermissoesDoFinanceiro.Conciliar])
            .And.NotContain([PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.ReabrirMes]);
        PermissoesDoFinanceiro.SugestaoPorPerfil.Keys.Should().BeEquivalentTo(["Gestor", "Financeiro"], "Financeiro e Faturamento são um perfil só (15/11/2026)");
        PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"].Should().NotContain(PermissoesDoFinanceiro.Configurar, "configurar o financeiro é da gerência");
    }

    [Fact]
    public void Especialidades_e_tipos_a_gerencia_configura_e_a_recepcao_nao_nasce_com_isso()
    {
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema());
        var configurar = catalogo.Todas.Single(p => p.Codigo == CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar);
        (configurar.PerfisDePartida, configurar.HerdaDe).Should().Be((PerfilDePartida.Gerente, (string?)null),
            "\"gerência configura\" (16/11/2026): não herda de Agenda › configurar, para a recepção não recebê-la na partida");
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, catalogo).Should().Contain(configurar.Codigo);
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, catalogo).Should().NotContain(configurar.Codigo)
            .And.Contain(PermissoesDaRecepcao.ConfigurarAgenda, "a grade, os bloqueios e as salas continuam com a recepção");
    }

    [Fact]
    public void Resultado_e_producao_da_gestao_nascem_so_com_o_gerente()
    {
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema());
        foreach (var codigo in new[] { CDML.Aplicacao.Gestao.PermissoesDaGestao.VerResultado, CDML.Aplicacao.Gestao.PermissoesDaGestao.VerProducao })
        {
            catalogo.Todas.Single(p => p.Codigo == codigo).PerfisDePartida.Should().Be(PerfilDePartida.Gerente, "v122: só Master e Gerente veem a gestão");
            PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, catalogo).Should().Contain(codigo);
            foreach (var outro in new[] { PerfilDePartida.Recepcao, PerfilDePartida.Profissional, PerfilDePartida.Financeiro })
                PerfisDoSistema.PermissoesDePartida(outro, catalogo).Should().NotContain(codigo, $"{outro} não nasce vendo a gestão");
        }
    }

    [Fact]
    public void Recepcao_nasce_com_o_balcao_o_profissional_so_com_a_propria_agenda_e_o_gerente_com_tudo()
    {
        var porCodigo = typeof(PermissoesDaRecepcao).GetFields(BindingFlags.Public | BindingFlags.Static)
            .ToDictionary(f => (string)f.GetRawConstantValue()!, f => f.GetCustomAttribute<PermissaoAttribute>()!.PerfisDePartida);
        porCodigo.Where(p => p.Value.HasFlag(PerfilDePartida.Recepcao)).Select(p => p.Key).Should().BeEquivalentTo(
            [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.ImprimirFicha, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada, PermissoesDaRecepcao.ConfigurarAgenda,
                PermissoesDaRecepcao.Chamar, PermissoesDaRecepcao.VerPainel,
                PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
                PermissoesDaRecepcao.ListaDeEspera, PermissoesDaRecepcao.AutorizacaoPrevia,
                PermissoesDaRecepcao.RegistrarPresencaDoProfissional, PermissoesDaRecepcao.RegistrarImprevisto, PermissoesDaRecepcao.ResolverEmLote,
                PermissoesDaRecepcao.CorrigirProfissionalOuPaciente],
            "o balcão (dono, 15/11/2026): receber e abrir/fechar o próprio caixa; desde 07/12/2026 (v117) a recepcionista não muda valor: "
            + "desconto, valor fora da tabela e ajuste do valor são do Gerente e do Master. A mesa da secretária (presença, imprevisto, lote) é o dia da recepção; corrigir o profissional ou o paciente lançado errado, no mesmo dia e com motivo (v118, A1), é de quem lançou; imprimir a ficha cadastral do paciente é do balcão (v120, issue #10)");
        porCodigo.Where(p => p.Value.HasFlag(PerfilDePartida.Profissional)).Select(p => p.Key).Should().BeEquivalentTo(
            [PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar], "o profissional vê a própria agenda e chama os próprios pacientes");
        porCodigo.Where(p => p.Value.HasFlag(PerfilDePartida.PainelDeChamada)).Select(p => p.Key).Should().Equal(PermissoesDaRecepcao.VerPainel);
        porCodigo.Values.Should().OnlyContain(p => p.HasFlag(PerfilDePartida.Gerente));
        porCodigo.Where(p => p.Value == PerfilDePartida.Gerente).Select(p => p.Key).Should().BeEquivalentTo(
            [PermissoesDaRecepcao.MesclarPacientes, PermissoesDaRecepcao.LiberarTravaDeConsulta, PermissoesDaRecepcao.CorrigirAtendimento,
                PermissoesDaRecepcao.CorrigirSituacao, PermissoesDaRecepcao.MarcarAtendidoForaDoSistema, PermissoesDaRecepcao.DesfazerAtendido,
                PermissoesDaRecepcao.TrocarFormaDoAtendimento, PermissoesDaRecepcao.DarDesconto, PermissoesDaRecepcao.CobrarForaDaTabela,
                PermissoesDaRecepcao.AjustarValorDoAtendimento],
            "mudar valor (v117), mesclar cadastros, liberar a trava de consulta e corrigir atendimento (v111; v114, separada em quatro) nascem só com o Gerente");
        porCodigo.Values.Should().NotContain(p => p.HasFlag(PerfilDePartida.Financeiro));
    }
}
