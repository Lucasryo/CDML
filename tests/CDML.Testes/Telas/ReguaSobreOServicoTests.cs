using CDML.Testes.Cobranca;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using FluentAssertions;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Telas;

/// <summary>
/// A ligação da tela da régua sobre os serviços DE VERDADE da régua (ConsultasDaCobranca, ConfiguracaoDaRegua, AcoesDaEquipe),
/// com o repositório em memória da frente da régua. Prova a tradução: canal, faixa, próxima etapa, erro no campo certo.
/// </summary>
public sealed class ReguaSobreOServicoTests
{
    private static (Cenario C, ReguaSobreOServico Tela) Montar()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        return (c, new ReguaSobreOServico(c.Consultas, c.Configuracao, c.Acoes));
    }

    [Fact]
    public async Task Configuracao_chega_desligada_com_a_cadencia_e_as_variaveis_decididas()
    {
        var (_, tela) = Montar();

        var config = await tela.ConfiguracaoAsync();

        config.Ligada.Should().BeFalse("a régua começa desligada");
        config.Etapas.Select(e => e.Dias).Should().BeInAscendingOrder();
        config.Etapas.Should().Contain(e => e.Canal == CanalDeCobranca.AvisoInterno);
        config.Etapas.Should().Contain(e => e.Canal == CanalDeCobranca.TarefaDeWhatsApp);
        config.Variaveis.Should().Contain("{primeiro_nome}").And.NotContain("{descricao}");
    }

    [Fact]
    public async Task Previa_acusa_variavel_que_nao_existe_e_horario_fora_da_janela_volta_no_campo()
    {
        var (_, tela) = Montar();

        var previa = await tela.PreviaAsync(new(null, "Teste", 5, CanalDeCobranca.Email, "Aviso", "Oi {primeiro_nome}, {descricao}. Responda PARAR."));
        previa.Erros.Should().NotBeEmpty();
        previa.Texto.Should().NotContain("{primeiro_nome}");

        var horario = await tela.DefinirHorarioAsync(new TimeOnly(6, 0), new TimeOnly(18, 0));
        horario.Ok.Should().BeFalse();
        horario.Erro("Horario").Should().NotBeNullOrWhiteSpace();
        (await tela.DefinirHorarioAsync(null, new TimeOnly(18, 0))).Erro("Horario").Should().NotBeNull();
    }

    [Fact]
    public async Task Etapa_sem_texto_e_recusada_antes_de_chegar_a_regua()
    {
        var (_, tela) = Montar();

        var r = await tela.SalvarEtapaAsync(new(null, "Nova", 3, CanalDeCobranca.Email, "Assunto", " "));

        r.Ok.Should().BeFalse();
        r.Erro("Texto").Should().NotBeNull();
    }

    [Fact]
    public async Task Inadimplencia_traz_faixa_e_proxima_etapa_e_a_promessa_pausa_o_devedor()
    {
        var (c, tela) = Montar();
        c.Titulos.Parcelas.AddRange([Parcela(D(1), 100m), Parcela(D(5, 1), 300m, Bruno, "Bruno Fictício")]);

        var painel = await tela.InadimplenciaAsync();
        painel.Total.Should().Be(400m);
        painel.Faixas.Select(f => f.Faixa).Should().Equal("1 a 5 dias", "6 a 15 dias", "16 a 30 dias", "31 a 60 dias", "Acima de 60 dias");
        painel.Devedores.Should().HaveCount(2);
        painel.Devedores.Should().OnlyContain(d => d.ProximaEtapa != null, "cada devedor mostra a próxima etapa prevista ou o motivo de não haver");

        (await tela.RegistrarPromessaAsync(Bruno, null, null)).Erro("Ate").Should().NotBeNull();
        (await tela.RegistrarPromessaAsync(Bruno, D(20), "combinado por telefone")).Ok.Should().BeTrue();
        (await tela.InadimplenciaAsync()).Devedores.Single(d => d.Id == Bruno).PausadaAte.Should().Be(D(20));

        var historico = await tela.HistoricoAsync(Bruno);
        historico!.Pausas.Should().ContainSingle(p => p.EmVigor);
    }

    [Fact]
    public async Task Nao_consegui_sem_motivo_e_recusado_no_campo()
    {
        var (_, tela) = Montar();

        (await tela.MarcarNaoConseguiuAsync(Guid.NewGuid(), Guid.NewGuid(), "  ")).Erro("Motivo").Should().NotBeNull();
    }
}
