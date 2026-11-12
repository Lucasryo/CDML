using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Infraestrutura.Persistencia.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Regua = CDML.Dominio.Cobranca;

namespace CDML.Testes.Financeiro.Banco;

public class LeiturasParaCobrancaTests
{
    [FatoComBanco]
    public async Task Regua_le_so_contas_a_receber_com_contato_consentimento_saldo_e_situacao()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco Fictício · movimento");
        var consulta = await a.CategoriaAsync("1.01");
        var convenioCat = await a.CategoriaAsync("1.03");
        var paciente = (await a.Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(
            TipoDeContraparte.Paciente, "Paciente Teste Régua", null, null, "paciente@exemplo.com.br", "(11) 90000-0000", null, null, null))).Valor;
        (await a.Servico<IServicoDeContrapartes>().RegistrarConsentimentoAsync(paciente, new ConsentimentoInformado(false, true, false, "ficha assinada na recepção"))).Sucesso.Should().BeTrue();
        var convenio = await a.ContraparteAsync("Convênio Teste Régua", TipoDeContraparte.Convenio);
        var fornecedor = await a.ContraparteAsync("Fornecedor Teste Régua", TipoDeContraparte.Fornecedor);

        var (_, vencida) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Pacote fisioterapia", null, consulta, new DateOnly(2026, 10, 1),
            [new ParcelaInformada(300m, new DateOnly(2026, 10, 20)), new ParcelaInformada(300m, new DateOnly(2026, 12, 21))]));
        var (_, doConvenio) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, convenio, "Lote 0001", null, convenioCat, new DateOnly(2026, 11, 1), [new ParcelaInformada(5000m, new DateOnly(2026, 11, 16))]));
        var (_, quitada) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta paga", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(200m, new DateOnly(2026, 11, 10))]));
        var (canceladoId, cancelada) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta desmarcada", null, consulta, new DateOnly(2026, 11, 1), [new ParcelaInformada(150m, new DateOnly(2026, 11, 5))]));
        var (_, aPagar) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, "Material", null, await a.CategoriaAsync("7.01"), new DateOnly(2026, 11, 1), [new ParcelaInformada(90m, new DateOnly(2026, 11, 6))]));
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(vencida, banco, new DateOnly(2026, 11, 3), 100m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(quitada, banco, new DateOnly(2026, 11, 11), 200m))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(canceladoId, "Paciente desmarcou")).Sucesso.Should().BeTrue();

        var leitura = a.Servico<ILeituraDeTitulosParaCobranca>();
        var abertas = await leitura.ParcelasEmAbertoAsync(new DateOnly(2026, 11, 30));

        abertas.Select(p => p.ParcelaId).Should().Equal(vencida, doConvenio);
        var p1 = abertas[0];
        p1.Origem.Should().Be(Regua.OrigemDoTitulo.Particular);
        p1.DevedorId.Should().Be(paciente);
        p1.NomeDoDevedor.Should().Be("Paciente Teste Régua");
        p1.Email.Should().Be("paciente@exemplo.com.br");
        p1.Telefone.Should().Be("(11) 90000-0000");
        p1.AutorizaEmail.Should().BeFalse();
        p1.AutorizaWhatsApp.Should().BeTrue();
        p1.PediuParaNaoReceber.Should().BeFalse();
        p1.SaldoEmAberto.Should().Be(200m);
        p1.Vencimento.Should().Be(new DateOnly(2026, 10, 20));
        p1.Situacao.Should().Be(Regua.SituacaoDaParcela.EmAberto);
        p1.Descricao.Should().Be("Pacote fisioterapia · parcela 1 de 2");
        abertas[1].Origem.Should().Be(Regua.OrigemDoTitulo.Convenio);
        (await leitura.ParcelasEmAbertoAsync(new DateOnly(2026, 12, 31))).Should().HaveCount(3, "a segunda parcela do pacote vence em 21/12");

        var desconhecida = Guid.NewGuid();
        var situacoes = (await a.Servico<ILeituraDeTitulosParaCobranca>().SituacaoDasParcelasAsync([vencida, quitada, cancelada, aPagar, desconhecida])).ToDictionary(s => s.ParcelaId);
        situacoes.Keys.Should().BeEquivalentTo([vencida, quitada, cancelada], "conta a pagar e parcela desconhecida não voltam");
        situacoes[vencida].Should().Be(new Regua.SituacaoAtualDaParcela(vencida, Regua.SituacaoDaParcela.EmAberto, 200m, null, 100m));
        situacoes[quitada].Should().Be(new Regua.SituacaoAtualDaParcela(quitada, Regua.SituacaoDaParcela.Paga, 0m, new DateOnly(2026, 11, 11), 200m));
        situacoes[cancelada].Situacao.Should().Be(Regua.SituacaoDaParcela.Cancelada);
        (await a.Servico<ILeituraDeTitulosParaCobranca>().SituacaoDasParcelasAsync([])).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Dados_da_clinica_e_faixas_vem_da_configuracao_do_financeiro_e_o_que_falta_volta_nulo()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var vazio = await a.Servico<IDadosDaClinicaParaCobranca>().ObterAsync();
        vazio.RazaoSocial.Should().BeNull();
        vazio.Cnpj.Should().BeNull();
        vazio.Endereco.Should().BeNull();
        vazio.ChavePix.Should().BeNull();
        vazio.FaltasNaIdentificacao().Should().Equal("razão social", "CNPJ", "endereço");
        (await a.Servico<IFaixasDeAtrasoDaClinica>().ObterAsync()).LimitesSuperiores.Should().Equal(5, 15, 30, 60);

        var salvar = await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(
            null, "financeiro@clinica-exemplo.com.br", "Clínica Exemplo", "São Paulo", "12ABC34501DE35", "Rua Fictícia, 100 · São Paulo/SP",
            LimitesDasFaixasDeAtraso: [7, 30], NomeDaClinica: "Clínica Exemplo", RazaoSocial: "Clínica Exemplo Serviços Médicos Ltda", TelefoneDaClinica: "(11) 3000-0000"));
        salvar.Sucesso.Should().BeTrue(salvar.Mensagem);

        var dados = await a.Servico<IDadosDaClinicaParaCobranca>().ObterAsync();
        dados.Should().Be(new DadosDaClinicaParaCobranca("Clínica Exemplo", "(11) 3000-0000", "Clínica Exemplo Serviços Médicos Ltda", "12.ABC.345/01DE-35",
            "Rua Fictícia, 100 · São Paulo/SP", "financeiro@clinica-exemplo.com.br", "CLINICA EXEMPLO", "SAO PAULO"));
        dados.FaltasNaIdentificacao().Should().BeEmpty();
        (await a.Servico<IFaixasDeAtrasoDaClinica>().ObterAsync()).Faixas.Should().HaveCount(3);
        var vista = await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().ObterAsync();
        vista.RazaoSocial.Should().Be("Clínica Exemplo Serviços Médicos Ltda");

        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null, TelefoneDaClinica: "123"))).Campo.Should().Be("telefoneDaClinica");
    }

    [FatoComBanco]
    public async Task Tarefa_diaria_gera_as_recorrencias_como_usuario_de_sistema_sem_duplicar()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var imobiliaria = await a.ContraparteAsync("Imobiliária Exemplo", TipoDeContraparte.Fornecedor);
        (await a.Servico<IServicoDeRecorrencias>().CriarAsync(new NovaRecorrencia(NaturezaDoTitulo.Pagar, imobiliaria, "Aluguel", await a.CategoriaAsync("6.01"), 1850m, 10, 1, new DateOnly(2026, 11, 1)))).Sucesso.Should().BeTrue();
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(4);

        a.Relogio.Hoje = new DateOnly(2027, 1, 12);
        a.Usuario.Entrar("Sem Permissão", []);
        var tarefa = new TarefaDasRecorrencias(a.Escopos, new OpcoesDasTarefasDoFinanceiro(), NullLogger<TarefaDasRecorrencias>.Instance);

        (await tarefa.RodarUmaVezAsync(CancellationToken.None)).Should().Be(2, "até 12/04/2027 entram março e abril, sem depender de quem está logado");
        (await tarefa.RodarUmaVezAsync(CancellationToken.None)).Should().Be(0);
        (await a.Banco().Set<Titulo>().CountAsync()).Should().Be(6);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "recorrencia.gerada");
        trilha.UsuarioNome.Should().Be(TarefaDasRecorrencias.NomeDoUsuario);
        trilha.UsuarioId.Should().BeNull();
    }
}
