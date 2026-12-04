using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Dominio.Recursos;
using FluentAssertions;
using Con = CDML.Aplicacao.Consultorio.PermissoesDoConsultorio;
using Fat = CDML.Aplicacao.Faturamento.PermissoesDoFaturamento;
using Fin = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111, "Agora": as regras do cartão, em tabela. Cada regra tem a frase, o botão e o endereço; a ordem é a da urgência; no
/// máximo 3; só entra o que a pessoa pode resolver (permissão) e o que a clínica deixou ligado (recurso). Quinta, 12/11/2026.
/// </summary>
public class RegrasDoAgoraTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly IReadOnlySet<string> NadaDesligado = new HashSet<string>();
    private static readonly Guid Ag = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static FatosDoAgora Fatos() => new(Hoje, Hoje.AddDays(1));

    private static FatosDoAgora Tudo() => Fatos() with
    {
        Atrasados = [new AtrasoNoAgora("Dra. Ana Exemplo", 25)], ChegaramSemPagar = 2, PrimeiroSemPagar = Ag, PedidosDoPortal = 1, MinutosDoPedidoMaisAntigo = 185,
        AmanhaSemConfirmar = 4, AtendidosSemConta = 3, GuiasPendentes = 2, Esperando = 2, EvolucoesSemFinalizar = 1, EvolucoesSoDeOntem = true, EvolucaoMaisAntiga = Ag,
    };

    private static bool Todas(string _) => true;

    public static TheoryData<InicioDoAgora, string, string, string, string> Tabela() => new()
    {
        { InicioDoAgora.Recepcao, RegrasDoAgora.ProfissionalAtrasado, "Dra. Ana Exemplo: 25 min de atraso", "Avisar os próximos", "recepcao/mesa" },
        { InicioDoAgora.Recepcao, RegrasDoAgora.ChegaramSemPagar, "2 pacientes chegaram e ainda não pagaram", "Receber", $"recepcao?ag={Ag}" },
        { InicioDoAgora.Recepcao, RegrasDoAgora.PedidosDoPortal, "1 pedido do portal esperando há 3 h", "Responder", "recepcao/pedidos-do-portal" },
        { InicioDoAgora.Recepcao, RegrasDoAgora.AmanhaSemConfirmar, "4 pacientes de amanhã sem confirmação", "Confirmar", "recepcao/agenda?dia=2026-11-13" },
        { InicioDoAgora.Gestao, RegrasDoAgora.AtendidosSemConta, "3 atendidos sem conta", "Ver", "receber" },
        { InicioDoAgora.Gestao, RegrasDoAgora.GuiasPendentes, "2 guias pendentes", "Resolver", "faturamento/atendimentos-sem-guia" },
        { InicioDoAgora.Consultorio, RegrasDoAgora.PacientesEsperando, "2 pacientes esperando", "Chamar próximo", "consultorio" },
        { InicioDoAgora.Consultorio, RegrasDoAgora.EvolucoesSemFinalizar, "1 evolução de ontem sem finalizar", "Finalizar", $"consultorio/atendimento/{Ag}" },
    };

    [Theory]
    [MemberData(nameof(Tabela))]
    public void Cada_regra_diz_a_frase_o_botao_e_para_onde_leva(InicioDoAgora inicio, string chave, string frase, string acao, string href)
    {
        var regra = RegrasDoAgora.Todas.Single(r => r.Chave == chave);
        regra.Inicio.Should().Be(inicio);
        var item = regra.Avaliar(Tudo())!;
        (item.Chave, item.Frase, item.Acao, item.Href, item.Prioridade).Should().Be((chave, frase, acao, href, regra.Prioridade));
        item.PorQue.Should().NotBeNullOrWhiteSpace("todo item diz por que apareceu");
        regra.Avaliar(Fatos()).Should().BeNull("sem pendência, a regra não diz nada");
    }

    [Fact]
    public void As_frases_no_singular_e_com_mais_de_um_atrasado()
    {
        string Frase(string chave, FatosDoAgora f) => RegrasDoAgora.Todas.Single(r => r.Chave == chave).Avaliar(f)!.Frase;
        Frase(RegrasDoAgora.ChegaramSemPagar, Fatos() with { ChegaramSemPagar = 1 }).Should().Be("1 paciente chegou e ainda não pagou");
        Frase(RegrasDoAgora.AmanhaSemConfirmar, new FatosDoAgora(new DateOnly(2026, 11, 13), new DateOnly(2026, 11, 16)) { AmanhaSemConfirmar = 1 })
            .Should().Be("1 paciente de segunda-feira sem confirmação", "na sexta, o próximo dia de atendimento é a segunda");
        Frase(RegrasDoAgora.PedidosDoPortal, Fatos() with { PedidosDoPortal = 2, MinutosDoPedidoMaisAntigo = 40 }).Should().Be("2 pedidos do portal esperando há 40 min");
        Frase(RegrasDoAgora.ProfissionalAtrasado, Fatos() with { Atrasados = [new("Dra. Ana Exemplo", 25), new("Dr. Bruno Exemplo", 40)] })
            .Should().Be("2 profissionais com atraso (o maior: Dr. Bruno Exemplo, 40 min)");
        Frase(RegrasDoAgora.EvolucoesSemFinalizar, Fatos() with { EvolucoesSemFinalizar = 3 }).Should().Be("3 evoluções de dias anteriores sem finalizar");
        Frase(RegrasDoAgora.GuiasPendentes, Fatos() with { GuiasPendentes = 1 }).Should().Be("1 guia pendente");
        Frase(RegrasDoAgora.AtendidosSemConta, Fatos() with { AtendidosSemConta = 1 }).Should().Be("1 atendido sem conta");
        RegrasDoAgora.Todas.Single(r => r.Chave == RegrasDoAgora.ChegaramSemPagar).Avaliar(Fatos() with { ChegaramSemPagar = 1 })!.Href.Should().Be("recepcao");
    }

    [Theory]
    [InlineData(0, "menos de 1 min")]
    [InlineData(59, "59 min")]
    [InlineData(60, "1 h")]
    [InlineData(185, "3 h")]
    [InlineData(47 * 60 + 59, "47 h")]
    [InlineData(48 * 60, "2 dias")]
    public void A_espera_em_minutos_horas_ou_dias(int minutos, string texto) => RegrasDoAgora.Espera(minutos).Should().Be(texto);

    [Fact]
    public void So_as_3_mais_urgentes_na_ordem_e_o_resto_vira_contagem()
    {
        var agora = RegrasDoAgora.Escolher(InicioDoAgora.Recepcao, Tudo(), Todas, NadaDesligado);
        agora.Mostra.Should().BeTrue();
        agora.Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.ProfissionalAtrasado, RegrasDoAgora.ChegaramSemPagar, RegrasDoAgora.PedidosDoPortal);
        agora.Outras.Should().Be(1, "a confirmação de amanhã ficou de fora das 3");

        // Resolvido o mais urgente, o seguinte sobe e nada sobra de fora.
        var depois = RegrasDoAgora.Escolher(InicioDoAgora.Recepcao, Tudo() with { Atrasados = [] }, Todas, NadaDesligado);
        depois.Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.ChegaramSemPagar, RegrasDoAgora.PedidosDoPortal, RegrasDoAgora.AmanhaSemConfirmar);
        depois.Outras.Should().Be(0);
    }

    [Fact]
    public void Cada_inicio_so_tem_as_regras_dele()
    {
        RegrasDoAgora.Escolher(InicioDoAgora.Gestao, Tudo(), Todas, NadaDesligado).Itens.Select(i => i.Chave)
            .Should().Equal(RegrasDoAgora.AtendidosSemConta, RegrasDoAgora.GuiasPendentes);
        var medico = RegrasDoAgora.Escolher(InicioDoAgora.Consultorio, Tudo(), Todas, NadaDesligado);
        medico.Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.PacientesEsperando, RegrasDoAgora.EvolucoesSemFinalizar);
        medico.Itens[0].NaTela.Should().BeTrue("chamar o próximo é da própria tela do Meu dia");
    }

    [Fact]
    public void Sem_pendencia_o_cartao_aparece_vazio_e_sem_regra_que_valha_nao_aparece()
    {
        var emDia = RegrasDoAgora.Escolher(InicioDoAgora.Recepcao, Fatos(), Todas, NadaDesligado);
        (emDia.Mostra, emDia.Itens.Count, emDia.Outras).Should().Be((true, 0, 0));

        var semNada = RegrasDoAgora.Escolher(InicioDoAgora.Recepcao, Tudo(), _ => false, NadaDesligado);
        (semNada.Mostra, semNada.Itens.Count).Should().Be((false, 0), "quem não pode resolver nada não vê o cartão");
    }

    [Fact]
    public void A_permissao_de_cada_regra_decide_o_que_a_pessoa_ve()
    {
        // Vê a recepção e agenda, mas não recebe no balcão nem registra imprevisto: só o portal e a confirmação.
        string[] daAgenda = [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.Agendar];
        RegrasDoAgora.Escolher(InicioDoAgora.Recepcao, Tudo(), daAgenda.Contains, NadaDesligado).Itens.Select(i => i.Chave)
            .Should().Equal(RegrasDoAgora.PedidosDoPortal, RegrasDoAgora.AmanhaSemConfirmar);

        // Receber sem ver a recepção não basta: a regra pede as duas.
        RegrasDoAgora.Escolher(InicioDoAgora.Recepcao, Tudo(), p => p == PermissoesDaRecepcao.ReceberNoBalcao, NadaDesligado).Mostra.Should().BeFalse();

        // A recepção no Início do financeiro não vê conta nem guia; quem só fatura vê só a guia.
        RegrasDoAgora.Escolher(InicioDoAgora.Gestao, Tudo(), daAgenda.Contains, NadaDesligado).Mostra.Should().BeFalse();
        RegrasDoAgora.Escolher(InicioDoAgora.Gestao, Tudo(), p => p == Fat.Ver, NadaDesligado).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.GuiasPendentes);
        RegrasDoAgora.Escolher(InicioDoAgora.Gestao, Tudo(), p => p == Fin.Ver, NadaDesligado).Itens.Select(i => i.Chave).Should().Equal(RegrasDoAgora.AtendidosSemConta);
        RegrasDoAgora.Escolher(InicioDoAgora.Consultorio, Tudo(), p => p == Con.VerTodos, NadaDesligado).Mostra.Should().BeFalse("quem só vê o consultório não atende");
    }

    [Fact]
    public void O_recurso_desligado_da_area_tira_a_regra_dela()
    {
        var semPortal = new HashSet<string> { CatalogoDeRecursos.PedidoPeloPortal };
        RegrasDoAgora.Escolher(InicioDoAgora.Recepcao, Tudo(), Todas, semPortal).Itens.Select(i => i.Chave)
            .Should().Equal(RegrasDoAgora.ProfissionalAtrasado, RegrasDoAgora.ChegaramSemPagar, RegrasDoAgora.AmanhaSemConfirmar);

        var semGuias = new HashSet<string> { CatalogoDeRecursos.Guias, CatalogoDeRecursos.ContasAReceber };
        RegrasDoAgora.Escolher(InicioDoAgora.Gestao, Tudo(), Todas, semGuias).Mostra.Should().BeFalse();
    }

    [Fact]
    public void Toda_regra_tem_chave_unica_permissao_e_recurso_do_catalogo()
    {
        RegrasDoAgora.Todas.Select(r => r.Chave).Should().OnlyHaveUniqueItems();
        RegrasDoAgora.Todas.Should().OnlyContain(r => r.Permissoes.Count > 0, "nenhuma regra vale sem permissão");
        RegrasDoAgora.Todas.Should().OnlyContain(r => CatalogoDeRecursos.Achar(r.Recurso) != null, "o recurso de cada regra existe em Configuração › Recursos");
        new RecursosDaRecepcaoAgora().Recursos.Should().OnlyContain(d => CatalogoDeRecursos.ChaveValida(d.Chave) && d.NovoDesde == "v111" && d.LigadoPorPadrao && d.Area == "Recepção");
    }
}
