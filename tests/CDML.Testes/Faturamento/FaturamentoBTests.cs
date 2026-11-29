using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Faturamento;

public class FaturamentoBTests
{
    private const string Consulta = "10101012";
    private const string Exame = "40304361";
    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Teste", "CRM", "123456", "SP", "225125");

    private sealed record Cenario(AmbienteComBanco A, Guid Convenio, Guid Contraparte, Guid Paciente);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var contraparte = await a.ContraparteAsync("Convênio Alfa Saúde", TipoDeContraparte.Convenio);
        var paciente = await a.ContraparteAsync("Paciente Teste Convênio");
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "123456", await a.CategoriaAsync("1.03")))).Valor;
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Consulta, "Consulta em consultório", 150m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(convenio, Exame, "Exame fictício", 80m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        return new Cenario(a, convenio, contraparte, paciente);
    }

    private static DadosDaGuia Dados(Cenario c, DateOnly atendimento, string codigo, string? carteirinha = "0001234500") =>
        new(TipoDeGuia.Consulta, c.Convenio, c.Paciente, "Paciente Teste Convênio", carteirinha, new DateOnly(2027, 6, 30), atendimento, Medica, null, null,
            [(codigo, null, 1)], null, TipoDeConsulta.Primeira);

    [FatoComBanco]
    public async Task Lista_traz_a_quantidade_de_pendencias_e_filtra_so_com_pendencia_e_por_data_da_baixa()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var completa = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, new DateOnly(2026, 11, 5), Consulta))).Valor;
        var comDuas = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, new DateOnly(2026, 11, 6), "99999999", carteirinha: null))).Valor;
        var baixada = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, new DateOnly(2026, 11, 7), Consulta))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(baixada)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(baixada, "P-1")]))).Sucesso.Should().BeTrue();

        var todas = await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias());
        var porId = todas.Pagina.Itens.ToDictionary(l => l.GuiaId);
        porId[completa].QuantidadeDePendencias.Should().Be(0);
        porId[comDuas].QuantidadeDePendencias.Should().Be(2, "sem carteirinha e procedimento sem preço");
        porId[baixada].QuantidadeDePendencias.Should().Be(0, "guia baixada não tem conferência");

        var soComPendencia = await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(new FiltroDeGuias(SoComPendencia: true));
        soComPendencia.Pagina.Itens.Should().ContainSingle().Which.GuiaId.Should().Be(comDuas);
        soComPendencia.Pagina.Total.Should().Be(1);

        var periodo = new FiltroDeGuias(BaixadaDe: new DateOnly(2026, 11, 12), BaixadaAte: new DateOnly(2026, 11, 12));
        (await a.Servico<IConsultasDoFaturamento>().ListarGuiasAsync(periodo)).Pagina.Itens.Should().ContainSingle().Which.GuiaId.Should().Be(baixada);
        var totais = await a.Servico<IConsultasDoFaturamento>().TotaisPorSituacaoAsync(periodo);
        totais.Single(t => t.Situacao == SituacaoDaGuia.Baixada).Should().Be(new TotalPorSituacaoDaGuia(SituacaoDaGuia.Baixada, "Registrada · aguardando pagamento", 1, 150m));
        totais.Single(t => t.Situacao == SituacaoDaGuia.Rascunho).Quantidade.Should().Be(0, "o período pela baixa deixa de fora o que não foi baixado");
        var porAtendimento = await a.Servico<IConsultasDoFaturamento>().TotaisPorSituacaoAsync(new FiltroDeGuias(AtendimentoDe: new DateOnly(2026, 11, 5), AtendimentoAte: new DateOnly(2026, 11, 6)));
        porAtendimento.Single(t => t.Situacao == SituacaoDaGuia.Rascunho).Should().Be(new TotalPorSituacaoDaGuia(SituacaoDaGuia.Rascunho, "Rascunho", 2, 150m));
    }

    [FatoComBanco]
    public async Task Conferir_o_numero_do_portal_sem_gravar()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var primeira = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, new DateOnly(2026, 11, 5), Consulta))).Valor;
        var segunda = (await a.Servico<IServicoDeGuias>().CriarAsync(Dados(c, new DateOnly(2026, 11, 6), Consulta))).Valor;
        (await a.Servico<IServicoDeGuias>().MarcarProntaAsync(primeira)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeGuias>().BaixarAsync(new LoteDeBaixa(new DateOnly(2026, 11, 12), [new BaixaDeGuia(primeira, "P-1")]))).Sucesso.Should().BeTrue();
        var numeroDaPrimeira = (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(primeira))!.Numero;

        var guias = a.Servico<IServicoDeGuias>();
        (await guias.ConferirNumeroDoPortalAsync(segunda, " ")).Should().StartWith("Informe o número que o portal da operadora gerou");
        (await guias.ConferirNumeroDoPortalAsync(segunda, new string('9', 21))).Should().Be("O número do portal passa de 20 caracteres (limite do TISS): confira.");
        (await guias.ConferirNumeroDoPortalAsync(segunda, "P-1")).Should().Be($"Este número do portal já está na guia {numeroDaPrimeira} do mesmo convênio: confira o número.");
        (await guias.ConferirNumeroDoPortalAsync(segunda, "P-2")).Should().BeNull();
        (await guias.ConferirNumeroDoPortalAsync(primeira, "P-1")).Should().BeNull("o próprio número da guia não conta como repetido");
        (await a.Servico<IConsultasDoFaturamento>().ObterGuiaAsync(segunda))!.NumeroNoPortal.Should().BeNull("conferir não grava");
    }

    [FatoComBanco]
    public async Task Historico_de_preco_traz_quem_incluiu_e_quem_encerrou()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Outra Gestora", UsuarioFalso.TodasAsPermissoes);
        (await a.Servico<IServicoDeConvenios>().IncluirPrecoAsync(new NovoPreco(c.Convenio, Exame, "Exame fictício", 95m, new DateOnly(2026, 11, 5)))).Sucesso.Should().BeTrue();

        var tabela = (await a.Servico<IConsultasDoFaturamento>().ObterConvenioAsync(c.Convenio))!.Tabela.Where(t => t.CodigoTuss == Exame).ToList();
        var novo = tabela.Single(t => t.VigenteAte is null);
        novo.IncluidoPor.Should().Be("Outra Gestora");
        novo.IncluidoEm.Should().NotBeNull();
        novo.EncerradoPor.Should().BeNull();
        var antigo = tabela.Single(t => t.VigenteAte is not null);
        antigo.IncluidoPor.Should().Be("Renata Gestora");
        antigo.EncerradoPor.Should().Be("Outra Gestora", "o preço novo fechou a vigência do antigo");
        antigo.EncerradoEm.Should().NotBeNull();
        antigo.VigenteAte.Should().Be(new DateOnly(2026, 11, 4));
    }

    [FatoComBanco]
    public async Task Carteirinha_por_convenio_e_profissional_da_clinica_preenchem_a_nova_guia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var betaContraparte = await a.ContraparteAsync("Convênio Beta Saúde", TipoDeContraparte.Convenio);
        var beta = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(betaContraparte, "654321", await a.CategoriaAsync("1.03")))).Valor;

        var sem = await cadastros.PreencherNovaGuiaAsync(c.Paciente);
        sem!.Carteirinha.Should().BeNull("sem carteirinha cadastrada, o campo fica vazio");
        sem.ConvenioId.Should().BeNull();

        var antiga = (await cadastros.IncluirCarteirinhaAsync(new DadosDaCarteirinha(c.Paciente, c.Convenio, "0001111100", new DateOnly(2026, 6, 30)))).Valor;
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().DefinirCarteirinhaAtivaAsync(antiga, false)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().IncluirCarteirinhaAsync(new DadosDaCarteirinha(c.Paciente, c.Convenio, "0002222200", new DateOnly(2027, 6, 30)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().IncluirCarteirinhaAsync(new DadosDaCarteirinha(c.Paciente, c.Convenio, "0002222200", null))).Campo.Should().Be("numero");
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().IncluirCarteirinhaAsync(new DadosDaCarteirinha(fornecedor, c.Convenio, "1", null))).Campo.Should().Be("paciente");

        var umConvenio = await a.Servico<IServicoDeCadastrosDoFaturamento>().PreencherNovaGuiaAsync(c.Paciente);
        umConvenio!.ConvenioId.Should().Be(c.Convenio, "só há carteirinha ativa num convênio");
        (umConvenio.Carteirinha, umConvenio.ValidadeDaCarteirinha).Should().Be(("0002222200", new DateOnly(2027, 6, 30)));
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().ListarCarteirinhasAsync(c.Paciente, incluirInativas: true)).Should().HaveCount(2);

        (await a.Servico<IServicoDeCadastrosDoFaturamento>().IncluirCarteirinhaAsync(new DadosDaCarteirinha(c.Paciente, beta, "BETA-9", null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().PreencherNovaGuiaAsync(c.Paciente))!.ConvenioId.Should().BeNull("com dois convênios, não se adivinha");
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().PreencherNovaGuiaAsync(c.Paciente, beta))!.Carteirinha.Should().Be("BETA-9");

        var invalido = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo", "CRX", "123", "SP", "225125"));
        invalido.Campo.Should().Be("conselho");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Cadastro", "crm", "123456", "sp", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Outro Nome", "CRM", "123456", "SP", "225125"))).Campo.Should().Be("numeroNoConselho");
        var lista = await a.Servico<IServicoDeCadastrosDoFaturamento>().ListarProfissionaisAsync();
        lista.Single().Should().Be(new ItemDeProfissional(prof.Valor, "Dra. Exemplo Cadastro", "CRM", "123456", "SP", "225125", "Clínica geral", null, true));

        var preenchida = await a.Servico<IServicoDeCadastrosDoFaturamento>().PreencherNovaGuiaAsync(c.Paciente, c.Convenio, prof.Valor);
        preenchida!.Profissional.Should().Be(new ProfissionalDaGuia("Dra. Exemplo Cadastro", "CRM", "123456", "SP", "225125"));
        a.Usuario.EntrarComoQuemSoFatura();
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("X", "CRM", "999", "SP", "225125"))).Motivo.Should().Be(CDML.Aplicacao.Financeiro.MotivoDaFalha.SemPermissao);
        (await a.Servico<IServicoDeCadastrosDoFaturamento>().IncluirCarteirinhaAsync(new DadosDaCarteirinha(c.Paciente, beta, "BETA-10", null))).Sucesso.Should().BeTrue("quem só fatura (perfil da clínica) cadastra carteirinha");
    }
}
