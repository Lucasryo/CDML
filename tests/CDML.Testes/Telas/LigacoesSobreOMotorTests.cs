using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using FluentAssertions;
using CDML.Aplicacao.Financeiro.Dados;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using D = CDML.Dominio.Cadastros;

namespace CDML.Testes.Telas;

/// <summary>
/// As ligações das telas sobre o motor financeiro DE VERDADE, num PostgreSQL de verdade (CDML_TESTES_POSTGRES;
/// localmente: eval "$(tools/postgres-local.sh --exportar)"). Provam que o que a tela manda chega ao motor
/// e que o que o motor devolve vira o que a tela desenha: situação, saldo, erro no campo certo.
/// </summary>
public sealed class LigacoesSobreOMotorTests
{
    private static readonly IServiceProvider Vazio = new ServiceCollection().BuildServiceProvider();

    private static ContasAReceberSobreOMotor Receber(AmbienteComBanco a) => new(a.Servico<IConsultasDoFinanceiro>(), a.Servico<IServicoDeMovimentos>(),
        a.Servico<IServicoDeTitulos>(), a.Servico<IServicoDeRecibos>(), a.Servico<IServicoDeCadastrosFinanceiros>(), a.Relogio, a.Servico<ILeiturasDoPainel>());

    private static ContasAPagarSobreOMotor Pagar(AmbienteComBanco a) => new(a.Servico<IConsultasDoFinanceiro>(), a.Servico<IServicoDeTitulos>(), a.Servico<IServicoDeMovimentos>(),
        a.Servico<IServicoDeAprovacoes>(), a.Servico<IServicoDeRecorrencias>(), a.Servico<IServicoDeCadastrosFinanceiros>(), a.Relogio);

    [FatoComBanco]
    public async Task Recebimento_em_frase_le_a_ultima_vez_do_devedor_e_o_vencimento_sugerido_do_resto()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro · conta movimento");
        var receita = await a.CategoriaAsync("1.01");
        var paciente = await a.ContraparteAsync("Paciente Fictícia");
        var tela = Receber(a);
        (await tela.CriarAsync(new(paciente, "Pacote (exemplo)", Web.Contratos.OrigemDoTitulo.Particular, 900m, a.Relogio.Hoje.AddDays(3), receita, Guid.NewGuid()))).Ok.Should().BeTrue();
        var titulo = (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single();

        (await tela.UltimaVezAsync(paciente)).Should().BeNull("sem histórico, a forma e a conta ficam vazias e marcadas");
        var resto = await tela.VencimentoDoRestoAsync(titulo.Id, a.Relogio.Hoje);
        resto.Should().NotBeNull();
        resto!.Regra.Should().NotBeNullOrWhiteSpace("a tela mostra a regra que o motor devolve");

        (await tela.RegistrarRecebimentoAsync(new(titulo.Id, 300m, a.Relogio.Hoje, FormaDePagamento.Pix, banco, resto.Vencimento, null, Guid.NewGuid()))).Ok.Should().BeTrue();
        var ultima = await tela.UltimaVezAsync(paciente);
        ultima.Should().NotBeNull();
        ultima!.Forma.Should().Be(FormaDePagamento.Pix);
        ultima.ContaFinanceiraId.Should().Be(banco);
    }

    [FatoComBanco]
    public async Task Desfazer_logo_apos_registrar_estorna_o_recebimento_e_o_saldo_volta()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro · conta movimento");
        var paciente = await a.ContraparteAsync("Paciente Fictícia");
        var tela = Receber(a);
        (await tela.CriarAsync(new(paciente, "Consulta (exemplo)", Web.Contratos.OrigemDoTitulo.Particular, 400m, a.Relogio.Hoje, await a.CategoriaAsync("1.01"), Guid.NewGuid()))).Ok.Should().BeTrue();
        var titulo = (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single();

        var registro = await tela.RegistrarRecebimentoAsync(new(titulo.Id, 400m, a.Relogio.Hoje, FormaDePagamento.Pix, banco, null, null, Guid.NewGuid()));
        registro.Ok.Should().BeTrue(registro.Mensagem);
        registro.Id.Should().NotBeNull("o movimento volta para o Desfazer");
        registro.Valor.Should().Be(400m, "o que entrou volta para o \"+ R$\" ao lado do total (D3)");
        (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single().Saldo.Should().Be(0m);

        var desfeito = await tela.DesfazerRecebimentoAsync(registro.Id!.Value);
        desfeito.Ok.Should().BeTrue(desfeito.Mensagem);
        (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single().Saldo.Should().Be(400m, "o estorno devolve o saldo");
        (await tela.DetalheAsync(titulo.Id))!.Historico.Should().Contain(h => h.Texto.Contains("desfeito logo após o registro", StringComparison.Ordinal));
    }

    [FatoComBanco]
    public async Task Estornar_recebimento_e_cancelar_conta_pedem_motivo_e_ficam_na_trilha()
    {
        // Dono, 20/11/2026: estornar e cancelar à vista no detalhe de Contas a receber, com motivo; nada se apaga.
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro · conta movimento");
        var paciente = await a.ContraparteAsync("Paciente Fictícia");
        var tela = Receber(a);
        var categoria = await a.CategoriaAsync("1.01");
        (await tela.CriarAsync(new(paciente, "Consulta (exemplo)", Web.Contratos.OrigemDoTitulo.Particular, 400m, a.Relogio.Hoje, categoria, Guid.NewGuid()))).Ok.Should().BeTrue();
        (await tela.CriarAsync(new(paciente, "Retorno (exemplo)", Web.Contratos.OrigemDoTitulo.Particular, 150m, a.Relogio.Hoje, categoria, Guid.NewGuid()))).Ok.Should().BeTrue();
        var itens = (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens;
        var consulta = itens.Single(i => i.Descricao.StartsWith("Consulta", StringComparison.Ordinal));
        var retorno = itens.Single(i => i.Descricao.StartsWith("Retorno", StringComparison.Ordinal));
        (await tela.RegistrarRecebimentoAsync(new(consulta.Id, 400m, a.Relogio.Hoje, FormaDePagamento.Pix, banco, null, null, Guid.NewGuid()))).Ok.Should().BeTrue();

        var detalhe = (await tela.DetalheAsync(consulta.Id))!;
        (detalhe.UltimoRecebimentoId is not null, detalhe.PodeCancelar).Should().Be((true, false), "pago: estorna antes de cancelar");
        (await tela.EstornarRecebimentoAsync(detalhe.UltimoRecebimentoId!.Value, " ")).Erros.Should().ContainKey("Motivo");
        (await tela.EstornarRecebimentoAsync(detalhe.UltimoRecebimentoId!.Value, "Pago em duplicidade")).Ok.Should().BeTrue();
        (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single(i => i.Id == consulta.Id).Saldo.Should().Be(400m);
        (await tela.DetalheAsync(consulta.Id))!.Historico.Should().Contain(h => h.Texto.Contains("Pago em duplicidade", StringComparison.Ordinal));

        var aberto = (await tela.DetalheAsync(retorno.Id))!;
        (aberto.UltimoRecebimentoId, aberto.PodeCancelar).Should().Be((null, true));
        (await tela.CancelarAsync(retorno.TituloId, null)).Erros.Should().ContainKey("Motivo");
        (await tela.CancelarAsync(retorno.TituloId, "Lançada por engano")).Ok.Should().BeTrue();
        var titulo = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(a.Banco().Set<CDML.Dominio.Financeiro.Titulo>(), t => t.Id == retorno.TituloId);
        (titulo.Cancelado, titulo.MotivoDoCancelamento).Should().Be((true, "Lançada por engano"));
    }

    [FatoComBanco]
    public async Task Painel_vivo_le_o_periodo_os_saldos_por_conta_e_a_rosca_por_origem_do_motor()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro · conta movimento", saldoInicial: 5000m);
        var receita = await a.CategoriaAsync("1.01");
        var receber = Receber(a);
        var paciente = await a.ContraparteAsync("Paciente Fictícia");
        var conv = await a.ContraparteAsync("Convênio Fictício A", D.TipoDeContraparte.Convenio);
        (await receber.CriarAsync(new(paciente, "Consulta (exemplo)", Web.Contratos.OrigemDoTitulo.Particular, 300m, a.Relogio.Hoje.AddDays(2), receita, Guid.NewGuid()))).Ok.Should().BeTrue();
        (await receber.CriarAsync(new(conv, "Lote (exemplo)", Web.Contratos.OrigemDoTitulo.Convenio, 1200m, a.Relogio.Hoje.AddDays(5), receita, Guid.NewGuid()))).Ok.Should().BeTrue();
        var painel = new PainelVivoSobreOMotor(a.Servico<ILeiturasDoPainel>(), a.Servico<CDML.Aplicacao.Faturamento.IConsultasDoFaturamento>());

        var trinta = await painel.PeriodoAsync(AbaDoPainel.Trinta);
        trinta.AReceber.Should().Be(1500m);
        trinta.TitulosAReceber.Should().Be(2);
        trinta.Grafico.Dias.Should().HaveCount(30);
        trinta.Grafico.Hoje.Should().Be(a.Relogio.Hoje);

        var saldos = await painel.SaldosAsync();
        saldos.Contas.Should().ContainSingle(c => c.Id == banco && c.Saldo == 5000m);
        saldos.Total.Should().Be(saldos.Contas.Sum(c => c.Saldo));
        saldos.Variacao.Should().NotBeNull("o \"+ R$\" do chip Saldo vem do motor (variação do mês)");

        // A receber por convênio: cada convênio com a quantidade de títulos, e o particular somado fora; chips de Receber com o total em R$ por situação.
        var convenios = await painel.PorConvenioAsync();
        (convenios.ForaDeConvenio, convenios.TitulosForaDeConvenio).Should().Be((300m, 1), "o particular não tem linha: fica somado fora dos convênios");
        convenios.Convenios.Should().ContainSingle().Which.Should().Match<ConvenioAReceber>(c => c.Nome == "Convênio Fictício A" && c.AReceber == 1200m && c.Titulos == 1 && c.ConvenioId == conv);
        convenios.Convenios[0].Should().Match<ConvenioAReceber>(c => c.Vencido == 0m && c.VencidoDesde == null, "vence em 5 dias: nada vencido");
        convenios.Convenios[0].Should().Match<ConvenioAReceber>(c => c.Guias == null && c.CombinadoEmDias == null,
            "convênio sem o faturamento configurado não tem guia nem prazo: a tela não mostra número no lugar");
        (convenios.Total, convenios.Guias).Should().Be((1200m, null));
        var lista = await receber.ListarAsync(new Web.Contratos.FiltroDeTitulos("", null, null, null, null));
        lista.Totais.Should().NotBeNull();
        lista.Totais!.EmAberto.Should().Be(1500m);
    }

    [FatoComBanco]
    public async Task Conta_a_receber_lancada_pela_tela_aparece_na_lista_e_a_baixa_parcial_deixa_o_saldo_em_aberto()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro · conta movimento");
        var paciente = await a.ContraparteAsync("Ana Paula Ferreira");
        var receita = await a.CategoriaAsync("1.01");
        var tela = Receber(a);

        (await tela.CriarAsync(new(paciente, "Consulta de 12/11", Web.Contratos.OrigemDoTitulo.Particular, 1287.50m, a.Relogio.Hoje.AddDays(3), receita, Guid.NewGuid())))
            .Ok.Should().BeTrue();
        var lista = await tela.ListarAsync(new(string.Empty, SituacaoDoTitulo.EmAberto, null, null, null));
        var titulo = lista.Itens.Should().ContainSingle().Subject;
        titulo.Devedor.Should().Be("Ana Paula Ferreira");
        titulo.Saldo.Should().Be(1287.50m);
        titulo.Situacao.Should().Be(SituacaoDoTitulo.EmAberto);
        lista.SaldoDosItens.Should().Be(1287.50m);

        tela.Simular(titulo, 500m).Should().BeEquivalentTo(new EfeitoDoRecebimento(1287.50m, 787.50m, true, null));
        var r = await tela.RegistrarRecebimentoAsync(new(titulo.Id, 500m, a.Relogio.Hoje, FormaDePagamento.Pix, banco, a.Relogio.Hoje.AddDays(10), null, Guid.NewGuid()));
        r.Ok.Should().BeTrue(r.Mensagem);

        var depois = (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single();
        depois.Situacao.Should().Be(SituacaoDoTitulo.RecebidoEmParte);
        depois.Saldo.Should().Be(787.50m);
        (await tela.DetalheAsync(depois.Id))!.Historico.Should().NotBeEmpty();
        (await tela.ReciboAsync(depois.Id))!.Valor.Should().Be(500m);
    }

    [FatoComBanco]
    public async Task Recebimento_acima_do_saldo_volta_como_erro_no_campo_e_nada_muda()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro");
        var tela = Receber(a);
        (await tela.CriarAsync(new(await a.ContraparteAsync("Carlos Eduardo Silva"), "Consulta", Web.Contratos.OrigemDoTitulo.Particular, 947.80m,
            a.Relogio.Hoje, await a.CategoriaAsync("1.01"), Guid.NewGuid()))).Ok.Should().BeTrue();
        var titulo = (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single();

        var r = await tela.RegistrarRecebimentoAsync(new(titulo.Id, 2000m, a.Relogio.Hoje, FormaDePagamento.Pix, banco, null, null, Guid.NewGuid()));

        r.Ok.Should().BeFalse();
        r.Erros.Should().ContainKey("Valor");
        (await tela.ListarAsync(new(string.Empty, null, null, null, null))).Itens.Single().Saldo.Should().Be(947.80m);
    }

    [FatoComBanco]
    public async Task Conta_a_pagar_em_tres_vezes_pela_tela_gera_tres_parcelas_que_fecham_com_o_total_e_paga_uma()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro");
        var credor = await a.ContraparteAsync("Distribuidora Medilar", D.TipoDeContraparte.Fornecedor);
        var tela = Pagar(a);

        var parcelas = tela.DividirEmParcelas(3500m, 3, a.Relogio.Hoje.AddDays(5));
        parcelas.Should().HaveCount(3);
        parcelas.Sum(p => p.Valor).Should().Be(3500m);
        (await tela.LancarAsync(new(credor, "Manutenção do autoclave", await a.CategoriaAsync("6.01"), null, null, null, 3500m, parcelas, Guid.NewGuid()))).Ok.Should().BeTrue();

        var lista = await tela.ListarAsync(new(string.Empty, null, null, null));
        lista.Itens.Should().HaveCount(3).And.OnlyContain(c => c.Parcela.EndsWith("de 3", StringComparison.Ordinal));
        var primeira = lista.Itens.OrderBy(c => c.Vencimento).First();
        var pago = await tela.PagarAsync(new(primeira.Id, null, null, a.Relogio.Hoje, FormaDePagamento.Boleto, banco, Guid.NewGuid()));
        pago.Ok.Should().BeTrue(pago.Mensagem);
        (await tela.ListarAsync(new(string.Empty, SituacaoDaConta.Paga, null, null))).Itens.Should().ContainSingle(c => c.Id == primeira.Id);
    }

    /// <summary>
    /// B59 (produção de teste, 19/11): vencimento num mês fechado recusava com "Corrija o campo marcado" e nenhum campo marcado
    /// (o motor marca a competência, que a tela não tem). Agora o erro fica no Primeiro vencimento, com o mês e a saída.
    /// </summary>
    [FatoComBanco]
    public async Task Conta_a_pagar_com_vencimento_em_mes_fechado_marca_o_primeiro_vencimento_e_diz_o_mes()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var credor = await a.ContraparteAsync("Distribuidora Medilar", D.TipoDeContraparte.Fornecedor);
        var hoje = a.Relogio.Hoje;
        var mesPassado = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1);
        var banco = a.Banco();
        banco.Add(CDML.Dominio.Financeiro.FechamentoDeMes.Fechar(mesPassado.Year, mesPassado.Month, hoje, new CDML.Dominio.Financeiro.Autor(Guid.NewGuid(), "Gestora Exemplo"), a.Relogio.Agora));
        await banco.SaveChangesAsync();
        var tela = Pagar(a);

        var vencimento = mesPassado.AddDays(14);
        var r = await tela.LancarAsync(new(credor, "Manutenção do autoclave", await a.CategoriaAsync("6.01"), null, null, null, 350m,
            tela.DividirEmParcelas(350m, 1, vencimento), Guid.NewGuid()));

        r.Ok.Should().BeFalse();
        var nomeDoMes = CDML.Dominio.Financeiro.GuardiaoDoPeriodo.NomeDoMes(mesPassado.Year, mesPassado.Month);
        r.Mensagem.Should().Be($"Nada foi gravado: {nomeDoMes} está fechado. Veja o campo marcado.");
        r.Erro(nameof(ComandoDeConta.Parcelas)).Should().StartWith($"{nomeDoMes} está fechado").And.Contain("reabrir");
        (await tela.ListarAsync(new(string.Empty, null, null, null))).Itens.Should().BeEmpty("nada foi gravado");
    }

    [FatoComBanco]
    public async Task Leituras_do_painel_fluxo_resultado_previsao_fechamento_cadastros_e_integracoes_respondem_sobre_o_banco()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco Pioneiro");
        var hoje = a.Relogio.Hoje;

        var painel = await new PainelSobreOMotor(a.Servico<IConsultasDoFinanceiro>()).LerAsync(hoje.Year, hoje.Month);
        painel.Recebido.RealizadoAcumulado.Should().HaveCountGreaterThanOrEqualTo(2);
        if (painel.ProximoPasso is { Acao: not null } passo) passo.Href.Should().NotBeNullOrEmpty("o botão do próximo passo leva à tela que resolve");
        var fluxo = new FluxoSobreOMotor(a.Servico<IRelatoriosDoFinanceiro>());
        (await fluxo.FluxoAsync(hoje.Year, hoje.Month)).Semanas.Should().NotBeEmpty();
        (await fluxo.ResultadoAsync(hoje.Year, hoje.Month)).Mes.Should().Be(hoje.Month);
        var previsao = await fluxo.PrevisaoAsync();
        previsao.Horizontes.Select(h => h.Dias).Should().Equal(30, 60, 90);
        previsao.Horizontes.Should().OnlyContain(h => h.MenorSaldo <= previsao.SaldoHoje, "G17: o menor saldo nunca passa do saldo de agora");
        var fechamento = new FechamentoSobreOMotor(a.Servico<IServicoDeFechamentoDeMes>(), a.Servico<IServicoDoPacoteDoContador>());
        var conferencia = await fechamento.LerAsync(hoje.Year, hoje.Month);
        conferencia.Itens.Should().NotBeEmpty();
        conferencia.ConteudoDoPacote.Should().NotBeEmpty("a página do pacote mostra o que vai no arquivo");
        var meses = await fechamento.MesesAsync();
        meses.Should().NotBeEmpty().And.HaveCountLessThanOrEqualTo(12, "D053: só desde o primeiro movimento");
        (meses[0].Ano, meses[0].Mes).Should().Be((hoje.Year, hoje.Month), "do mais recente ao mais antigo");
        var cadastros = new CadastrosSobreOMotor(a.Servico<IServicoDeCadastrosFinanceiros>(), a.Servico<IServicoDeContrapartes>(), a.Relogio, Vazio);
        (await cadastros.ContasAsync()).Should().ContainSingle(c => c.Nome == "Banco Pioneiro");
        (await cadastros.CategoriasAsync()).Should().NotBeEmpty();
        var integracoes = await Integracoes(a).LerAsync();
        integracoes.Pix.Should().NotBeNull("a leitura das integrações responde sem o e-mail, que é do servidor");
    }

    [FatoComBanco]
    public async Task Conta_recorrente_pausada_pela_tela_fica_pausada_e_reativa_sem_criar_outra()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var credor = await a.ContraparteAsync("Imobiliária Exemplo", D.TipoDeContraparte.Fornecedor);
        var tela = Pagar(a);
        (await tela.CriarRecorrenteAsync(new(credor, "Aluguel da sala (exemplo)", await a.CategoriaAsync("6.01"), 3200m, 10, FrequenciaDaRecorrencia.Mensal))).Ok.Should().BeTrue();
        var recorrente = (await tela.RecorrentesAsync()).Should().ContainSingle().Subject;
        recorrente.Ativa.Should().BeTrue();

        (await tela.PausarRecorrenteAsync(recorrente.Id, true)).Ok.Should().BeTrue();
        (await tela.RecorrentesAsync()).Single().Ativa.Should().BeFalse("pausada aparece como pausada, não como encerrada");

        var reativada = await tela.PausarRecorrenteAsync(recorrente.Id, false);
        reativada.Ok.Should().BeTrue(reativada.Mensagem);
        (await tela.RecorrentesAsync()).Should().ContainSingle(r => r.Id == recorrente.Id && r.Ativa, "reativar volta a mesma, sem criar outra");
    }

    private static IntegracoesSobreOMotor Integracoes(AmbienteComBanco a) =>
        new(a.Servico<IServicoDeConfiguracaoDoFinanceiro>(), a.Servico<IServicoDeFeriadosLocais>(), a.Relogio, Vazio);

    [FatoComBanco]
    public async Task Por_convenio_soma_so_os_convenios_e_marca_quem_tem_vencido()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var receita = await a.CategoriaAsync("1.01");
        var tela = Receber(a);
        var conv = await a.ContraparteAsync("Convênio Fictício A", D.TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Fictícia");
        (await tela.CriarAsync(new(conv, "Lote 0001 (exemplo)", Web.Contratos.OrigemDoTitulo.Convenio, 5000m, a.Relogio.Hoje.AddDays(-10), receita, Guid.NewGuid()))).Ok.Should().BeTrue();
        (await tela.CriarAsync(new(conv, "Lote 0002 (exemplo)", Web.Contratos.OrigemDoTitulo.Convenio, 1200m, a.Relogio.Hoje.AddDays(20), receita, Guid.NewGuid()))).Ok.Should().BeTrue();
        (await tela.CriarAsync(new(paciente, "Consulta (exemplo)", Web.Contratos.OrigemDoTitulo.Particular, 300m, a.Relogio.Hoje, receita, Guid.NewGuid()))).Ok.Should().BeTrue();

        var porConvenio = await tela.PorConvenioAsync();

        var linha = porConvenio.Should().ContainSingle("o paciente particular não entra em Por convênio").Subject;
        linha.Convenio.Should().Be("Convênio Fictício A");
        linha.AReceber.Should().Be(6200m);
        linha.TemVencido.Should().BeTrue();
    }

    /// <summary>
    /// TOP 5 item 1 (v117, D11): a alçada que já existia no motor ganhou tela. Com R$ 10.000, a conta de R$ 25.000 pede aprovação antes
    /// de pagar; em branco, desliga (a mesma conta paga direto). Salvar a alçada não apaga o PIX. Dados fictícios.
    /// </summary>
    [FatoComBanco]
    public async Task A_alcada_salva_pela_tela_faz_a_conta_de_25_mil_pedir_aprovacao_e_em_branco_desliga()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var tela = Integracoes(a);
        (await tela.SalvarPixAsync(new("financeiro@exemplo.invalid", "CLINICA FICTICIA", "CIDADE EXEMPLO"))).Ok.Should().BeTrue();
        var banco = await a.ContaAsync("Banco Fictício · movimento", saldoInicial: 50000m);
        var fornecedor = await a.ContraparteAsync("Fornecedor Fictício de Equipamentos", D.TipoDeContraparte.Fornecedor);
        var categoria = await a.CategoriaAsync("5.01");
        var (_, conta) = await a.TituloAsync(new NovoTitulo(CDML.Dominio.Financeiro.NaturezaDoTitulo.Pagar, fornecedor, "Equipamento fictício", null, categoria,
            new DateOnly(2026, 11, 1), [new ParcelaInformada(25000m, new DateOnly(2026, 11, 20))]));

        var negativa = await tela.SalvarAlcadaAsync(-5m);
        negativa.Ok.Should().BeFalse("negativo não desliga em silêncio");
        negativa.Erros["Limite"].Should().Be("Use um valor acima de zero, ou deixe em branco para desligar.");
        (await tela.LerAsync()).LimiteDeAprovacao.Should().BeNull();

        var salva = await tela.SalvarAlcadaAsync(10000m);
        salva.Ok.Should().BeTrue(salva.Mensagem);
        salva.Mensagem.Should().Contain("acima de R$").And.Contain("10.000,00");
        var lido = await tela.LerAsync();
        lido.LimiteDeAprovacao.Should().Be(10000m);
        lido.Pix.Chave.Should().Be("financeiro@exemplo.invalid", "salvar a alçada não apaga o PIX");

        a.Usuario.EntrarComoFinanceiro();
        var bloqueado = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(conta, banco, new DateOnly(2026, 11, 12), 25000m));
        bloqueado.Campo.Should().Be("aprovacao", "R$ 25.000 passa da alçada de R$ 10.000: pede aprovação antes de pagar");

        a.Usuario.EntrarComoGestor();
        (await tela.SalvarAlcadaAsync(null)).Mensagem.Should().Contain("desligada");
        (await tela.LerAsync()).LimiteDeAprovacao.Should().BeNull();
        a.Usuario.EntrarComoFinanceiro();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(conta, banco, new DateOnly(2026, 11, 12), 25000m))).Sucesso.Should().BeTrue("sem alçada, paga direto");
    }

    [FatoComBanco]
    public async Task Salvar_o_PIX_nao_apaga_os_dados_da_clinica_e_salvar_a_clinica_nao_apaga_o_PIX()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var tela = Integracoes(a);

        (await tela.SalvarClinicaAsync(new("Clínica Fictícia de Exemplo Ltda", "Clínica Fictícia", null, "Rua das Amostras, 100", "(00) 0000-0000"))).Ok.Should().BeTrue();
        var pix = await tela.SalvarPixAsync(new("financeiro@exemplo.invalid", "CLINICA FICTICIA", "CIDADE EXEMPLO"));
        pix.Ok.Should().BeTrue(pix.Mensagem);

        var lido = await tela.LerAsync();
        lido.Clinica.RazaoSocial.Should().Be("Clínica Fictícia de Exemplo Ltda", "salvar o PIX reescreve a configuração inteira e precisa levar o resto");
        lido.Clinica.NomeDeExibicao.Should().Be("Clínica Fictícia");
        lido.Clinica.Telefone.Should().Be("(00) 0000-0000");
        lido.Pix.Chave.Should().Be("financeiro@exemplo.invalid");

        (await tela.SalvarClinicaAsync(lido.Clinica with { Telefone = "(00) 0000-0001" })).Ok.Should().BeTrue();
        (await tela.LerAsync()).Pix.Chave.Should().Be("financeiro@exemplo.invalid");
    }

    [FatoComBanco]
    public async Task Feriado_municipal_cadastrado_pela_tela_aparece_na_lista_e_sai_ao_remover()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var tela = Integracoes(a);
        var dia = a.Relogio.Hoje.AddDays(26);

        (await tela.AdicionarFeriadoAsync(dia, "Padroeira (exemplo)", TipoDeFeriado.Nacional)).Erro("Tipo").Should().NotBeNull("nacional vem da lista oficial");
        (await tela.AdicionarFeriadoAsync(dia, "Padroeira (exemplo)", TipoDeFeriado.Municipal)).Ok.Should().BeTrue();

        var feriado = (await tela.LerAsync()).Feriados.Should().ContainSingle(f => f.Nome == "Padroeira (exemplo)").Subject;
        feriado.Tipo.Should().Be(TipoDeFeriado.Municipal);
        (await tela.RemoverFeriadoAsync(feriado.Id!.Value)).Ok.Should().BeTrue();
        (await tela.LerAsync()).Feriados.Should().NotContain(f => f.Nome == "Padroeira (exemplo)");
    }

    [FatoComBanco]
    public async Task Caixa_aberto_pela_tela_registra_sangria_para_o_banco_e_fecha_com_o_contado()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Pioneiro");
        await a.ContaAsync("Caixa da recepção", D.TipoDeContaFinanceira.CaixaFisico, 0m);
        var tela = new CaixaSobreOMotor(a.Servico<IServicoDeCaixa>(), a.Servico<IServicoDeCadastrosFinanceiros>());

        (await tela.LerAsync(a.Relogio.Hoje)).SaldoInicial.Should().Be(0m, "a gaveta começa vazia");
        (await tela.AbrirAsync(200m, null)).Ok.Should().BeFalse("contado diferente do esperado pede motivo");
        (await tela.AbrirAsync(200m, "Troco trazido do banco")).Ok.Should().BeTrue();
        (await tela.ContasParaTransferirAsync()).Should().ContainSingle(c => c.Id == banco);
        var sangria = await tela.SangriaAsync(150m, "Depósito no banco", banco, Guid.NewGuid());
        sangria.Ok.Should().BeTrue(sangria.Mensagem);
        var aberto = await tela.LerAsync(a.Relogio.Hoje);
        aberto.Estado.Should().Be(EstadoDoCaixa.Aberto);
        aberto.EsperadoEmDinheiro.Should().Be(50m);
        // G24: a sobra contada na abertura é "Diferença de caixa", não suprimento nem sangria; a sangria soma nas saídas.
        aberto.Movimentos.Should().ContainSingle(m => m.Tipo == TipoDeMovimentoDeCaixa.DiferencaDeCaixa && m.Valor == 200m);
        aberto.Movimentos.Should().ContainSingle(m => m.Tipo == TipoDeMovimentoDeCaixa.Sangria && m.Valor == -150m);
        aberto.Saidas.Should().Be(150m);

        // G2/G8 (teste do gestor, 24/11): a gaveta é uma da clínica; quem não abriu vê a gaveta aberta, de quem e desde quando.
        var (quemAbriu, idDeQuemAbriu) = (a.Usuario.Nome, a.Usuario.Id);
        a.Usuario.Entrar("Gestora Fictícia", [.. UsuarioFalso.TodasAsPermissoes]);
        var visto = await tela.LerAsync(a.Relogio.Hoje);
        (visto.Estado, visto.AbertoPor).Should().Be((EstadoDoCaixa.Aberto, quemAbriu), "não \"não aberto\" com o saldo da conta");
        visto.EsperadoEmDinheiro.Should().Be(50m);
        a.Usuario.Entrar(quemAbriu, [.. UsuarioFalso.TodasAsPermissoes], idDeQuemAbriu);

        (await tela.FecharAsync(50m, null)).Ok.Should().BeTrue();
        (await tela.LerAsync(a.Relogio.Hoje)).Estado.Should().Be(EstadoDoCaixa.Fechado);
    }

    [FatoComBanco]
    public async Task Editar_em_Cadastros_preserva_o_tipo_o_prazo_e_o_que_a_tela_nao_mostra()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var contrapartes = a.Servico<IServicoDeContrapartes>();
        var criado = await contrapartes.CriarAsync(new DadosDaContraparte(D.TipoDeContraparte.Convenio, "Convênio Fictício A", "Fictício A Saúde",
            null, null, null, "Rua Exemplo, 1", "observação de exemplo", 45));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        var cadastros = new CadastrosSobreOMotor(a.Servico<IServicoDeCadastrosFinanceiros>(), contrapartes, a.Relogio, Vazio);

        // A tela de Cadastros só conhece Cliente/Fornecedor e não mostra nome fantasia, observação nem prazo.
        var naTela = (await cadastros.ContrapartesAsync("Fictício A")).Single();
        var r = await cadastros.SalvarContraparteAsync(naTela with { Telefone = "(00) 90000-0001" });
        r.Ok.Should().BeTrue(r.Mensagem);

        var depois = await contrapartes.ObterAsync(criado.Valor);
        depois!.Tipo.Should().Be(D.TipoDeContraparte.Convenio, "editar não transforma convênio em paciente");
        depois.PrazoDeRecebimentoEmDias.Should().Be(45, "o faturamento vence pelo prazo do convênio");
        depois.NomeFantasia.Should().Be("Fictício A Saúde");
        depois.Observacao.Should().Be("observação de exemplo");
        depois.Telefone.Should().Contain("90000-0001");
    }
}
