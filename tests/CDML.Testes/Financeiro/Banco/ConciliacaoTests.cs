using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

public class ConciliacaoTests
{
    private const string Extrato =
        "2026-11-04;-315.40;PAG BOLETO DISTRIB EXEMPLO;FIT1\n" +
        "2026-11-09;-89.90;TARIFA PACOTE SERVICOS 10/2026;FIT2\n" +
        "2026-11-11;500.00;PIX RECEBIDO ANA T FERREIRA;FIT3\n" +
        "2026-11-08;347.20;PIX RECEBIDO ANTONIO RIBEIRO;FIT4\n" +
        "!LINHA SEM DATA\n" +
        "#saldo;1441.90\n";

    private static MemoryStream Arquivo(string texto) => new(Encoding.UTF8.GetBytes(texto));

    [FatoComBanco]
    public async Task Importa_sem_duplicar_sugere_pares_aprende_regra_e_explica_a_diferenca()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var ana = await a.ContraparteAsync("Ana Teste Ferreira");
        var fornecedor = await a.ContraparteAsync("Distribuidora Exemplo", TipoDeContraparte.Fornecedor);
        var (_, receber) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, ana, "Consulta", null, await a.CategoriaAsync("1.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(500m, new DateOnly(2026, 11, 11))]));
        var (_, pagar) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Material", null, await a.CategoriaAsync("7.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(315.40m, new DateOnly(2026, 11, 4))]));
        var recebimento = (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(receber, banco, new DateOnly(2026, 11, 12), 500m))).Valor;
        var pagamento = (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(pagar, banco, new DateOnly(2026, 11, 4), 315.40m))).Valor;

        // Prévia: nada gravado, o arquivo guardado como veio.
        var previa = await a.Servico<IServicoDeConciliacao>().LerExtratoAsync(banco, Arquivo(Extrato), "extrato-novembro.ofx", FormatoDeExtrato.Ofx);
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        previa.Valor!.Novas.Should().Be(4);
        previa.Valor.Recusadas.Should().Be(1);
        previa.Valor.Linhas.Should().Contain(l => l.Destino == DestinoDaLinhaNaPrevia.Recusada && l.Motivo == "Recusada: sem data");
        a.Arquivos.Arquivos.Should().ContainKey(previa.Valor.ChaveDoArquivo);
        (await a.Banco().Set<LinhaDoExtrato>().CountAsync()).Should().Be(0);

        var importacao = await a.Servico<IServicoDeConciliacao>().ConfirmarImportacaoAsync(banco, previa.Valor.ChaveDoArquivo, "extrato-novembro.ofx", FormatoDeExtrato.Ofx);
        importacao.Valor!.Novas.Should().Be(4);
        importacao.Valor.ComSugestao.Should().Be(2);

        // O mesmo arquivo de novo: nada entra duas vezes.
        var denovo = await a.Servico<IServicoDeConciliacao>().LerExtratoAsync(banco, Arquivo(Extrato), "extrato-novembro.ofx", FormatoDeExtrato.Ofx);
        denovo.Valor!.Novas.Should().Be(0);
        denovo.Valor.JaImportadas.Should().Be(4);
        (await a.Servico<IServicoDeConciliacao>().ConfirmarImportacaoAsync(banco, denovo.Valor.ChaveDoArquivo, "extrato-novembro.ofx", FormatoDeExtrato.Ofx)).Valor!.Novas.Should().Be(0);
        (await a.Banco().Set<LinhaDoExtrato>().CountAsync()).Should().Be(4);

        var visao = await a.Servico<IServicoDeConciliacao>().ObterAsync(banco, FiltroDaConciliacao.Todas);
        visao!.Sugeridas.Should().Be(2);
        visao.SemPar.Should().Be(2);
        var linhaAna = visao.Linhas.Single(l => l.Descricao.Contains("ANA", StringComparison.Ordinal));
        linhaAna.MelhorSugestao!.Lancamento.MovimentoId.Should().Be(recebimento);
        linhaAna.MelhorSugestao.Motivo.Should().Be("mesmo valor · lançado 1 dia depois · nome parecido");
        visao.Linhas.Single(l => l.Valor == -315.40m).MelhorSugestao!.Lancamento.MovimentoId.Should().Be(pagamento);

        (await a.Servico<IServicoDeConciliacao>().ConfirmarSugeridasAsync(banco)).Valor.Should().Be(2);
        (await a.Banco().Set<Movimento>().SingleAsync(m => m.Id == recebimento)).LinhaDoExtratoId.Should().NotBeNull();

        // Lançar a partir da linha: tarifa (aprende) e recebimento de quem não tinha conta lançada.
        var tarifa = visao.Linhas.Single(l => l.Descricao.StartsWith("TARIFA", StringComparison.Ordinal));
        var lancTarifa = await a.Servico<IServicoDeConciliacao>().LancarAPartirDaLinhaAsync(new LancamentoDaLinha(tarifa.LinhaId, ComoLancarALinha.Tarifa));
        lancTarifa.Sucesso.Should().BeTrue(lancTarifa.Mensagem);
        var antonio = await a.ContraparteAsync("Antonio Teste Ribeiro");
        var linhaAntonio = visao.Linhas.Single(l => l.Descricao.Contains("ANTONIO", StringComparison.Ordinal));
        var semCategoria = await a.Servico<IServicoDeConciliacao>().LancarAPartirDaLinhaAsync(new LancamentoDaLinha(linhaAntonio.LinhaId, ComoLancarALinha.AVista, antonio));
        semCategoria.Campo.Should().Be("categoria");
        (await a.Servico<IServicoDeConciliacao>().LancarAPartirDaLinhaAsync(new LancamentoDaLinha(linhaAntonio.LinhaId, ComoLancarALinha.AVista, antonio, await a.CategoriaAsync("1.01")))).Sucesso.Should().BeTrue();

        var depois = await a.Servico<IServicoDeConciliacao>().ObterAsync(banco, FiltroDaConciliacao.Todas);
        depois!.Conciliadas.Should().Be(4);
        depois.SaldoNoExtrato.Should().Be(1441.90m);
        depois.SaldoPeloSistema.Should().Be(941.90m, "o recebimento de 500 foi lançado em 12/11, depois do fim do extrato");
        depois.DiferencaAExplicar.Should().Be(500m);

        // Linha parecida num extrato seguinte: a regra aprendida sugere a classificação.
        var proximo = await a.Servico<IServicoDeConciliacao>().LerExtratoAsync(banco, Arquivo("2026-11-12;-89.90;TARIFA PACOTE SERVICOS 11/2026;FIT9\n"), "extrato-2.ofx", FormatoDeExtrato.Ofx);
        await a.Servico<IServicoDeConciliacao>().ConfirmarImportacaoAsync(banco, proximo.Valor!.ChaveDoArquivo, "extrato-2.ofx", FormatoDeExtrato.Ofx);
        var aResolver = await a.Servico<IServicoDeConciliacao>().ObterAsync(banco);
        var nova = aResolver!.Linhas.Single();
        nova.Classificacao.Should().NotBeNull();
        nova.Classificacao!.Categoria.Should().Be("Tarifas bancárias");
        (await a.Servico<IServicoDeConciliacao>().ListarRegrasAsync(banco)).Should().ContainSingle(r => r.Padrao == "TARIFA PACOTE SERVICOS");

        // Desfazer e ignorar ficam na trilha.
        (await a.Servico<IServicoDeConciliacao>().DesfazerAsync(linhaAna.LinhaId)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<Movimento>().SingleAsync(m => m.Id == recebimento)).LinhaDoExtratoId.Should().BeNull();
        (await a.Servico<IServicoDeConciliacao>().IgnorarAsync(nova.LinhaId, "")).Campo.Should().Be("motivo");
        (await a.Servico<IServicoDeConciliacao>().IgnorarAsync(nova.LinhaId, "Tarifa contestada com o banco")).Sucesso.Should().BeTrue();
        var procurados = await a.Servico<IServicoDeConciliacao>().ProcurarAsync(linhaAna.LinhaId);
        procurados.Should().Contain(p => p.MovimentoId == recebimento);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao.StartsWith("conciliacao.") || r.Acao == "extrato.importado")).Should().BeGreaterThanOrEqualTo(8);
    }

    [FatoComBanco]
    public async Task Par_manual_com_varios_lancamentos_precisa_somar_o_valor_da_linha()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var paciente = await a.ContraparteAsync("Paciente Cartão");
        var categoria = await a.CategoriaAsync("1.01");
        var ids = new List<Guid>();
        foreach (var valor in new[] { 400m, 500m, 313.40m })
        {
            var r = await a.Servico<IServicoDeMovimentos>().LancarAVistaAsync(new LancamentoAVista(NaturezaDoTitulo.Receber, paciente, "Venda no cartão", categoria, banco, new DateOnly(2026, 11, 8), valor));
            ids.Add(r.Valor);
        }

        var previa = await a.Servico<IServicoDeConciliacao>().LerExtratoAsync(banco, Arquivo("2026-11-10;1213.40;CRED MAQUININHA 08/11;M1\n"), "x.ofx", FormatoDeExtrato.Ofx);
        await a.Servico<IServicoDeConciliacao>().ConfirmarImportacaoAsync(banco, previa.Valor!.ChaveDoArquivo, "x.ofx", FormatoDeExtrato.Ofx);
        var linha = (await a.Servico<IServicoDeConciliacao>().ObterAsync(banco))!.Linhas.Single();
        linha.MelhorSugestao.Should().BeNull("nenhum lançamento sozinho tem o valor da linha");

        var errado = await a.Servico<IServicoDeConciliacao>().ConfirmarParAsync(linha.LinhaId, ids.Take(2).ToList());
        errado.Mensagem.Should().Contain("não bate");
        (await a.Servico<IServicoDeConciliacao>().ConfirmarParAsync(linha.LinhaId, ids)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConciliacao>().ObterAsync(banco, FiltroDaConciliacao.Conciliadas))!.Linhas.Single().Conciliados.Should().HaveCount(3);
        var estornar = await a.Servico<IServicoDeMovimentos>().EstornarAsync(ids[0], "teste");
        estornar.Mensagem.Should().Contain("desfaça a conciliação");
    }

    [FatoComBanco]
    public async Task Periodo_sobreposto_sem_FITID_e_FITID_repetido_nao_duplicam_nenhuma_linha()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var cartao = await a.ContaAsync("Cartão Fictício", TipoDeContaFinanceira.CartaoDeCredito, 0m);
        var conciliacao = a.Servico<IServicoDeConciliacao>();
        async Task<ResumoDaImportacao> ImportarAsync(string texto, string nome)
        {
            var previa = await a.Servico<IServicoDeConciliacao>().LerExtratoAsync(cartao, Arquivo(texto), nome, FormatoDeExtrato.Ofx);
            previa.Sucesso.Should().BeTrue(previa.Mensagem);
            return (await a.Servico<IServicoDeConciliacao>().ConfirmarImportacaoAsync(cartao, previa.Valor!.ChaveDoArquivo, nome, FormatoDeExtrato.Ofx)).Valor!;
        }

        // Arquivo 1: 01 a 03/11, duas compras iguais no mesmo dia, compra + IOF no mesmo FITID.
        const string primeiro =
            "2026-11-01;-50.00;PADARIA EXEMPLO;\n" +
            "2026-11-03;-12.00;CAFE EXEMPLO;\n" +
            "2026-11-03;-12.00;CAFE EXEMPLO;\n" +
            "2026-11-03;-100.00;LOJA ONLINE;X\n" +
            "2026-11-03;-3.80;IOF LOJA ONLINE;X#2\n";
        // Arquivo 2: 03 a 05/11, sobrepõe o dia 03 (mesmas linhas, mesma ordem) e traz um terceiro café.
        const string segundo =
            "2026-11-03;-12.00;CAFE EXEMPLO;\n" +
            "2026-11-03;-12.00;CAFE EXEMPLO;\n" +
            "2026-11-03;-100.00;LOJA ONLINE;X\n" +
            "2026-11-03;-3.80;IOF LOJA ONLINE;X#2\n" +
            "2026-11-05;-12.00;CAFE EXEMPLO;\n" +
            "2026-11-05;-30.00;FARMACIA EXEMPLO;\n";

        (await ImportarAsync(primeiro, "parte-1.ofx")).Novas.Should().Be(5);
        (await ImportarAsync(primeiro, "parte-1-de-novo.ofx")).Novas.Should().Be(0);
        var resumo = await ImportarAsync(segundo, "parte-2.ofx");
        resumo.Novas.Should().Be(2);
        resumo.JaImportadas.Should().Be(4);
        var linhas = (await conciliacao.ObterAsync(cartao, FiltroDaConciliacao.Todas))!.Linhas;
        linhas.Should().HaveCount(7);
        linhas.Count(l => l.Descricao == "CAFE EXEMPLO").Should().Be(3);
        linhas.Should().OnlyContain(l => l.Valor < 0, "o sinal do valor manda: compra no cartão é saída");
    }
}
