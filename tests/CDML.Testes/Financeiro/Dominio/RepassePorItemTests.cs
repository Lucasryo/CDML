using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// v120: a regra do convênio sem guia por tipo de atendimento, cada item do recibo com a sua regra (o que não tem não segura os
/// outros) e a sessão de pacote na tabela do convênio. Dados inventados.
/// </summary>
public class RepassePorItemTests
{
    private static readonly Autor Renata = new(Guid.NewGuid(), "Renata Gestora");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly Guid Assistencia = Guid.NewGuid();
    private static readonly Guid Ultrassom = Guid.NewGuid();
    private static readonly Guid Recibo = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 10, 5);
    private static readonly DateOnly Fim = new(2026, 10, 31);

    private static RegraDeRepasse Regra(decimal valor, TipoDeRepasse tipo = TipoDeRepasse.ValorFixo, Guid? convenio = null, Guid? tipoDeAtendimento = null,
        string? codigo = null, TipoDeAgendamento? natureza = null) =>
        RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, convenio, codigo, codigo is null && tipoDeAtendimento is null ? null : "Exemplo", tipo, valor,
            BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), convenio is null ? OrigemDaRegra.Particular : OrigemDaRegra.Convenio, natureza, CalculoDoParticular.Liquido,
            tipoDeAtendimento), Renata, Agora);

    private static ItemDaProducaoParticular Exame(decimal valor = 200m) => new("consulta", TipoDeAgendamento.Exame, null, "Exame", 1, valor, Ultrassom);

    private static ItemDaProducaoParticular Curativo(decimal valor = 50m) => new("abc", null, "90000025", "Curativo", 1, valor);

    private static ProducaoParticular Producao(Guid? tabela, decimal cobrado, params ItemDaProducaoParticular[] itens) =>
        new(Guid.NewGuid(), Recibo, "2026/1", "Paciente Fictício", Dia, Dia, cobrado, 0m, itens, TabelaDoConvenioId: tabela);

    private static (IReadOnlyList<LinhaDaProducao> Linhas, IReadOnlyList<ParticularForaDoRepasse> DeFora) Calcular(ProducaoParticular p, params RegraDeRepasse[] regras) =>
        MotorDoRepasseParticular.Calcular(Profissional, [p], [], regras, Fim);

    [Fact]
    public void A_regra_do_convenio_por_tipo_vale_so_no_atendimento_da_tabela_dele_e_nunca_em_guia()
    {
        var particular = Regra(90m, tipoDeAtendimento: Ultrassom);
        var daAssistencia = Regra(70m, convenio: Assistencia, tipoDeAtendimento: Ultrassom);

        Calcular(Producao(null, 200m, Exame()), particular, daAssistencia).Linhas.Should().ContainSingle().Which.Valor.Should().Be(90m);
        var naTabela = Calcular(Producao(Assistencia, 150m, Exame(150m)), particular, daAssistencia).Linhas.Should().ContainSingle().Subject;
        (naTabela.Valor, naTabela.Regra).Should().Be((70m, daAssistencia.EmFraseNaTabelaDoConvenio()));

        daAssistencia.Alcanca(Assistencia, "40304361").Should().BeFalse("guia não tem tipo de atendimento");
        Regra(20m, convenio: Assistencia, natureza: TipoDeAgendamento.Exame).Alcanca(Assistencia, "40304361").Should().BeFalse();
        daAssistencia.EmFrase().Should().Be(daAssistencia.EmFraseNaTabelaDoConvenio());
    }

    [Fact]
    public void O_item_sem_regra_fica_de_fora_sozinho_e_cai_na_geral_quando_ha()
    {
        var doExame = Regra(70m, tipoDeAtendimento: Ultrassom);

        var (linhas, deFora) = Calcular(Producao(null, 250m, Exame(), Curativo()), doExame);
        linhas.Should().ContainSingle().Which.ChaveDeOrigem.Should().EndWith(":consulta");
        deFora.Should().ContainSingle().Which.Should().Match<ParticularForaDoRepasse>(f => f.Valor == 50m && f.ItemSemRegra == "Curativo" && f.Motivo == MotivoDoParticularDeFora.SemRegra);

        var comGeral = Calcular(Producao(null, 250m, Exame(), Curativo()), doExame, Regra(10m, TipoDeRepasse.Percentual));
        comGeral.Linhas.Select(l => l.Valor).Should().Equal(70m, 5m);
        comGeral.DeFora.Should().BeEmpty();
    }

    [Fact]
    public void O_recibo_repassado_em_parte_volta_so_com_o_que_faltava_e_o_repassado_inteiro_nao_volta()
    {
        var regras = new[] { Regra(70m, tipoDeAtendimento: Ultrassom), Regra(50m, TipoDeRepasse.Percentual, codigo: "90000025") };
        var emParte = Producao(null, 250m, Exame(), Curativo()) with { ItensJaRepassados = new Dictionary<string, decimal> { ["consulta"] = 200m } };
        var falta = Calcular(emParte, regras).Linhas.Should().ContainSingle().Subject;
        (falta.ValorBase, falta.Valor).Should().Be((50m, 25m));

        // Item acrescentado depois de o recibo já ter sido todo repassado: não há dinheiro sobrando, nem linha nem aviso.
        var inteiro = Producao(null, 200m, Exame(150m), Curativo()) with { ItensJaRepassados = new Dictionary<string, decimal> { ["consulta"] = 200m } };
        var depois = Calcular(inteiro, regras);
        depois.Linhas.Should().BeEmpty();
        depois.DeFora.Should().BeEmpty();
    }

    [Fact]
    public void A_sessao_de_pacote_usa_a_regra_da_tabela_do_atendimento()
    {
        RegraDeRepasse[] regras = [Regra(40m, natureza: TipoDeAgendamento.Retorno), Regra(25m, convenio: Assistencia, natureza: TipoDeAgendamento.Retorno)];
        SessaoDePacoteNaProducao Sessao(Guid? tabela) => new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", Dia, "Retornos", null, TipoDeAgendamento.Retorno, 100m,
            TabelaDoConvenioId: tabela);

        var (linhas, _) = MotorDoRepasseParticular.Calcular(Profissional, [], [Sessao(null), Sessao(Assistencia)], regras, Fim);
        linhas.Select(l => l.Valor).Should().BeEquivalentTo([40m, 25m]);
    }
}
