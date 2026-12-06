using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.AFazer;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Cob = CDML.Aplicacao.Cobranca.PermissoesDaCobranca;
using Rec = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Testes.Recepcao.AFazer;

/// <summary>v115: as regras puras do "A fazer agora" (ordem, chaves, quem vê, adiada e dispensada) e o destino de cada ação. Dados fictícios.</summary>
public class RegrasDoAFazerTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Exemplo");

    private static SugestaoNaTela S(string chave, TipoDeSugestao tipo, int urgencia, decimal? valor = null, DateOnly? data = null, string quem = "Ana Exemplo") =>
        new(chave, tipo, quem, "Por quê fictício.", "Agir", urgencia, data, null, valor);

    [Fact]
    public void A_fila_vai_da_mais_urgente_a_de_mais_dinheiro_e_depois_pela_data()
    {
        var ordem = RegrasDoAFazer.Ordenar(
        [
            S("cobrar:a", TipoDeSugestao.Cobrar, 40, 90m),
            S("cobrar:b", TipoDeSugestao.Cobrar, 40, 350m),
            S("retorno:a", TipoDeSugestao.Retorno, 45, data: Hoje.AddDays(-1)),
            S("vaga:a", TipoDeSugestao.Vaga, 10, data: Hoje),
            S("retorno:b", TipoDeSugestao.Retorno, 45, data: Hoje.AddDays(-5)),
        ]);
        ordem.Select(s => s.Chave).Should().Equal("vaga:a", "cobrar:b", "cobrar:a", "retorno:b", "retorno:a");
    }

    [Fact]
    public void A_urgencia_poe_a_vaga_de_hoje_primeiro_e_a_conta_muito_atrasada_antes_da_recente()
    {
        RegrasDoAFazer.Urgencia(TipoDeSugestao.Vaga, Hoje, Hoje).Should().BeLessThan(RegrasDoAFazer.Urgencia(TipoDeSugestao.Falta, Hoje));
        RegrasDoAFazer.Urgencia(TipoDeSugestao.Vaga, Hoje, Hoje.AddDays(1)).Should().BeGreaterThan(RegrasDoAFazer.Urgencia(TipoDeSugestao.Confirmar, Hoje));
        RegrasDoAFazer.Urgencia(TipoDeSugestao.Cobrar, Hoje, diasDeAtraso: 31).Should().BeLessThan(RegrasDoAFazer.Urgencia(TipoDeSugestao.Cobrar, Hoje, diasDeAtraso: 30));
        RegrasDoAFazer.Urgencia(TipoDeSugestao.Retorno, Hoje, retorno: EstadoDoRetorno.Vencido)
            .Should().BeLessThan(RegrasDoAFazer.Urgencia(TipoDeSugestao.Retorno, Hoje, retorno: EstadoDoRetorno.Vencendo));
    }

    [Fact]
    public void A_chave_e_estavel_e_diz_o_tipo()
    {
        var id = new Guid("00000000-0000-4000-8000-00000000f001");
        RegrasDoAFazer.ChaveDaFalta(id).Should().Be("falta:0000000000004000800000000000f001");
        RegrasDoAFazer.ChaveDaVaga(new VagaPedida(id, Hoje, new TimeOnly(9, 30))).Should().Be("vaga:0000000000004000800000000000f001:20261112:0930");
        RegrasDoAFazer.ChaveDoCobrar(id, Hoje.AddDays(-40), 2).Should().Be("cobrar:0000000000004000800000000000f001:20261003:2");
        RegrasDoAFazer.TipoDa(RegrasDoAFazer.ChaveDoConfirmar(Hoje)).Should().Be(TipoDeSugestao.Confirmar);
        RegrasDoAFazer.TipoDa(RegrasDoAFazer.ChaveDoRetorno(id)).Should().Be(TipoDeSugestao.Retorno);
        RegrasDoAFazer.TipoDa("outra:coisa").Should().BeNull();
        RegrasDoAFazer.TipoDa("falta:").Should().BeNull();
        RegrasDoAFazer.TipoDa(null).Should().BeNull();
    }

    [Fact]
    public void Cada_tipo_vale_so_com_todas_as_permissoes_do_ato_e_o_recurso_ligado()
    {
        var nenhum = new HashSet<string>();
        RegrasDoAFazer.QueValem(p => p is Rec.Ver or Rec.Agendar, nenhum).Should().Equal(TipoDeSugestao.Falta, TipoDeSugestao.Confirmar);
        RegrasDoAFazer.QueValem(p => p == Cob.EnviarManual, nenhum).Should().Equal(TipoDeSugestao.Cobrar);
        RegrasDoAFazer.QueValem(_ => true, new HashSet<string> { CatalogoDeRecursos.ReguaDeCobranca }).Should().NotContain(TipoDeSugestao.Cobrar);
        RegrasDoAFazer.QueValem(_ => true, new HashSet<string> { RecursosDoAFazer.AFazer }).Should().BeEmpty("a fila desligada some inteira");
        RegrasDoAFazer.QueValem(_ => true, nenhum).Should().HaveCount(5);
    }

    [Fact]
    public void A_adiada_sai_ate_o_dia_a_dispensada_sai_de_vez_e_vale_a_decisao_mais_recente()
    {
        var falta = S("falta:a", TipoDeSugestao.Falta, 20);
        var vaga = S("vaga:a", TipoDeSugestao.Vaga, 10);
        var retorno = S("retorno:a", TipoDeSugestao.Retorno, 45);
        var decisoes = new[]
        {
            DecisaoSobreSugestao.Adiar("falta:a", Hoje.AddDays(2), null, Joana, Agora, Hoje),
            DecisaoSobreSugestao.Dispensar("vaga:a", "Já ofereceu por telefone", Joana, Agora),
            DecisaoSobreSugestao.Dispensar("retorno:a", "Engano", Joana, Agora),
            DecisaoSobreSugestao.Reabrir("retorno:a", Joana, Agora.AddMinutes(5)),
            DecisaoSobreSugestao.Dispensar("chave:que-nao-esta-mais", "Resolvido", Joana, Agora),
        };

        var (naFila, deixadas) = RegrasDoAFazer.Separar([falta, vaga, retorno], decisoes, Hoje);
        naFila.Select(s => s.Chave).Should().Equal("retorno:a");
        deixadas.Select(d => (d.Sugestao.Chave, d.Decisao)).Should().BeEquivalentTo([("falta:a", DecisaoDaSugestao.Adiada), ("vaga:a", DecisaoDaSugestao.Dispensada)]);

        var (noDia, _) = RegrasDoAFazer.Separar([falta], decisoes, Hoje.AddDays(2));
        noDia.Should().ContainSingle("no dia marcado, a adiada volta para a fila");
    }

    [Fact]
    public void Adiar_pede_um_dia_depois_de_hoje_e_ate_60_dias_e_dispensar_pede_o_motivo()
    {
        var antes = () => DecisaoSobreSugestao.Adiar("falta:a", Hoje, null, Joana, Agora, Hoje);
        antes.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().Equal("ate");
        var longe = () => DecisaoSobreSugestao.Adiar("falta:a", Hoje.AddDays(61), null, Joana, Agora, Hoje);
        longe.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().Equal("ate");
        var semMotivo = () => DecisaoSobreSugestao.Dispensar("falta:a", " ", Joana, Agora);
        semMotivo.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().Equal("motivo");
        var semChave = () => DecisaoSobreSugestao.Reabrir(" ", Joana, Agora);
        semChave.Should().Throw<RegraVioladaException>();

        var ok = DecisaoSobreSugestao.Adiar("falta:a", Hoje.AddDays(60), "  ligar depois  ", Joana, Agora, Hoje);
        (ok.Decisao, ok.Ate, ok.Motivo, ok.PorNome, ok.PorUsuarioId).Should().Be((DecisaoDaSugestao.Adiada, Hoje.AddDays(60), "ligar depois", "Joana Exemplo", Joana.Id));
    }

    [Fact]
    public void A_acao_abre_o_caminho_que_ja_existe_e_a_vaga_abre_no_proprio_detalhe()
    {
        var paciente = Guid.NewGuid();
        var profissional = Guid.NewGuid();
        var devedor = Guid.NewGuid();
        RotulosDoAFazer.Endereco(new SugestaoNaTela("falta:x", TipoDeSugestao.Falta, "Ana", "-", "Oferecer novo horário", 20, PacienteId: paciente, ProfissionalId: profissional))
            .Should().Be($"recepcao/agenda?acao=agendar&paciente={paciente}&profissional={profissional}");
        RotulosDoAFazer.Endereco(new SugestaoNaTela("confirmar:20261113", TipoDeSugestao.Confirmar, "2 pacientes", "-", "Confirmar", 25, Hoje.AddDays(1)))
            .Should().Be("recepcao/agenda?dia=2026-11-13");
        RotulosDoAFazer.Endereco(new SugestaoNaTela("cobrar:x", TipoDeSugestao.Cobrar, "Ana", "-", "Cobrar", 40, DevedorId: devedor)).Should().Be($"cobranca?devedor={devedor}");
        RotulosDoAFazer.Endereco(new SugestaoNaTela("vaga:x", TipoDeSugestao.Vaga, "Ana", "-", "Oferecer a Ana", 10)).Should().BeNull();
        RegrasDoAFazer.AcaoDaVaga("  Ana Lúcia Exemplo ").Should().Be("Oferecer a Ana");
        RegrasDoAFazer.AcaoDaVaga(" ").Should().Be("Oferecer a vaga");
    }

    [Fact]
    public void O_por_que_diz_a_regra_em_uma_linha_sem_plural_de_parenteses()
    {
        RegrasDoAFazer.PorQueDoCobrar(1, 1, false, null).Should().Be("1 parcela vencida há 1 dia e a régua não tem próximo passo.");
        RegrasDoAFazer.PorQueDoCobrar(3, 45, true, null).Should().Be("3 parcelas vencidas há 45 dias; pediu para não receber mensagens: cobrar pessoalmente.");
        RegrasDoAFazer.PorQueDaVaga(Hoje, new TimeOnly(15, 0), "Dra. Exemplo", 2, Hoje).Should().Contain("2 pessoas da lista de espera combinam").And.NotContain("(s)");
        RegrasDoAFazer.QuemConfirmar(1).Should().Be("1 paciente");
    }
}
