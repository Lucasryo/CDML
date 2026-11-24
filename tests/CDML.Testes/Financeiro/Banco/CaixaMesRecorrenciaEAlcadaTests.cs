using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

public class CaixaMesRecorrenciaEAlcadaTests
{
    [FatoComBanco]
    public async Task Caixa_por_operador_abre_recebe_sangra_e_fecha_com_diferenca_registrada()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var caixa = await a.ContaAsync("Caixa da recepção · Ana", TipoDeContaFinanceira.CaixaFisico, 200m);
        var paciente = await a.ContraparteAsync("Paciente Teste Dinheiro");
        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, await a.CategoriaAsync("1.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(150m, new DateOnly(2026, 11, 12))]));
        a.Usuario.Entrar("Ana Recepção", PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"]);

        var semCaixa = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, caixa, new DateOnly(2026, 11, 12), 150m));
        semCaixa.Mensagem.Should().Contain("abra o seu caixa");

        var abertura = await a.Servico<IServicoDeCaixa>().AbrirAsync(caixa, 200m);
        abertura.Sucesso.Should().BeTrue(abertura.Mensagem);
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, caixa, new DateOnly(2026, 11, 12), 150m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeCaixa>().RegistrarSangriaAsync(banco, 250m)).Sucesso.Should().BeTrue();
        var demais = await a.Servico<IServicoDeCaixa>().RegistrarSangriaAsync(banco, 500m);
        demais.Mensagem.Should().Contain("O caixa tem R$ 100,00");

        var meu = await a.Servico<IServicoDeCaixa>().ObterMeuCaixaAsync();
        meu!.SaldoEsperado.Should().Be(100m);
        meu.Entradas.Should().Be(150m);
        meu.Saidas.Should().Be(250m);

        var semJustificativa = await a.Servico<IServicoDeCaixa>().FecharAsync(95m);
        semJustificativa.Campo.Should().Be("justificativa");
        var fechado = await a.Servico<IServicoDeCaixa>().FecharAsync(95m, "Troco dado a mais");
        fechado.Sucesso.Should().BeTrue(fechado.Mensagem);
        fechado.Valor!.Diferenca.Should().Be(-5m);
        var contas = await a.Servico<CDML.Aplicacao.Cadastros.IServicoDeCadastrosFinanceiros>().ListarContasAsync();
        contas.Single(c => c.Id == caixa).SaldoAtual.Should().Be(95m, "a diferença entra como movimento e o saldo bate com o contado");
        contas.Single(c => c.Id == banco).SaldoAtual.Should().Be(1250m);

        a.Usuario.Entrar("Outra Recepcionista", PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"]);
        var reabrir = await a.Servico<IServicoDeCaixa>().ReabrirAsync(fechado.Valor.SessaoId, "Contagem refeita");
        reabrir.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeCaixa>().ReabrirAsync(fechado.Valor.SessaoId, "Contagem refeita")).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task A_gaveta_e_uma_da_clinica_quem_opera_caixa_recebe_na_gaveta_aberta_por_outra_pessoa_com_trilha()
    {
        // Teste do gestor (24/11, G10; decisão do Chefe): a gaveta é UMA; o gestor recebe nela com o nome dele na trilha.
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var caixa = await a.ContaAsync("Gaveta fictícia da recepção", TipoDeContaFinanceira.CaixaFisico, 0m);
        var paciente = await a.ContraparteAsync("Paciente Teste Gaveta");
        var receita = await a.CategoriaAsync("1.01");
        var (_, p1) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(120m, new DateOnly(2026, 11, 12))]));
        var (_, p2) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Retorno", null, receita, new DateOnly(2026, 11, 1), [new ParcelaInformada(80m, new DateOnly(2026, 11, 12))]));
        a.Usuario.Entrar("Ana Recepção", PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"]);
        (await a.Servico<IServicoDeCaixa>().AbrirAsync(caixa, 0m)).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Bia Gestora", [PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Receber, PermissoesDoFinanceiro.OperarCaixa]);
        var gestora = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(p1, caixa, a.Relogio.Hoje, 120m));
        gestora.Sucesso.Should().BeTrue(gestora.Mensagem);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "caixa.lancamento-na-gaveta-da-clinica" && r.Resumo.Contains("Bia Gestora") && r.Resumo.Contains("Ana Recepção"))).Should().Be(1);

        a.Usuario.Entrar("Carla Sem Caixa", [PermissoesDoFinanceiro.Ver, PermissoesDoFinanceiro.Receber]);
        var semPermissao = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(p2, caixa, a.Relogio.Hoje, 80m));
        semPermissao.Mensagem.Should().Contain("Este caixa é de Ana Recepção");
    }

    [FatoComBanco]
    public async Task Mes_fechado_recusa_lancamento_e_correcao_entra_como_ajuste_no_mes_aberto()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var fornecedor = await a.ContraparteAsync("Lavanderia Exemplo", TipoDeContraparte.Fornecedor);
        var despesa = await a.CategoriaAsync("7.03");
        var (_, outubro) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Enxoval de outubro", null, despesa, new DateOnly(2026, 10, 1), [new ParcelaInformada(312.80m, new DateOnly(2026, 10, 20))]));
        var (_, novembro) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Enxoval de novembro", null, despesa, new DateOnly(2026, 11, 1), [new ParcelaInformada(300m, new DateOnly(2026, 11, 20))]));
        var pago = (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(outubro, banco, new DateOnly(2026, 10, 20), 312.80m))).Valor;

        a.Usuario.EntrarComoFinanceiro();
        (await a.Servico<IServicoDeFechamentoDeMes>().FecharAsync(2026, 10)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.EntrarComoGestor();
        var conferencia = await a.Servico<IServicoDeFechamentoDeMes>().ConferirAsync(2026, 10);
        conferencia.PodeFechar.Should().BeTrue();
        (await a.Servico<IServicoDeFechamentoDeMes>().FecharAsync(2026, 10)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeFechamentoDeMes>().FecharAsync(2026, 11)).Mensagem.Should().Contain("ainda não terminou");

        var recusado = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(novembro, banco, new DateOnly(2026, 10, 30), 300m));
        recusado.Motivo.Should().Be(MotivoDaFalha.PeriodoFechado);
        recusado.Mensagem.Should().StartWith("Outubro de 2026 está fechado: não dá para lançar com data de 30/10/2026.");
        recusado.Campo.Should().Be("data");
        var tituloNoFechado = await a.Servico<IServicoDeTitulos>().LancarAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Esquecido", null, despesa, new DateOnly(2026, 10, 1), [new ParcelaInformada(10m, new DateOnly(2026, 11, 30))]));
        tituloNoFechado.Motivo.Should().Be(MotivoDaFalha.PeriodoFechado);
        tituloNoFechado.Campo.Should().Be("competencia");

        var ajuste = await a.Servico<IServicoDeMovimentos>().EstornarAsync(pago, "Pago em duplicidade: banco devolveu");
        ajuste.Sucesso.Should().BeTrue("o estorno entra com data de hoje, no mês aberto, apontando para o original de outubro");
        var estorno = await a.Banco().Set<Movimento>().SingleAsync(m => m.Id == ajuste.Valor);
        estorno.Data.Should().Be(new DateOnly(2026, 11, 12));
        estorno.EstornoDeId.Should().Be(pago);
        var naDataFechada = await a.Servico<IServicoDeMovimentos>().EstornarAsync(pago, "x", new DateOnly(2026, 10, 31));
        naDataFechada.Sucesso.Should().BeFalse();

        a.Usuario.EntrarComoFinanceiro();
        (await a.Servico<IServicoDeFechamentoDeMes>().ReabrirAsync(2026, 10, "Nota atrasada")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeFechamentoDeMes>().ReabrirAsync(2026, 10, "")).Campo.Should().Be("motivo");
        (await a.Servico<IServicoDeFechamentoDeMes>().ReabrirAsync(2026, 10, "Nota do fornecedor chegou atrasada")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(novembro, banco, new DateOnly(2026, 10, 30), 300m))).Sucesso.Should().BeTrue();
        var meses = await a.Servico<IServicoDeFechamentoDeMes>().ListarAsync(3);
        meses.Single(m => m.Mes == 10).Historico.Should().Contain(h => h.Contains("Reaberto", StringComparison.Ordinal) && h.Contains("atrasada", StringComparison.Ordinal));
        // G16: a reabertura vai para a tela, não só para o histórico.
        meses.Single(m => m.Mes == 10).Reabertura.Should().NotBeNull();
        meses.Single(m => m.Mes == 10).Reabertura!.Motivo.Should().Be("Nota do fornecedor chegou atrasada");
        // D053: a lista começa no mês do primeiro movimento; nada de um ano de meses "em aberto" antes do uso.
        var primeiro = await a.Banco().Set<Movimento>().MinAsync(m => m.Data);
        var doAno = await a.Servico<IServicoDeFechamentoDeMes>().ListarAsync(12);
        doAno.Should().NotBeEmpty();
        doAno.Should().OnlyContain(m => new DateOnly(m.Ano, m.Mes, 1) >= new DateOnly(primeiro.Year, primeiro.Month, 1));
        doAno.Count.Should().BeLessThan(12);
    }

    [FatoComBanco]
    public async Task Caixa_aberto_impede_fechar_o_mes()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 1));
        await a.PlanoInicialAsync();
        var caixa = await a.ContaAsync("Caixa · teste", TipoDeContaFinanceira.CaixaFisico, 0m);
        a.Relogio.Hoje = new DateOnly(2026, 10, 30);
        (await a.Servico<IServicoDeCaixa>().AbrirAsync(caixa, 0m)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = new DateOnly(2026, 11, 2);
        var conferencia = await a.Servico<IServicoDeFechamentoDeMes>().ConferirAsync(2026, 10);
        conferencia.PodeFechar.Should().BeFalse();
        conferencia.Impedimentos.Should().Contain(i => i.Contains("caixa de Renata Gestora", StringComparison.Ordinal));
        // D061 (dossiê, 20/11): a frase diz desde quando, não "desde o mês".
        conferencia.Impedimentos.Should().Contain("O caixa de Renata Gestora está aberto desde 30/10: feche-o antes.");
    }

    [FatoComBanco]
    public async Task Recorrencia_gera_sem_duplicar_e_alterar_so_afeta_o_futuro()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var imobiliaria = await a.ContraparteAsync("Imobiliária Exemplo", TipoDeContraparte.Fornecedor);
        var aluguel = await a.CategoriaAsync("6.01");
        var criada = await a.Servico<IServicoDeRecorrencias>().CriarAsync(new NovaRecorrencia(NaturezaDoTitulo.Pagar, imobiliaria, "Aluguel", aluguel, 1850m, 10, 1, new DateOnly(2026, 11, 1)));
        criada.Sucesso.Should().BeTrue(criada.Mensagem);
        var geradas = await a.Banco().Set<Titulo>().CountAsync();
        geradas.Should().Be(4, "novembro a fevereiro: horizonte padrão de 3 meses a partir de 12/11");

        (await a.Servico<IServicoDeRecorrencias>().GerarPendentesAsync()).Valor.Should().Be(0);
        (await a.Servico<IServicoDeRecorrencias>().GerarPendentesAsync()).Valor.Should().Be(0);
        var ambas = await Task.WhenAll(a.Servico<IServicoDeRecorrencias>().GerarPendentesAsync(new DateOnly(2027, 6, 30)), a.Servico<IServicoDeRecorrencias>().GerarPendentesAsync(new DateOnly(2027, 6, 30)));
        ambas.Should().OnlyContain(r => r.Sucesso);
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(8, "rodar duas vezes ao mesmo tempo não duplica");
        var janeiro = await a.Banco().Set<Titulo>().SingleAsync(t => t.Competencia == new DateOnly(2027, 1, 1));
        janeiro.Parcelas[0].Vencimento.Should().Be(new DateOnly(2027, 1, 11), "10/01/2027 é domingo");

        var novembro = await a.Banco().Set<Titulo>().SingleAsync(t => t.Competencia == new DateOnly(2026, 11, 1));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(novembro.Parcelas[0].Id, banco, new DateOnly(2026, 11, 10), 1850m))).Sucesso.Should().BeTrue();
        var alterada = await a.Servico<IServicoDeRecorrencias>().AlterarAsync(criada.Valor, new AlteracaoDeRecorrencia("Aluguel reajustado", aluguel, 1950m, 5, new DateOnly(2026, 11, 1)));
        alterada.Valor.Should().Be(7, "novembro já foi pago e não muda; os outros 7 futuros mudam");

        var titulos = await a.Banco().Set<Titulo>().OrderBy(t => t.Competencia).ToListAsync();
        titulos[0].ValorTotal.Should().Be(1850m);
        titulos[0].Descricao.Should().Be("Aluguel");
        titulos.Skip(1).Should().OnlyContain(t => t.ValorTotal == 1950m && t.Descricao == "Aluguel reajustado");
        titulos[1].Parcelas[0].Vencimento.Should().Be(new DateOnly(2026, 12, 7), "05/12/2026 é sábado");

        var passado = await a.Servico<IServicoDeRecorrencias>().AlterarAsync(criada.Valor, new AlteracaoDeRecorrencia("x", aluguel, 1m, 5, new DateOnly(2026, 10, 1)));
        passado.Campo.Should().Be("aPartirDe");
        (await a.Servico<IServicoDeRecorrencias>().EncerrarAsync(criada.Valor, new DateOnly(2027, 3, 1))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<Titulo>().CountAsync(t => t.CanceladoEm != null)).Should().Be(3, "abril, maio e junho de 2027 saem");
        var lista = await a.Servico<IServicoDeRecorrencias>().ListarAsync();
        lista.Single().TitulosGerados.Should().Be(8);
        lista.Single().ProximoVencimento.Should().Be(new DateOnly(2026, 12, 7));
    }

    [FatoComBanco]
    public async Task Alcada_pagamento_acima_do_limite_espera_o_gestor()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento", saldoInicial: 20000m);
        var profissional = await a.ContraparteAsync("Dra. Exemplo Repasse", TipoDeContraparte.Profissional);
        var repasse = await a.CategoriaAsync("5.01");
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(1000m, null, null, null, null, null))).Sucesso.Should().BeTrue();
        var (_, grande) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, profissional, "Repasse de outubro", null, repasse, new DateOnly(2026, 10, 1), [new ParcelaInformada(8713.42m, new DateOnly(2026, 11, 20))]));
        var (_, pequeno) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, profissional, "Reembolso", null, repasse, new DateOnly(2026, 11, 1), [new ParcelaInformada(300m, new DateOnly(2026, 11, 20))]));

        a.Usuario.EntrarComoFinanceiro();
        var bloqueado = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(grande, banco, new DateOnly(2026, 11, 12), 8713.42m));
        bloqueado.Campo.Should().Be("aprovacao");
        bloqueado.Mensagem.Should().Contain("R$ 1.000,00").And.Contain("aprovação do gestor");
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(pequeno, banco, new DateOnly(2026, 11, 12), 300m))).Sucesso.Should().BeTrue();
        var lista = await a.Servico<IConsultasDoFinanceiro>().ListarTitulosAsync(new FiltroDeTitulos(NaturezaDoTitulo.Pagar, SituacaoNoFiltro.AguardandoAprovacao));
        lista.Pagina.Itens.Should().ContainSingle().Which.RotuloDaSituacao.Should().Be("Aguardando aprovação");
        lista.Contadores.AguardandoAprovacao.Should().Be(1);
        (await a.Servico<IServicoDeAprovacoes>().AprovarAsync(grande)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);

        a.Usuario.EntrarComoGestor();
        var pendentes = await a.Servico<IServicoDeAprovacoes>().ListarAsync();
        pendentes.Should().ContainSingle(p => p.ParcelaId == grande && p.Credor == "Dra. Exemplo Repasse");
        (await a.Servico<IServicoDeAprovacoes>().AprovarAsync(grande)).Sucesso.Should().BeTrue();

        a.Usuario.EntrarComoFinanceiro();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(grande, banco, new DateOnly(2026, 11, 12), 8713.42m))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "parcela.aprovada" && r.UsuarioNome == "Renata Gestora")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Recusa_do_gestor_bloqueia_e_fica_visivel_com_motivo()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento", saldoInicial: 20000m);
        var fornecedor = await a.ContraparteAsync("Equipamentos Exemplo", TipoDeContraparte.Fornecedor);
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(1000m, null, null, null, null, null))).Sucesso.Should().BeTrue();
        var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Aparelho", null, await a.CategoriaAsync("7.04"), new DateOnly(2026, 11, 1), [new ParcelaInformada(1287.90m, new DateOnly(2026, 11, 25))]));
        (await a.Servico<IServicoDeAprovacoes>().RecusarAsync(parcela, "Sem orçamento este mês")).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoFinanceiro();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, new DateOnly(2026, 11, 12), 1287.90m))).Mensagem.Should().Contain("recusou");
        (await a.Servico<IServicoDeAprovacoes>().ListarAsync(incluirRecusadas: true)).Single().MotivoDaRecusa.Should().Be("Sem orçamento este mês");
    }
}
