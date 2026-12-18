using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Infraestrutura.Arquivos;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

public class LeiturasReciboEPacoteTests
{
    /// <summary>Clínica fictícia em 12/11/2026, com contas vencidas, de hoje e futuras.</summary>
    private static async Task<(AmbienteComBanco A, Guid Banco, Guid ParcelaDeHoje, Guid MovimentoParcial)> ClinicaAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null, 3, 1))).Sucesso.Should().BeTrue();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var alfa = await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio);
        var beta = await a.ContraparteAsync("Convênio Beta Saúde", TipoDeContraparte.Convenio);
        var carlos = await a.ContraparteAsync("Carlos Teste Silva");
        var jose = await a.ContraparteAsync("José Teste Alves");
        var maria = await a.ContraparteAsync("Maria Teste Antiga");
        var lab = await a.ContraparteAsync("Laboratório Exemplo", TipoDeContraparte.Fornecedor);
        var imob = await a.ContraparteAsync("Imobiliária Exemplo", TipoDeContraparte.Fornecedor);
        var consulta = await a.CategoriaAsync("1.01");
        var convenio = await a.CategoriaAsync("1.03");
        NovoTitulo Receber(Guid quem, string desc, Guid cat, int mesCompetencia, decimal valor, DateOnly venc) =>
            new(NaturezaDoTitulo.Receber, quem, desc, null, cat, new DateOnly(2026, mesCompetencia, 1), [new ParcelaInformada(valor, venc)]);
        await a.TituloAsync(Receber(alfa, "Lote 0398", convenio, 10, 5000m, new DateOnly(2026, 10, 20)));
        await a.TituloAsync(Receber(carlos, "Consulta · recibo 1182", consulta, 11, 947.80m, new DateOnly(2026, 11, 6)));
        var (_, hoje) = await a.TituloAsync(Receber(jose, "Consulta · parcela", consulta, 11, 418.90m, new DateOnly(2026, 11, 12)));
        await a.TituloAsync(Receber(beta, "Lote 0411", convenio, 11, 8615.50m, new DateOnly(2026, 11, 16)));
        await a.TituloAsync(Receber(maria, "Consulta antiga", consulta, 8, 100m, new DateOnly(2026, 8, 10)));
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, lab, "Exames de outubro", null, await a.CategoriaAsync("7.02"), new DateOnly(2026, 10, 1), [new ParcelaInformada(478.35m, new DateOnly(2026, 11, 6))]));
        (await a.Servico<IServicoDeRecorrencias>().CriarAsync(new NovaRecorrencia(NaturezaDoTitulo.Pagar, imob, "Aluguel", await a.CategoriaAsync("6.01"), 1850m, 12, 1, new DateOnly(2026, 11, 1)))).Sucesso.Should().BeTrue();
        var parcial = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(hoje, banco, new DateOnly(2026, 11, 12), 200m));
        (await a.Servico<IServicoDeMovimentos>().LancarTarifaAsync(new TarifaInformada(banco, new DateOnly(2026, 11, 12), 12.90m))).Sucesso.Should().BeTrue();
        return (a, banco, hoje, parcial.Valor);
    }

    [FatoComBanco]
    public async Task Painel_responde_o_que_me_devem_o_que_vence_hoje_e_o_que_pede_acao()
    {
        var (a, _, _, _) = await ClinicaAsync();
        await using var _a = a;
        var p = await a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();

        p.AReceberVencido.Should().Be(new TotalComQuantidade(5000m, 1, new DateOnly(2026, 10, 20)));
        var abaVencidas = await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Receber, SituacaoNoFiltro.Vencidos));
        (abaVencidas.SaldoDoFiltro, abaVencidas.Pagina.Total).Should().Be((p.AReceberVencido.Valor, p.AReceberVencido.Quantidade), "o cartão é a aba Vencidas (convênio e empresa)");
        p.PacientesEmAberto.Should().Be(new TotalComQuantidade(947.80m + 100m, 2, new DateOnly(2026, 8, 10)),
            "o que pacientes deixaram em aberto há mais de 1 dia; o de hoje (José) fica fora");
        p.AReceberHoje.Valor.Should().Be(218.90m);
        p.APagarHoje.Should().Be(new TotalComQuantidade(1850m, 1, new DateOnly(2026, 11, 12)));
        p.APagarVencido.Valor.Should().Be(478.35m);
        p.SaldoNasContas.Should().Be(1000m + 200m - 12.90m);
        p.EntradasNoMes.Should().Be(200m);
        p.SaidasNoMes.Should().Be(12.90m);
        p.EntradasPrevistasNoMes.Should().Be(947.80m + 418.90m + 8615.50m);
        p.RecebidoDiaADia.Should().HaveCount(30);
        p.RecebidoDiaADia.Single(d => d.Dia == new DateOnly(2026, 11, 12)).Realizado.Should().Be(200m);
        p.AReceberDeConvenios.Select(c => c.Nome).Should().Equal("Convênio Beta Saúde", "Convênio Alfa Saúde");
        p.AReceberDeConvenios[1].TemVencido.Should().BeTrue();
        p.Pendencias.Select(x => x.Tipo).Should().Contain(["pagar-vencidas", "receber-vencidas", "configurar-pix"], "o convênio vencido segue; o paciente não conta (v115)");
        p.ProximoPasso.Should().NotBeNullOrWhiteSpace();
    }

    [FatoComBanco]
    public async Task Listas_resumo_e_inadimplencia_por_faixa()
    {
        var (a, _, _, _) = await ClinicaAsync();
        await using var _a = a;
        var consultas = a.Servico<IConsultasDoFinanceiro>();
        var receber = await consultas.ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Receber, TamanhoDaPagina: 3));
        receber.Contadores.Should().Be(new ContadoresDeTitulos(5, 1, 1, 0, 5, 0));
        receber.Pagina.Total.Should().Be(5);
        receber.Pagina.TotalDePaginas.Should().Be(2);
        receber.Pagina.Itens.Select(i => i.RotuloDaSituacao).Should().Equal("Em aberto", "Vencido", "Em aberto");   // v115: só o convênio fica "Vencido"; o paciente segue em aberto
        receber.SaldoDoFiltro.Should().Be(5000m + 947.80m + 218.90m + 8615.50m + 100m);
        var busca = await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Receber, SituacaoNoFiltro.Todos, "teste alves"));
        busca.Pagina.Itens.Single().RotuloDaSituacao.Should().Be("Recebido em parte");
        var convenios = await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Receber, TipoDeContraparte: TipoDeContraparte.Convenio));
        convenios.Pagina.Total.Should().Be(2);

        var resumo = await a.Servico<IConsultasDoFinanceiro>().ObterResumoAsync(NaturezaDoTitulo.Pagar, 2026, 11);
        resumo.VenceHoje.Valor.Should().Be(1850m);
        resumo.Vencido.Should().Be(new TotalComQuantidade(478.35m, 1, new DateOnly(2026, 11, 6)));
        resumo.EmAbertoNoMes.Valor.Should().Be(2328.35m);
        (await a.Servico<IConsultasDoFinanceiro>().ObterResumoAsync(NaturezaDoTitulo.Receber, 2026, 11)).BaixadoNoMes.Should().Be(200m);

        var inad = await a.Servico<IRelatoriosDoFinanceiro>().InadimplenciaAsync();
        inad.Total.Should().Be(5000m, "só o convênio fica em atraso (v115: não há conta de paciente vencida)");
        inad.Faixas.Select(f => (f.Rotulo, f.Valor, f.Quantidade)).Should().Equal(
            ("1 a 5 dias", 0m, 0), ("6 a 15 dias", 0m, 0), ("16 a 30 dias", 5000m, 1), ("31 a 60 dias", 0m, 0), ("Acima de 60 dias", 0m, 0));
        var antigas = await a.Servico<IRelatoriosDoFinanceiro>().InadimplenciaAsync(limitesDasFaixas: [30, 60, 90]);
        antigas.Faixas.Select(f => f.Valor).Should().Equal(5000m, 0m, 0m, 0m);
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null, LimitesDasFaixasDeAtraso: [10, 5]))).Campo.Should().Be("faixasDeAtraso");
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null, LimitesDasFaixasDeAtraso: [7, 30]))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().ObterAsync()).LimitesDasFaixasDeAtraso.Should().Equal(7, 30);
        (await a.Servico<IRelatoriosDoFinanceiro>().InadimplenciaAsync()).Faixas.Select(f => f.Rotulo).Should().Equal("1 a 7 dias", "8 a 30 dias", "Acima de 30 dias");
        inad.Devedores[0].Nome.Should().Be("Convênio Alfa Saúde");
        inad.Devedores[0].MaiorAtrasoEmDias.Should().Be(23);
        inad.Devedores[0].Faixa.Should().Be("16 a 30 dias");
        inad.Devedores[0].Parcelas.Should().Be(1);
        inad.Devedores[0].VencimentoMaisAntigo.Should().Be(new DateOnly(2026, 10, 20));
        (await a.Servico<IRelatoriosDoFinanceiro>().InadimplenciaAsync(tipo: TipoDeContraparte.Paciente)).Total.Should().Be(0m, "paciente nunca está em atraso");
    }

    [FatoComBanco]
    public async Task Previsao_soma_saldos_parcelas_abertas_e_recorrencias_nao_geradas_sem_contar_atrasado_a_receber()
    {
        var (a, _, _, _) = await ClinicaAsync();
        await using var _a = a;
        var p = await a.Servico<IRelatoriosDoFinanceiro>().PrevisaoDeCaixaAsync();

        p.SaldoHoje.Should().Be(1187.10m);
        p.VencidoAReceber.Should().Be(5000m);
        p.VencidoAPagar.Should().Be(478.35m);
        p.Dias[0].Saidas.Should().Be(478.35m + 1850m);
        p.Dias[0].Entradas.Should().Be(218.90m);
        p.SaldoEm30Dias.Should().Be(1187.10m - 478.35m + 218.90m - 1850m + 8615.50m);
        p.SaldoEm90Dias.Should().Be(1187.10m - 478.35m + 218.90m - 1850m + 8615.50m - 1850m - 1850m, "dezembro foi gerado e janeiro vem da recorrência ainda não gerada");
        p.MenorSaldo.Should().Be(1187.10m - 478.35m + 218.90m - 1850m);
        p.DiaDoMenorSaldo.Should().Be(new DateOnly(2026, 11, 12));
        p.MenorSaldo.Should().BeLessThanOrEqualTo(p.SaldoHoje, "G17: o menor saldo parte do saldo de agora");
    }

    [FatoComBanco]
    public async Task Fluxo_previsto_por_realizado_por_semana_e_resultado_do_mes_por_competencia()
    {
        var (a, _, _, _) = await ClinicaAsync();
        await using var _a = a;
        var fluxo = await a.Servico<IRelatoriosDoFinanceiro>().FluxoDeCaixaAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), AgrupamentoDoFluxo.Semana);
        fluxo.SaldoInicial.Should().Be(1000m);
        fluxo.Periodos.Select(x => x.Rotulo).Should().Equal("01 a 07/11", "08 a 14/11", "15 a 21/11", "22 a 28/11", "29 e 30/11");
        fluxo.EntradasPrevistas.Should().Be(9982.20m);
        fluxo.SaidasPrevistas.Should().Be(2328.35m);
        fluxo.Entraram.Should().Be(200m);
        fluxo.Sairam.Should().Be(12.90m);
        fluxo.Periodos[1].SaldoReal.Should().Be(1187.10m);
        fluxo.Periodos[2].SaldoReal.Should().BeNull("semana futura não tem saldo real");

        var r = await a.Servico<IRelatoriosDoFinanceiro>().ResultadoDoMesAsync(2026, 11);
        r.Receitas.Should().Be(9982.20m);
        r.Despesas.Should().Be(1862.90m);
        r.Resultado.Should().Be(8119.30m);
        r.ResultadoComparado.Should().Be(5000m - 478.35m);
        r.Linhas.Single(l => l.Codigo == "1").Valor.Should().Be(9982.20m);
        r.Linhas.Single(l => l.Codigo == "1.03").ValorComparado.Should().Be(5000m);
        r.Linhas.Single(l => l.Codigo == "9.01").Valor.Should().Be(12.90m);
        r.MesFechado.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Recibo_numeracao_sequencial_sem_repetir_com_pix_do_saldo_e_sem_efeito_apos_estorno()
    {
        var (a, banco, parcelaDeHoje, parcial) = await ClinicaAsync();
        await using var _a = a;
        var semPix = await a.Servico<IServicoDeRecibos>().GerarPixAsync(parcelaDeHoje);
        semPix.Mensagem.Should().Contain("Configuração do financeiro");

        var r1 = await a.Servico<IServicoDeRecibos>().EmitirAsync(parcial);
        r1.Sucesso.Should().BeTrue(r1.Mensagem);
        r1.Valor!.Numero.Should().Be(1);
        r1.Valor.ValorPorExtenso.Should().Be("duzentos reais");
        r1.Valor.Pagador.Should().Be("José Teste Alves");
        r1.Valor.SaldoRestanteDoTitulo.Should().Be(218.90m);
        r1.Valor.ValorDoTitulo.Should().Be(418.90m);
        r1.Valor.RecebidoAntes.Should().Be(0m);
        r1.Valor.PixDoSaldo.Should().BeNull();
        (await a.Servico<IServicoDeRecibos>().EmitirAsync(parcial)).Valor!.Numero.Should().Be(1, "o mesmo recebimento devolve o mesmo recibo");
        // Recibo formal: número no ano, código de conferência, 2ª via idêntica.
        r1.Valor.Identificacao.Should().MatchRegex(@"^0001/\d{4}$");
        r1.Valor.CodigoDeConferencia.Should().MatchRegex(@"^[2-9A-HJKMNP-Z]{4}-[2-9A-HJKMNP-Z]{6}$");
        var segundaVia = await a.Servico<IServicoDeRecibos>().ObterAsync(1);
        segundaVia.Should().BeEquivalentTo(r1.Valor, "a 2ª via sai igual à primeira");
        (await a.Servico<IServicoDeRecibos>().ConferirAsync(r1.Valor.CodigoDeConferencia!.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant()))!.Numero.Should().Be(1);
        (await a.Servico<IServicoDeRecibos>().ConferirAsync("ZZZZ-ZZZZZZ")).Should().BeNull();

        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, "financeiro@clinica-exemplo.com.br", "Clínica Exemplo", "São Paulo", null, "Rua Fictícia, 100"))).Sucesso.Should().BeTrue();
        var outro = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcelaDeHoje, banco, new DateOnly(2026, 11, 12), 18.90m));
        var r2 = await a.Servico<IServicoDeRecibos>().EmitirAsync(outro.Valor);
        r2.Valor!.Numero.Should().Be(2);
        r2.Valor.Identificacao.Should().MatchRegex(@"^0002/\d{4}$");
        r2.Valor.CodigoDeConferencia.Should().NotBe(r1.Valor.CodigoDeConferencia);
        (await a.Servico<IServicoDeRecibos>().CancelarAsync(2, "")).Sucesso.Should().BeFalse("cancelar pede motivo");
        (await a.Servico<IServicoDeRecibos>().CancelarAsync(2, "Emitido com o valor errado")).Sucesso.Should().BeTrue();
        var cancelado = (await a.Servico<IServicoDeRecibos>().ObterAsync(2))!;
        (cancelado.Cancelado, cancelado.MotivoDoCancelamento, cancelado.Identificacao).Should().Be((true, "Emitido com o valor errado", r2.Valor.Identificacao));
        (await a.Servico<IServicoDeRecibos>().CancelarAsync(2, "De novo")).Sucesso.Should().BeFalse("já cancelado");
        r2.Valor.RecebidoAntes.Should().Be(200m);
        r2.Valor.PixDoSaldo.Should().NotBeNull();
        a.Pix.Gerados.Last().Valor.Should().Be(200m);
        a.Pix.Gerados.Last().NomeDoRecebedor.Should().Be("CLINICA EXEMPLO");
        a.Pix.Gerados.Last().Identificador.Should().HaveLength(25);
        var cobranca = await a.Servico<IServicoDeRecibos>().GerarPixAsync(parcelaDeHoje);
        cobranca.Valor!.Valor.Should().Be(200m);

        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(parcial, "Pagamento devolvido")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeRecibos>().ObterAsync(1))!.SemEfeito.Should().BeTrue();
        var detalhe = await a.Servico<IConsultasDoFinanceiro>().ObterTituloAsync((await a.Servico<IServicoDeMovimentos>().SugerirBaixaAsync(parcelaDeHoje)).Valor!.TituloId);
        detalhe!.Movimentos.Single(m => m.MovimentoId == parcial).NumeroDoRecibo.Should().Be(1);
    }

    [FatoComBanco]
    public async Task Sugestao_de_baixa_preenche_juros_multa_e_conta()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var lab = await a.ContraparteAsync("Laboratório Exemplo", TipoDeContraparte.Fornecedor);
        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, lab, "Exames", null, await a.CategoriaAsync("7.02"), new DateOnly(2026, 10, 1),
            [new ParcelaInformada(478.35m, new DateOnly(2026, 11, 6))], MultaPercentual: 2m, JurosAoMesPercentual: 1m));
        var s = (await a.Servico<IServicoDeMovimentos>().SugerirBaixaAsync(parcela)).Valor!;
        s.MultaSugerida.Should().Be(9.57m);
        s.JurosSugeridos.Should().Be(0.96m);
        s.DiasDeAtraso.Should().Be(6);
        s.ContaSugeridaId.Should().Be(banco);
        s.Formas.Should().Contain(f => f.Rotulo == "Pix");
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, s.Data, s.Saldo, s.JurosSugeridos, s.MultaSugerida))).Sucesso.Should().BeTrue();
        var r = await a.Servico<IRelatoriosDoFinanceiro>().ResultadoDoMesAsync(2026, 11);
        r.Linhas.Single(l => l.Codigo == "9.03").Valor.Should().Be(10.53m, "juros e multa pagos entram no resultado pela data");
    }

    [FatoComBanco]
    public async Task Pacote_do_contador_traz_csv_do_mes_e_comprovantes()
    {
        var (a, _, _, parcial) = await ClinicaAsync();
        await using var _a = a;
        var anexo = await a.Servico<IServicoDeAnexos>().AnexarAsync(DonoDoAnexo.Movimento, parcial, new MemoryStream(Encoding.UTF8.GetBytes("comprovante fictício")), "comprovante pix.pdf", "application/pdf");
        anexo.Sucesso.Should().BeTrue(anexo.Mensagem);
        var repetido = await a.Servico<IServicoDeAnexos>().AnexarAsync(DonoDoAnexo.Movimento, parcial, new MemoryStream(Encoding.UTF8.GetBytes("comprovante fictício")), "copia.pdf", "application/pdf");
        repetido.Valor.Should().Be(anexo.Valor, "o mesmo arquivo no mesmo lançamento não duplica");
        var aberto = await a.Servico<IServicoDeAnexos>().AbrirAsync(anexo.Valor);
        aberto!.NomeOriginal.Should().Be("comprovante pix.pdf");

        a.Usuario.Entrar("Faturamento", UsuarioFalso.SoFatura);
        (await a.Servico<IServicoDoPacoteDoContador>().GerarAsync(2026, 11)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.EntrarComoGestor();
        var pacote = await a.Servico<IServicoDoPacoteDoContador>().GerarAsync(2026, 11);
        pacote.Sucesso.Should().BeTrue(pacote.Mensagem);
        pacote.Valor!.NomeDoArquivo.Should().Be("pacote-do-contador-2026-11.zip");
        using var zip = new ZipArchive(new MemoryStream(pacote.Valor.Conteudo));
        zip.Entries.Select(e => e.FullName).Should().Contain(["lancamentos-2026-11.csv", "titulos-competencia-2026-11.csv", "titulos-em-aberto-2026-11-30.csv", "plano-de-contas.csv", "LEIA-ME.txt"]);
        zip.Entries.Should().Contain(e => e.FullName.StartsWith("comprovantes/", StringComparison.Ordinal) && e.FullName.EndsWith("comprovante_pix.pdf", StringComparison.Ordinal));
        using var leitor = new StreamReader(zip.GetEntry("lancamentos-2026-11.csv")!.Open());
        var csv = await leitor.ReadToEndAsync();
        csv.Should().StartWith("Data;Conta;Tipo");
        csv.Should().Contain("200,00").And.Contain("-12,90");
        using var aberto2 = new StreamReader(zip.GetEntry("titulos-em-aberto-2026-11-30.csv")!.Open());
        (await aberto2.ReadToEndAsync()).Should().Contain("Convênio Alfa Saúde").And.Contain("218,90");
    }
}

public class InadimplenciaComVencimentoEfetivoTests
{
    [FatoComBanco]
    public async Task Vence_hoje_nao_e_atraso_e_dia_nao_util_conta_do_proximo_dia_util()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 10));
        await a.PlanoInicialAsync();
        var paciente = await a.ContraparteAsync("Convênio Teste Prazo", TipoDeContraparte.Convenio);
        var categoria = await a.CategoriaAsync("1.01");
        // v115 (dono, 06/12/2026): o paciente paga no ato; conta de paciente vencida não conta como atraso em nenhum número.
        var umPaciente = await a.ContraparteAsync("Paciente Teste Prazo");
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, umPaciente, "Paciente vencida", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(500m, new DateOnly(2026, 11, 2))]));
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Vence hoje", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(100m, new DateOnly(2026, 11, 10))]));
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Venceu ontem", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(40m, new DateOnly(2026, 11, 9))]));

        var hoje = await a.Servico<IRelatoriosDoFinanceiro>().InadimplenciaAsync();
        hoje.Total.Should().Be(40m, "o que vence hoje não está em atraso");
        hoje.Devedores.Single().MaiorAtrasoEmDias.Should().Be(1);
        hoje.Devedores.Single().Faixa.Should().Be("1 a 5 dias");

        // A clínica cadastra depois um feriado municipal em 09/11: o vencimento efetivo passa a ser 10/11 (hoje).
        a.Calendario.Feriados.Add(new DateOnly(2026, 11, 9));
        var comFeriado = await a.Servico<IRelatoriosDoFinanceiro>().InadimplenciaAsync();
        comFeriado.Total.Should().Be(0m, "vencimento em dia não útil passa para o próximo dia útil antes de contar o atraso");

        a.Relogio.Hoje = new DateOnly(2026, 11, 12);
        var depois = await a.Servico<IRelatoriosDoFinanceiro>().InadimplenciaAsync();
        depois.Devedores.Single().MaiorAtrasoEmDias.Should().Be(2, "conta de 10/11 (efetivo), não de 09/11");
        depois.Devedores.Single().Parcelas.Should().Be(2);
        depois.Devedores.Single().VencimentoMaisAntigo.Should().Be(new DateOnly(2026, 11, 10));
    }
}

public class ArmazenamentoEmDiscoTests
{
    [Fact]
    public void B49_criar_o_armazenamento_nao_mexe_no_disco_nem_falha_em_pasta_sem_escrita()
    {
        // A pasta só nasce na primeira gravação: abrir uma tela que injeta o armazenamento não pode cair por causa dela.
        var pasta = Path.Combine(Path.GetTempPath(), "cdml-b49-" + Guid.NewGuid().ToString("N"), "arquivos");
        var disco = new ArmazenamentoEmDisco(pasta);

        Directory.Exists(pasta).Should().BeFalse("nada foi gravado ainda");
        disco.Should().NotBeNull();
    }

    [Fact]
    public async Task Guarda_por_hash_nao_duplica_nao_sobrescreve_e_recusa_chave_estranha()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "cdml-arquivos-" + Guid.NewGuid().ToString("N"));
        try
        {
            var disco = new ArmazenamentoEmDisco(pasta);
            var a = await disco.GuardarAsync(new MemoryStream(Encoding.UTF8.GetBytes("nota fiscal fictícia")), "nota.pdf", "application/pdf");
            var b = await disco.GuardarAsync(new MemoryStream(Encoding.UTF8.GetBytes("nota fiscal fictícia")), "outro-nome.pdf", "application/pdf");

            b.Chave.Should().Be(a.Chave);
            a.Chave.Should().HaveLength(64);
            Directory.GetFiles(pasta, "*", SearchOption.AllDirectories).Should().ContainSingle();
            await using (var s = await disco.AbrirAsync(a.Chave))
            {
                using var leitor = new StreamReader(s!);
                (await leitor.ReadToEndAsync()).Should().Be("nota fiscal fictícia");
            }

            (await disco.AbrirAsync("../../etc/passwd")).Should().BeNull();
            (await disco.AbrirAsync(new string('a', 64))).Should().BeNull();
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }
}
