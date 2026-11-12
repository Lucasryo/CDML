using CDML.Dominio.Cobranca;
using FluentAssertions;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Cobranca;

/// <summary>
/// O planejador puro. Régua padrão: −3 e-mail, 0 e-mail, +5 WhatsApp, +12 e-mail, +20 WhatsApp,
/// +30 aviso; tolerância de 3 dias; até 2 mensagens em 7 dias. Março de 2027: dia 1 é segunda-feira.
/// </summary>
public class PlanejadorDaReguaTests
{
    private static readonly CalendarioFalso Calendario = new(D(15)); // 15/03/2027, segunda, feriado fictício

    private static Regua ReguaLigada()
    {
        var regua = ReguaPadrao.Criar();
        regua.Ligar();
        return regua;
    }

    private static PlanoDoDia Planejar(
        DateOnly dia,
        IReadOnlyList<ParcelaParaCobranca> parcelas,
        Regua? regua = null,
        IReadOnlyList<PausaDaCobranca>? pausas = null,
        IReadOnlySet<Guid>? recusas = null,
        IReadOnlySet<MarcaDeEtapa>? feitas = null,
        IReadOnlyList<MensagemAoPaciente>? mensagens = null) =>
        PlanejadorDaRegua.Planejar(new EntradaDoPlanejador(
            dia, regua ?? ReguaLigada(), parcelas, pausas ?? [], recusas ?? new HashSet<Guid>(),
            feitas ?? new HashSet<MarcaDeEtapa>(), mensagens ?? [], Calendario.EhDiaUtil));

    private static Guid EtapaDoDia(int dias) => ReguaPadrao.Criar().Etapas.Single(e => e.DiasEmRelacaoAoVencimento == dias).Id;

    [Fact]
    public void Tres_dias_antes_manda_o_lembrete_por_email_ao_proprio_devedor()
    {
        var plano = Planejar(D(8), [Parcela(D(11))]);

        var envio = plano.Envios.Should().ContainSingle().Subject;
        envio.Canal.Should().Be(CanalDeCobranca.Email);
        envio.Destino.Should().Be("ana@exemplo.invalid");
        envio.Etapa!.DiasEmRelacaoAoVencimento.Should().Be(-3);
        envio.DiasEmAtraso.Should().Be(0);
    }

    [Fact]
    public void Fim_de_semana_nao_manda_nada_e_a_etapa_vai_para_o_proximo_dia_util()
    {
        var parcela = Parcela(D(9)); // −3 cai no sábado 06/03

        Planejar(D(6), [parcela]).Envios.Should().BeEmpty();
        Planejar(D(5), [parcela]).Envios.Should().BeEmpty();
        Planejar(D(8), [parcela]).Envios.Should().ContainSingle().Which.Etapa!.DiasEmRelacaoAoVencimento.Should().Be(-3);
    }

    [Fact]
    public void Vencimento_no_domingo_conta_atraso_so_a_partir_do_dia_util_seguinte()
    {
        var parcela = Parcela(D(7)); // domingo

        var segunda = Planejar(D(8), [parcela]).Envios.Should().ContainSingle().Subject;
        segunda.Etapa!.DiasEmRelacaoAoVencimento.Should().Be(0, "o paciente pode pagar na segunda sem atraso");
        segunda.DiasEmAtraso.Should().Be(0);

        Planejar(D(9), [parcela], feitas: new HashSet<MarcaDeEtapa> { new(parcela.ParcelaId, EtapaDoDia(0)) }).Envios.Should().BeEmpty();
        PlanejadorDaRegua.DataDaEtapa(D(7), 5, Calendario.EhDiaUtil).Should().Be(D(16), "+5 conta da segunda 08/03 e cai no feriado do dia 15");
        PlanejadorDaRegua.DiasEmAtraso(parcela, D(16), Calendario.EhDiaUtil).Should().Be(8);
    }

    [Fact]
    public void Feriado_nao_manda_nada_e_empurra_a_etapa_do_dia()
    {
        var parcela = Parcela(D(15)); // vence no feriado

        Planejar(D(15), [parcela]).Envios.Should().BeEmpty();
        Planejar(D(16), [parcela]).Envios.Should().ContainSingle().Which.Etapa!.DiasEmRelacaoAoVencimento.Should().Be(0);
        PlanejadorDaRegua.DataDaEtapa(D(15), 5, Calendario.EhDiaUtil).Should().Be(D(22), "16 + 5 = domingo 21, vai para segunda 22");
    }

    [Fact]
    public void Varias_parcelas_do_mesmo_devedor_vao_numa_mensagem_so_com_a_etapa_mais_avancada()
    {
        var vencida = Parcela(D(3), 150m);   // +5 = segunda 08/03
        var aVencer = Parcela(D(11), 250m);  // −3 = segunda 08/03

        var envio = Planejar(D(8), [vencida, aVencer]).Envios.Should().ContainSingle().Subject;

        envio.Itens.Should().HaveCount(2);
        envio.Valor.Should().Be(400m);
        envio.Etapa!.DiasEmRelacaoAoVencimento.Should().Be(5);
        envio.Canal.Should().Be(CanalDeCobranca.TarefaWhatsApp);
        envio.Itens.Select(i => i.EtapaId).Should().BeEquivalentTo([EtapaDoDia(5), EtapaDoDia(-3)], "cada parcela fica marcada com a própria etapa");
    }

    [Fact]
    public void Devedores_diferentes_recebem_mensagens_separadas()
    {
        var plano = Planejar(D(8), [Parcela(D(11)), Parcela(D(11), devedor: Bruno, nome: "Bruno Fictício", email: "bruno@exemplo.invalid")]);

        plano.Envios.Should().HaveCount(2);
        plano.Envios.Select(e => e.Destino).Should().BeEquivalentTo("ana@exemplo.invalid", "bruno@exemplo.invalid");
    }

    [Fact]
    public void No_maximo_uma_mensagem_por_devedor_por_dia()
    {
        var plano = Planejar(D(8), [Parcela(D(11))], mensagens: [new(Ana, D(8))]);

        plano.Envios.Should().BeEmpty();
        plano.NaoCobradas.Should().ContainSingle().Which.Motivo.Should().Contain("Já recebeu uma mensagem hoje");
    }

    [Fact]
    public void No_maximo_duas_mensagens_em_sete_dias_somando_canais()
    {
        var parcela = Parcela(D(11));
        IReadOnlyList<MensagemAoPaciente> recentes = [new(Ana, D(3)), new(Ana, D(4))];

        var segunda = Planejar(D(8), [parcela], mensagens: recentes);
        segunda.Envios.Should().BeEmpty();
        segunda.NaoCobradas.Single().Motivo.Should().Contain("2 mensagens nos últimos 7 dias");

        Planejar(D(10), [parcela], mensagens: recentes).Envios.Should().ContainSingle("o dia 3 saiu da janela de 7 dias");
    }

    [Fact]
    public void Regua_padrao_cabe_no_limite_semanal()
    {
        var regua = ReguaPadrao.Criar();
        var dias = regua.Etapas.Where(e => e.Canal != CanalDeCobranca.AvisoInterno).Select(e => e.DiasEmRelacaoAoVencimento).ToList();

        dias.Where((d, i) => i >= regua.MaximoPorSemana && d - dias[i - regua.MaximoPorSemana] < 7).Should().BeEmpty();
    }

    [Fact]
    public void Limite_diario_nao_barra_aviso_interno()
    {
        var parcela = Parcela(D(1, 2)); // 01/02 (segunda): +30 = 03/03
        var plano = Planejar(D(3), [parcela], mensagens: [new(Ana, D(3))]);

        plano.Envios.Should().ContainSingle().Which.Canal.Should().Be(CanalDeCobranca.AvisoInterno);
    }

    [Fact]
    public void Promessa_de_pagamento_pausa_o_devedor_ate_a_data()
    {
        var pausa = new PausaDaCobranca(Guid.NewGuid(), Ana, MotivoDaPausa.PromessaDePagamento, D(10), "Paga na quarta", D(1), DateTimeOffset.Now, null, "Equipe");

        var plano = Planejar(D(8), [Parcela(D(11))], pausas: [pausa]);

        plano.Envios.Should().BeEmpty();
        plano.NaoCobradas.Should().ContainSingle().Which.Motivo.Should().Contain("promessa de pagamento até 10/03/2027");
    }

    [Fact]
    public void Promessa_vencida_sem_pagamento_avisa_a_equipe_e_a_regua_volta()
    {
        var pausa = new PausaDaCobranca(Guid.NewGuid(), Ana, MotivoDaPausa.PromessaDePagamento, D(10), null, D(1), DateTimeOffset.Now, null, "Equipe");
        var parcela = Parcela(D(11)); // dia 11: etapa "No dia"

        var plano = Planejar(D(11), [parcela], pausas: [pausa]);

        plano.Envios.Should().HaveCount(2);
        var aviso = plano.Envios.Single(e => e.PausaId == pausa.Id);
        aviso.Canal.Should().Be(CanalDeCobranca.AvisoInterno);
        aviso.Itens.Should().OnlyContain(i => i.EtapaId == null, "o aviso não consome etapa");
        plano.Envios.Single(e => e.PausaId is null).Etapa!.DiasEmRelacaoAoVencimento.Should().Be(0);
    }

    [Fact]
    public void Pausa_a_pedido_do_paciente_tambem_suspende()
    {
        var pausa = new PausaDaCobranca(Guid.NewGuid(), Ana, MotivoDaPausa.PedidoDoPaciente, D(20), null, D(1), DateTimeOffset.Now, null, "Equipe");

        Planejar(D(8), [Parcela(D(11))], pausas: [pausa]).Envios.Should().BeEmpty();
    }

    [Fact]
    public void Quem_pediu_para_parar_nao_recebe_mensagem_e_vira_tarefa_da_equipe()
    {
        var plano = Planejar(D(8), [Parcela(D(11))], recusas: new HashSet<Guid> { Ana });

        var envio = plano.Envios.Should().ContainSingle().Subject;
        envio.Canal.Should().Be(CanalDeCobranca.AvisoInterno);
        envio.Destino.Should().BeNull();
        envio.MotivoDoDesvio.Should().Contain("pediu para não receber");
    }

    [Fact]
    public void Pedido_para_parar_vindo_do_cadastro_vale_igual()
    {
        var envio = Planejar(D(8), [Parcela(D(11), pediuParaNaoReceber: true)]).Envios.Single();

        envio.Canal.Should().Be(CanalDeCobranca.AvisoInterno);
    }

    [Fact]
    public void Sem_autorizacao_de_email_a_etapa_vira_whatsapp_se_autorizado()
    {
        var envio = Planejar(D(8), [Parcela(D(11), autorizaEmail: false)]).Envios.Single();

        envio.Canal.Should().Be(CanalDeCobranca.TarefaWhatsApp);
        envio.Destino.Should().Be("(00) 90000-0001");
        envio.MotivoDoDesvio.Should().Contain("Sem e-mail autorizado");
    }

    [Fact]
    public void Sem_nenhum_canal_autorizado_vira_tarefa_manual_sem_esconder()
    {
        var envio = Planejar(D(8), [Parcela(D(11), autorizaEmail: false, autorizaWhatsApp: false)]).Envios.Single();

        envio.Canal.Should().Be(CanalDeCobranca.AvisoInterno);
        envio.MotivoDoDesvio.Should().Contain("Sem canal autorizado");
    }

    [Fact]
    public void Email_invalido_conta_como_sem_email()
    {
        Planejar(D(8), [Parcela(D(11), email: "sem-arroba.invalid")]).Envios.Single().Canal.Should().Be(CanalDeCobranca.TarefaWhatsApp);
    }

    [Fact]
    public void Mesma_etapa_para_a_mesma_parcela_nunca_sai_duas_vezes()
    {
        var parcela = Parcela(D(11));
        var feitas = new HashSet<MarcaDeEtapa> { new(parcela.ParcelaId, EtapaDoDia(-3)) };

        Planejar(D(8), [parcela], feitas: feitas).Envios.Should().BeEmpty();
        Planejar(D(9), [parcela], feitas: feitas).Envios.Should().BeEmpty("a tolerância não reabre etapa já feita");
    }

    [Fact]
    public void Etapa_anterior_a_uma_ja_feita_nao_volta()
    {
        var parcela = Parcela(new DateOnly(2027, 2, 24)); // +5 = 01/03, ainda na tolerância no dia 02
        var feitas = new HashSet<MarcaDeEtapa> { new(parcela.ParcelaId, EtapaDoDia(12)) };

        Planejar(D(2), [parcela], feitas: feitas).Envios.Should().BeEmpty();
        Planejar(D(2), [parcela]).Envios.Should().ContainSingle("sem a marca, a etapa +5 sairia");
    }

    [Fact]
    public void Entre_varias_etapas_atrasadas_sai_so_a_mais_avancada()
    {
        var parcela = Parcela(D(4)); // −3 = 01/03 (ainda na tolerância), 0 = 04/03

        var envio = Planejar(D(4), [parcela]).Envios.Single();

        envio.Etapa!.DiasEmRelacaoAoVencimento.Should().Be(0);
        envio.Itens.Should().ContainSingle();
    }

    [Fact]
    public void Lembrete_e_vence_hoje_nao_saem_depois_do_vencimento()
    {
        var parcela = Parcela(D(9)); // terça; 0 = 09/03; +5 = 14/03 → 16/03 (15 é feriado fictício)

        Planejar(D(9), [parcela]).Envios.Single().Etapa!.DiasEmRelacaoAoVencimento.Should().Be(0);
        Planejar(D(10), [parcela]).Envios.Should().BeEmpty("no dia 10 o texto \"vence hoje\" seria falso");
        Planejar(D(11), [parcela]).Envios.Should().BeEmpty();
    }

    [Fact]
    public void Lembrete_atrasado_ainda_sai_se_o_vencimento_nao_chegou()
    {
        var parcela = Parcela(D(12)); // −3 = 09/03; 0 = 12/03

        Planejar(D(10), [parcela]).Envios.Single().Etapa!.DiasEmRelacaoAoVencimento.Should().Be(-3);
    }

    [Fact]
    public void Etapa_perdida_alem_da_tolerancia_e_pulada()
    {
        var antiga = Parcela(D(25, 1)); // +30 = 24/02; hoje 08/03 (12 dias depois)

        Planejar(D(8), [antiga]).Envios.Should().BeEmpty();
    }

    [Fact]
    public void Parcela_paga_cancelada_ou_renegociada_para_sozinha()
    {
        var paga = Parcela(D(11)) with { Situacao = SituacaoDaParcela.Paga };
        var cancelada = Parcela(D(11), devedor: Bruno) with { Situacao = SituacaoDaParcela.Cancelada };
        var acordo = Parcela(D(11), devedor: ConvenioX) with { Situacao = SituacaoDaParcela.Renegociada };

        Planejar(D(8), [paga, cancelada, acordo]).Envios.Should().BeEmpty();
    }

    [Fact]
    public void Convenio_nunca_recebe_mensagem_e_vira_aviso_so_depois_do_vencimento()
    {
        var convenio = Parcela(D(3), 900m, ConvenioX, "Convênio Fictício", origem: OrigemDoTitulo.Convenio);

        Planejar(D(1), [convenio]).Envios.Should().BeEmpty("lembrete antes do vencimento é só para particular");
        Planejar(D(3), [convenio]).Envios.Should().BeEmpty();

        var aviso = Planejar(D(8), [convenio]).Envios.Single();
        aviso.Canal.Should().Be(CanalDeCobranca.AvisoInterno);
        aviso.Destino.Should().BeNull();
        aviso.Origem.Should().Be(OrigemDoTitulo.Convenio);
    }

    [Fact]
    public void Regua_desligada_ou_etapa_desligada_nao_planeja()
    {
        Planejar(D(8), [Parcela(D(11))], ReguaPadrao.Criar()).Envios.Should().BeEmpty();

        var regua = ReguaLigada();
        regua.LigarEtapa(EtapaDoDia(-3), false);
        Planejar(D(8), [Parcela(D(11))], regua).Envios.Should().BeEmpty();
    }

    [Theory]
    [InlineData("(00) 90000-0001", "5500900000001")]
    [InlineData("55 00 90000-0001", "5500900000001")]
    [InlineData("0090000000", "550090000000")]
    [InlineData("123", null)]
    [InlineData("", null)]
    public void Telefone_vira_numero_do_whatsapp_com_55(string telefone, string? esperado)
    {
        PlanejadorDaRegua.TelefoneParaWhatsApp(telefone).Should().Be(esperado);
    }
}
