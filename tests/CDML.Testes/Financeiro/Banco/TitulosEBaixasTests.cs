using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

public class TitulosEBaixasTests
{
    private static async Task<(AmbienteComBanco A, Guid Banco, Guid Paciente, Guid Receita, Guid Fornecedor, Guid Despesa)> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        return (a, await a.ContaAsync("Banco Fictício · movimento"), await a.ContraparteAsync("Ana Teste Ferreira"), await a.CategoriaAsync("1.01"),
            await a.ContraparteAsync("Distribuidora Exemplo", TipoDeContraparte.Fornecedor), await a.CategoriaAsync("7.01"));
    }

    [FatoComBanco]
    public async Task Baixa_parcial_mantem_o_saldo_no_mesmo_titulo_com_novo_vencimento()
    {
        var (a, banco, paciente, receita, _, _) = await CenarioAsync();
        await using var _a = a;
        var (titulo, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta particular", "R-1", receita, new DateOnly(2026, 11, 1),
            [new ParcelaInformada(1287.50m, new DateOnly(2026, 11, 12))]));

        var r = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 5), 487.50m, NovoVencimentoDoSaldo: new DateOnly(2026, 11, 28)));

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var detalhe = await a.Servico<IConsultasDoFinanceiro>().ObterTituloAsync(titulo);
        detalhe!.Parcelas.Should().ContainSingle();
        detalhe.Parcelas[0].Saldo.Should().Be(800m);
        detalhe.Parcelas[0].Situacao.Should().Be(SituacaoDaParcela.EmParte);
        detalhe.Parcelas[0].RotuloDaSituacao.Should().Be("Recebido em parte");
        detalhe.Parcelas[0].Vencimento.Should().Be(new DateOnly(2026, 11, 30), "28/11/2026 é sábado e vai para o próximo dia útil");
        detalhe.Movimentos.Should().ContainSingle(m => m.Valor == 487.50m);
        detalhe.Historico.Should().Contain(h => h.Frase.Contains("parcial", StringComparison.Ordinal));
        var contas = await a.Servico<IServicoDeCadastrosFinanceiros>().ListarContasAsync();
        contas.Single(c => c.Id == banco).SaldoAtual.Should().Be(1487.50m);

        var resto = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 12), 800m));
        resto.Sucesso.Should().BeTrue(resto.Mensagem);
        (await a.Servico<IConsultasDoFinanceiro>().ObterTituloAsync(titulo))!.Parcelas[0].RotuloDaSituacao.Should().Be("Recebido");
    }

    [FatoComBanco]
    public async Task Lancamento_em_parcelas_ajusta_dia_util_e_duplo_clique_nao_lanca_duas_vezes()
    {
        var (a, _, _, _, fornecedor, despesa) = await CenarioAsync();
        await using var _a = a;
        var titulos = a.Servico<IServicoDeTitulos>();
        var simulacao = titulos.SimularParcelas(3500m, 3, new DateOnly(2026, 11, 14));
        simulacao.Parcelas.Select(p => p.Valor).Should().Equal(1166.68m, 1166.66m, 1166.66m);
        simulacao.Parcelas[0].Vencimento.Should().Be(new DateOnly(2026, 11, 16), "14/11 é sábado e 15/11 é feriado");
        simulacao.Aviso.Should().Contain("R$ 0,02").And.Contain("primeira parcela");

        var chave = Guid.NewGuid();
        var novo = new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Material de consumo · pedido 8841", "NF 8841", despesa, new DateOnly(2026, 11, 1),
            simulacao.Parcelas.Select(p => new ParcelaInformada(p.Valor, p.VencimentoCombinado)).ToList(), ChaveDeIdempotencia: chave);
        var primeira = await a.Servico<IServicoDeTitulos>().LancarAsync(novo);
        var segunda = await a.Servico<IServicoDeTitulos>().LancarAsync(novo);

        primeira.Sucesso.Should().BeTrue(primeira.Mensagem);
        segunda.Valor.Should().Be(primeira.Valor);
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(1);
        var lista = await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Pagar));
        lista.Pagina.Itens.Should().HaveCount(3);
        lista.Pagina.Itens.Select(i => i.Vencimento).Should().Equal(new DateOnly(2026, 11, 16), new DateOnly(2026, 12, 14), new DateOnly(2027, 1, 14));
        lista.Pagina.Itens[1].NumeroDaParcela.Should().Be(2);
        lista.Pagina.Itens[1].TotalDeParcelas.Should().Be(3);
        lista.SaldoDoFiltro.Should().Be(3500m);
    }

    [FatoComBanco]
    public async Task Duplo_clique_na_baixa_grava_um_movimento_so()
    {
        var (a, banco, paciente, receita, _, _) = await CenarioAsync();
        await using var _a = a;
        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(300m, new DateOnly(2026, 11, 12))]));
        var baixa = new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 12), 100m, ChaveDeIdempotencia: Guid.NewGuid());

        var resultados = await Task.WhenAll(
            a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(baixa),
            a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(baixa));

        resultados.Should().OnlyContain(r => r.Sucesso || r.Motivo == MotivoDaFalha.Conflito);
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(1);
        (await a.Banco().Set<Parcela>().SingleAsync()).ValorBaixado.Should().Be(100m);
        var repetida = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(baixa);
        repetida.Sucesso.Should().BeTrue();
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Estorno_cria_movimento_inverso_nunca_apaga_e_exige_permissao()
    {
        var (a, banco, paciente, receita, _, _) = await CenarioAsync();
        await using var _a = a;
        var (titulo, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(300m, new DateOnly(2026, 11, 12))]));
        var mov = (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 10), 300m))).Valor;

        a.Usuario.EntrarComoFinanceiro();
        var negado = await a.Servico<IServicoDeMovimentos>().EstornarAsync(mov, "engano");
        negado.Sucesso.Should().BeFalse();
        negado.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        negado.Mensagem.Should().Contain("gestor");

        a.Usuario.EntrarComoGestor();
        var estorno = await a.Servico<IServicoDeMovimentos>().EstornarAsync(mov, "Pix devolvido");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);

        var movimentos = await a.Banco().Set<Movimento>().OrderBy(m => m.RegistradoEm).ToListAsync();
        movimentos.Should().HaveCount(2);
        movimentos.Sum(m => m.Valor).Should().Be(0);
        movimentos.Single(m => m.Id == mov).EstornadoPorId.Should().Be(estorno.Valor);
        var detalhe = await a.Servico<IConsultasDoFinanceiro>().ObterTituloAsync(titulo);
        detalhe!.Saldo.Should().Be(300m);
        detalhe.Parcelas[0].Situacao.Should().Be(SituacaoDaParcela.Aberta);
        detalhe.Historico.Should().Contain(h => h.Motivo == "Pix devolvido");
        (await a.Servico<IServicoDeCadastrosFinanceiros>().ListarContasAsync()).Single().SaldoAtual.Should().Be(1000m);
    }

    [FatoComBanco]
    public async Task Sem_permissao_o_servico_recusa_com_frase_e_nao_grava_nada_nem_na_trilha()
    {
        var (a, banco, paciente, receita, _, _) = await CenarioAsync();
        await using var _a = a;
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();
        a.Usuario.Entrar("Pessoa Faturamento", PermissoesDoFinanceiro.SugestaoPorPerfil["Faturamento"]);

        var r = await a.Servico<IServicoDeTitulos>().LancarAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(10m, new DateOnly(2026, 11, 12))]));

        r.Sucesso.Should().BeFalse();
        r.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        r.Mensagem.Should().Be("Você não tem permissão para lançar contas. Peça ao gestor para liberar.");
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes);
        var leitura = () => a.Servico<IConsultasDoFinanceiro>().ObterPainelAsync();
        a.Usuario.Entrar("Sem Acesso", []);
        await leitura.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Trilha_e_gravada_no_mesmo_salvamento_com_quem_fez_login()
    {
        var (a, banco, paciente, receita, _, _) = await CenarioAsync();
        await using var _a = a;
        a.Usuario.Entrar("Camila Financeiro", PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"]);
        var (titulo, _) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(10m, new DateOnly(2026, 11, 12))]));

        var registro = await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.EntidadeId == titulo);
        registro.UsuarioNome.Should().Be("Camila Financeiro");
        registro.UsuarioId.Should().Be(a.Usuario.Id);
        registro.Acao.Should().Be("titulo.lancado");
        var t = await a.Banco().Set<Titulo>().SingleAsync();
        registro.Momento.Should().Be(t.CriadoEm);
    }

    [FatoComBanco]
    public async Task Erro_de_regra_volta_junto_do_campo_e_nada_fica_pela_metade()
    {
        var (a, banco, paciente, receita, _, despesa) = await CenarioAsync();
        await using var _a = a;
        var categoriaErrada = await a.Servico<IServicoDeTitulos>().LancarAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, despesa, new DateOnly(2026, 11, 1), [new ParcelaInformada(10m, new DateOnly(2026, 11, 12))]));
        categoriaErrada.Campo.Should().Be("categoria");
        categoriaErrada.Mensagem.Should().Contain("escolha uma categoria de receita");

        var multaAlta = await a.Servico<IServicoDeTitulos>().LancarAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(10m, new DateOnly(2026, 11, 12))], MultaPercentual: 10m));
        multaAlta.Campo.Should().Be("multa");
        multaAlta.Mensagem.Should().Contain("até 2%");

        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(100m, new DateOnly(2026, 11, 12))]));
        var acima = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 12), 150m));
        acima.Campo.Should().Be("valor");
        var futuro = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 13), 10m));
        futuro.Mensagem.Should().Contain("não pode ser futura");
        (await a.Banco().Set<Movimento>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<Parcela>().SingleAsync()).ValorBaixado.Should().Be(0);
    }

    [FatoComBanco]
    public async Task Cancelar_titulo_pede_motivo_e_sai_das_listas_em_aberto()
    {
        var (a, _, paciente, receita, _, _) = await CenarioAsync();
        await using var _a = a;
        var (titulo, _) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(100m, new DateOnly(2026, 11, 12))]));

        (await a.Servico<IServicoDeTitulos>().CancelarAsync(titulo, "")).Campo.Should().Be("motivo");
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(titulo, "Paciente desmarcou")).Sucesso.Should().BeTrue();

        var lista = await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Receber));
        lista.Pagina.Total.Should().Be(0);
        (await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Receber, SituacaoNoFiltro.Cancelados))).Pagina.Itens.Single().RotuloDaSituacao.Should().Be("Cancelado");
    }

    [FatoComBanco]
    public async Task Lancamento_a_vista_e_transferencia_e_tarifa_mexem_nos_saldos_certos()
    {
        var (a, banco, paciente, receita, _, _) = await CenarioAsync();
        await using var _a = a;
        var reserva = await a.ContaAsync("Banco Fictício · reserva", saldoInicial: 0m);
        var movimentos = a.Servico<IServicoDeMovimentos>();
        (await movimentos.LancarAVistaAsync(new LancamentoAVista(NaturezaDoTitulo.Receber, paciente, "Consulta paga na hora", receita, banco, new DateOnly(2026, 11, 12), 250m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().TransferirAsync(new TransferenciaInformada(banco, reserva, new DateOnly(2026, 11, 12), 500m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().LancarTarifaAsync(new TarifaInformada(banco, new DateOnly(2026, 11, 12), 12.90m, "Tarifa TED"))).Sucesso.Should().BeTrue();

        var contas = await a.Servico<IServicoDeCadastrosFinanceiros>().ListarContasAsync();
        contas.Single(c => c.Id == banco).SaldoAtual.Should().Be(1000m + 250m - 500m - 12.90m);
        contas.Single(c => c.Id == reserva).SaldoAtual.Should().Be(500m);
        var extrato = await a.Servico<IConsultasDoFinanceiro>().ObterExtratoDaContaAsync(banco, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        extrato!.SaldoAnterior.Should().Be(1000m);
        extrato.SaldoFinal.Should().Be(737.10m);
        extrato.Linhas.Should().HaveCount(3);
    }

    [FatoComBanco]
    public async Task Cadastros_validam_documento_e_consentimento_e_plano_inicial_nao_duplica()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var plano = a.Servico<IServicoDeCadastrosFinanceiros>();
        var primeira = await plano.CriarPlanoInicialAsync();
        var segunda = await a.Servico<IServicoDeCadastrosFinanceiros>().CriarPlanoInicialAsync();
        primeira.Valor.Should().BeGreaterThan(40);
        segunda.Valor.Should().Be(0);
        var arvore = await a.Servico<IServicoDeCadastrosFinanceiros>().ListarPlanoDeContasAsync();
        arvore[0].Codigo.Should().Be("1");
        arvore.Single(c => c.Codigo == "9.01").Papel.Should().Be(PapelDaCategoria.TarifasBancarias);
        arvore.Single(c => c.Codigo == "9.01").Nivel.Should().Be(2);

        var contrapartes = a.Servico<IServicoDeContrapartes>();
        var invalido = await contrapartes.CriarAsync(new DadosDaContraparte(TipoDeContraparte.Fornecedor, "Fornecedor Teste", null, "12ABC34501DE36", null, null, null, null, null));
        invalido.Campo.Should().Be("documento");
        var ok = await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(TipoDeContraparte.Fornecedor, "Fornecedor Teste", null, "12.ABC.345/01DE-35", "contato@exemplo.com.br", null, null, null, null));
        ok.Sucesso.Should().BeTrue(ok.Mensagem);
        var repetido = await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(TipoDeContraparte.Fornecedor, "Outro Nome", null, "12ABC34501DE35", null, null, null, null, null));
        repetido.Mensagem.Should().Contain("Fornecedor Teste");

        var semOrigem = await a.Servico<IServicoDeContrapartes>().RegistrarConsentimentoAsync(ok.Valor, new ConsentimentoInformado(true, false, false, null));
        semOrigem.Campo.Should().Be("consentimentoOrigem");
        var semTelefone = await a.Servico<IServicoDeContrapartes>().RegistrarConsentimentoAsync(ok.Valor, new ConsentimentoInformado(true, true, false, "ficha assinada"));
        semTelefone.Campo.Should().Be("consentimentoTelefone");
        (await a.Servico<IServicoDeContrapartes>().RegistrarConsentimentoAsync(ok.Valor, new ConsentimentoInformado(true, false, false, "ficha assinada na recepção"))).Sucesso.Should().BeTrue();
        var detalhe = await a.Servico<IServicoDeContrapartes>().ObterAsync(ok.Valor);
        detalhe!.ConsenteEmail.Should().BeTrue();
        detalhe.DocumentoFormatado.Should().Be("12.ABC.345/01DE-35");
        detalhe.ConsentimentoRegistradoPor.Should().Be("Renata Gestora");
        var busca = await a.Servico<IServicoDeContrapartes>().BuscarOpcoesAsync("fornec", null);
        busca.Should().ContainSingle();
        var conv = await a.ContraparteAsync("Convênio Exemplo Saúde", TipoDeContraparte.Convenio);
        (await a.Servico<IServicoDeContrapartes>().ObterAsync(conv))!.PrazoDeRecebimentoEmDias.Should().Be(30);
    }
}
