using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v92 (dono): o convênio que NÃO é operadora ANS (cartão de desconto ou assistência, como o da clínica). Sem registro ANS e sem
/// guia TISS: o atendimento é particular (paga no balcão, "Pago" ou "A receber no dia") pelo preço da tabela do convênio, com a
/// etiqueta dele. Sobre um PostgreSQL de verdade e dados fictícios. Hoje é quinta, 12/11/2026.
/// </summary>
public class ConvenioSemAnsNoBancoTests
{
    internal static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    private static readonly ProfissionalDaGuia Medica = new("Dra. Exemplo Cartão", "CRM", "654377", "SP", "225125");

    internal sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Cartao, Guid Operadora);

    /// <summary>Um particular a 280, o cartão sem ANS com a consulta a 173 e uma operadora ANS com a consulta a 151.</summary>
    internal static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional(Medica.Nome, "CRM", "654377", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar]);
        var categoria = await a.CategoriaAsync("1.01");
        var convenios = a.Servico<IServicoDeConvenios>();

        // Prova negativa no domínio: como operadora, o ANS vazio é recusado; marcado "não é operadora ANS", entra sem registro.
        var semRegistro = await convenios.CriarComCadastroAsync("Cartão Fictício Recusado", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria));
        (semRegistro.Sucesso, semRegistro.Campo).Should().Be((false, "registroAns"));
        var cartao = await convenios.CriarComCadastroAsync("Cartão Fictício Mais", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false));
        cartao.Sucesso.Should().BeTrue(cartao.Mensagem);
        var operadora = await convenios.CriarComCadastroAsync("Convênio Fictício Norte", null, new DadosDoConvenioDeFaturamento(Guid.Empty, "654388", categoria));
        operadora.Sucesso.Should().BeTrue(operadora.Mensagem);

        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        var de = new DateOnly(2026, 1, 1);
        foreach (var p in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, de),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (cartão)", 173m, de, null, null, cartao.Valor),
                 })
        {
            (await tabela.IncluirPrecoAsync(p)).Sucesso.Should().BeTrue();
        }

        (await tabela.DefinirContasAsync(banco, banco, categoria)).Sucesso.Should().BeTrue();
        (await convenios.IncluirPrecoAsync(new NovoPreco(operadora.Valor, "10101012", "Consulta em consultório", 151m, de))).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Cartão", null, new DateOnly(1979, 6, 3),
            RecepcaoNoBancoTests.Cpf("518237462"), SexoDoPaciente.Feminino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        return new Cenario(a, prof, paciente, cartao.Valor, operadora.Valor);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, DateOnly dia, int hora, Guid? convenio)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<List<Titulo>> TitulosAsync(AmbienteComBanco a, Guid agendamento)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(agendamento);
        return a.Banco().Set<Titulo>().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem != null && t.ChaveDeOrigem.StartsWith(chave) && t.CanceladoEm == null).ToListAsync();
    }

    [FatoComBanco]
    public async Task Convenio_sem_ANS_no_Agendar_e_no_balcao_e_particular_pela_tabela_dele_e_nao_gera_guia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        // A recepção vê o cartão na lista, marcado como "não é operadora ANS" (a tela diz "Particular pela tabela dele").
        var lista = await a.Servico<IServicoDePacientes>().ConveniosAsync();
        lista.Should().ContainSingle(x => x.ConvenioId == c.Cartao).Which.EhOperadoraAns.Should().BeFalse();
        lista.Should().ContainSingle(x => x.ConvenioId == c.Operadora).Which.EhOperadoraAns.Should().BeTrue();

        // Agendar: o preço previsto é o da tabela do cartão, e a marcação é particular com a etiqueta do cartão.
        var dia = Hoje.AddDays(6);
        (await a.Servico<IConsultasDaAgenda>().PrecoPrevistoAsync(c.Profissional, TipoDeAgendamento.Consulta, null, dia, c.Cartao)).Should().Be(173m);
        var id = await MarcarAsync(c, dia, 9, c.Cartao);
        var marcado = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == id);
        (marcado.ConvenioId, marcado.TabelaDoConvenioId).Should().Be(((Guid?)null, (Guid?)c.Cartao), "sem guia: particular com a tabela do cartão");
        var prevista = (await TitulosAsync(a, id)).Should().ContainSingle("a conta prevista do particular, como no Pago / A receber no dia").Subject;
        (prevista.ContraparteId, prevista.Parcelas.Single().Valor).Should().Be((c.Paciente, 173m), "em nome do paciente, pelo preço do cartão");

        a.Relogio.Hoje = dia;
        var naFila = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(dia)).Itens.Single(x => x.AgendamentoId == id);
        (naFila.Particular, naFila.AReceber, naFila.Convenio, naFila.TabelaDoConvenioId).Should().Be((true, true, "Particular · Cartão Fictício Mais", (Guid?)c.Cartao));

        // Balcão: chega, recebe os 173 e o atendido não deixa guia pendente.
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0003", null, null))).Sucesso.Should().BeTrue();
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        (await balcao.CobrancaAsync(id))!.ValorSugerido.Should().Be(173m);
        var r = await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 173m)], false, Guid.NewGuid()));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await TitulosAsync(a, id)).Should().ContainSingle().Which.Parcelas.Single().Saldo.Should().Be(0m);
        var atendido = await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        atendido.Valor!.Guia.Should().Be(GuiaDoAtendimento.NaoSeAplica);
        (await a.Banco().Set<Guia>().CountAsync(g => g.ConvenioId == c.Cartao)).Should().Be(0, "o cartão não gera guia TISS");
    }

    [FatoComBanco]
    public async Task Convenio_sem_ANS_fica_fora_do_TISS_e_a_operadora_continua_dentro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoFaturamento.Configurar]);
        var guias = a.Servico<IServicoDeGuias>();
        DadosDaGuia Guia(Guid convenio) => new(TipoDeGuia.Consulta, convenio, c.Paciente, "Paciente Exemplo Cartão", "0001234500", new DateOnly(2027, 6, 30),
            new DateOnly(2026, 11, 5), Medica, null, null, [("10101012", null, 1)], null, TipoDeConsulta.Primeira);

        var recusada = await guias.CriarAsync(Guia(c.Cartao));
        (recusada.Sucesso, recusada.Campo).Should().Be((false, "convenio"));
        recusada.Mensagem.Should().Contain("não é operadora ANS");
        (await guias.CriarAsync(Guia(c.Operadora))).Sucesso.Should().BeTrue("a operadora ANS segue no faturamento");

        // As telas do TISS (guias, nova guia) leem só as operadoras; a configuração de convênios mostra os dois.
        var todos = await a.Servico<IConsultasDoFaturamento>().ListarConveniosAsync();
        todos.Single(x => x.ConvenioId == c.Cartao).Should().Match<ItemDeConvenio>(x => !x.EhOperadoraAns && x.RegistroAns == "");
        var doTiss = await new CDML.Web.Ligacoes.GuiasSobreOMotor(a.Servico<IServicoDeGuias>(), a.Servico<IConsultasDoFaturamento>(), a.Servico<IConsultasDoFinanceiro>(),
            a.Servico<IServicoDeContrapartes>(), a.Servico<IServicoDeCadastrosDoFaturamento>(), a.Relogio).ConveniosAsync();
        doTiss.Select(x => x.ConvenioId).Should().Contain(c.Operadora).And.NotContain(c.Cartao);

        // A operadora com guia aberta não vira "sem ANS" (as guias ficariam pela metade).
        var dados = new DadosDoConvenioDeFaturamento((await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync(x => x.Id == c.Operadora)).ContraparteId, "",
            await a.CategoriaAsync("1.01"), EhOperadoraAns: false);
        var virar = await a.Servico<IServicoDeConvenios>().AlterarAsync(c.Operadora, dados);
        (virar.Sucesso, virar.Campo).Should().Be((false, "ehOperadoraAns"));
    }

    [FatoComBanco]
    public async Task Na_chegada_o_particular_passa_para_o_cartao_e_a_conta_acompanha_o_preco_dele()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = Hoje.AddDays(6);
        var id = await MarcarAsync(c, dia, 10, null);
        (await TitulosAsync(a, id)).Single().Parcelas.Single().Valor.Should().Be(280m);

        a.Relogio.Hoje = dia;
        var r = await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0003", null, null, TrocarConvenio: true, ConvenioId: c.Cartao));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == id);
        (depois.ConvenioId, depois.TabelaDoConvenioId).Should().Be(((Guid?)null, (Guid?)c.Cartao));
        var conta = (await TitulosAsync(a, id)).Should().ContainSingle("a mesma conta, sem segunda").Subject;
        conta.Parcelas.Single().Valor.Should().Be(173m, "a conta sem pagamento acompanha a tabela do cartão");
        (await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync(x => x.TituloId == conta.Id)).Should().Be(1, "o abatimento fica gravado com o motivo");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!.ValorSugerido.Should().Be(173m);
    }

    /// <summary>
    /// v109 (defeito da produção): marcado pela operadora ANS, na chegada a recepção troca "Vai por" para particular ou para o cartão
    /// sem ANS. A troca lança a conta prevista (Alinhar) e a chegada procurava a que faltava (LancarSeFaltar) no mesmo salvar: o banco
    /// ainda não via a primeira, entrava uma segunda com a mesma chave e a chegada caía em "Esta conta já foi lançada".
    /// </summary>
    [FatoComBanco]
    public async Task V109_na_chegada_a_operadora_vira_particular_ou_cartao_e_a_conta_entra_uma_vez_pela_tabela()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        // Um paciente por vez na operadora: a carência (uma consulta a cada 30 dias) recusa a segunda marcação; o cartão vem num 2º ciclo.
        foreach (var (dia, vaiPor, valor) in new[] { (Hoje.AddDays(6), (Guid?)null, 280m), (Hoje.AddDays(40), (Guid?)c.Cartao, 173m) })
        {
            a.Relogio.Hoje = Hoje;
            var id = await MarcarAsync(c, dia, 11, c.Operadora);
            (await TitulosAsync(a, id)).Should().BeEmpty("pela operadora, não há conta a receber do paciente");
            a.Relogio.Hoje = dia;
            var r = await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id,
                new ConferenciaDaChegada("(11) 90000-0003", null, null, TrocarConvenio: true, ConvenioId: vaiPor, PagamentoEscolhido: PagamentoNaChegada.Particular));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            var depois = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == id);
            (depois.Situacao, depois.ConvenioId, depois.TabelaDoConvenioId).Should().Be((SituacaoDoAgendamento.Chegou, (Guid?)null, vaiPor), "a chegada grava");
            var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
            (await a.Banco().Set<Titulo>().CountAsync(t => t.ChaveDeOrigem == chave)).Should().Be(1, "uma conta só, mesmo com a troca e a chegada no mesmo salvar");
            (await TitulosAsync(a, id)).Single().Parcelas.Single().Valor.Should().Be(valor, "pelo preço da tabela de quem paga");
            (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!.ValorSugerido.Should().Be(valor);
            (await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "recepcao.chegada" && r.EntidadeId == id).Select(r => r.Resumo).SingleAsync())
                .Should().Contain("pagamento escolhido na chegada: particular", "a resposta da recepção fica na trilha");
        }
    }

    /// <summary>
    /// v109 (dono, 03/12/2026: "perguntar sempre quando o paciente está cadastrado com convênio"): o particular com carteirinha ativa da
    /// operadora no cadastro. A chegada sabe a operadora e a carteirinha do dia (para perguntar); respondido "convênio", a conta prevista
    /// do particular sai (cancelada, nenhuma viva) e a chegada grava com a resposta na trilha.
    /// </summary>
    [FatoComBanco]
    public async Task V109_particular_com_carteirinha_no_cadastro_e_perguntado_e_vai_pelo_convenio_sem_conta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = Hoje.AddDays(6);
        (await a.Servico<IServicoDePacientes>().IncluirCarteirinhaAsync(c.Paciente, c.Operadora, "NORTE-0109", new DateOnly(2027, 6, 30))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDePacientes>().IncluirCarteirinhaAsync(c.Paciente, c.Cartao, "CARTAO-0109", null)).Sucesso.Should().BeTrue();
        var id = await MarcarAsync(c, dia, 15, null);
        (await TitulosAsync(a, id)).Should().ContainSingle("marcado particular, a conta prevista nasce");

        a.Relogio.Hoje = dia;
        var dados = (await a.Servico<IConsultasDaRecepcao>().PrepararChegadaAsync(id))!;
        (dados.ConvenioId, dados.ConvenioDoCadastroId, dados.NumeroDaCarteirinha).Should().Be(((Guid?)null, (Guid?)c.Operadora, "NORTE-0109"),
            "a operadora ANS do cadastro (o cartão sem ANS não conta), com a carteirinha do dia");

        var r = await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0003", "NORTE-0109", new DateOnly(2027, 6, 30),
            TrocarConvenio: true, ConvenioId: c.Operadora, PagamentoEscolhido: PagamentoNaChegada.Convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == id);
        (depois.Situacao, depois.ConvenioId).Should().Be((SituacaoDoAgendamento.Chegou, (Guid?)c.Operadora));
        (await TitulosAsync(a, id)).Should().BeEmpty("pelo convênio, a conta prevista do particular sai");
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.ChaveDeOrigem == chave)).Should().Be(0, "a cancelada libera a chave: nenhuma conta viva com ela");
        (await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao == "recepcao.chegada" && x.EntidadeId == id).Select(x => x.Resumo).SingleAsync())
            .Should().Contain("pagamento escolhido na chegada: convênio");

        // Sem carteirinha de operadora no cadastro, a chegada não pergunta (o particular puro).
        var semConvenio = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Sem Convênio", null, new DateOnly(1985, 2, 7),
            RecepcaoNoBancoTests.Cpf("418237461"), SexoDoPaciente.Masculino, "(11) 90000-0004", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        a.Relogio.Hoje = Hoje;
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(semConvenio, c.Profissional, dia, new TimeOnly(16, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        a.Relogio.Hoje = dia;
        (await a.Servico<IConsultasDaRecepcao>().PrepararChegadaAsync(marcado.Valor!.AgendamentoId))!.ConvenioDoCadastroId.Should().BeNull();
    }

    [FatoComBanco]
    public async Task A_carga_cria_o_convenio_sem_ANS_e_so_exige_o_registro_de_quem_diz_ser_operadora()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar,
            CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        var carga = a.Servico<IImportacaoPorPlanilha>();
        const string planilha = "tabela;tipo;especialidade;descrição;valor;ans;operadora\n"
            + "Assistência Fictícia Leste;consulta;Clínica geral;Consulta clínica (assistência);141,00;;\n"
            + "Plano Fictício Oeste;consulta;;Consulta (plano);127,00;;sim\n"
            + "Plano Fictício Sul;consulta;;Consulta (plano sul);129,00;12345;\n";

        var previa = await carga.PreverPrecosAsync(planilha);
        previa.Linhas.Select(l => l.Situacao).Should().Equal(SituacaoDaLinha.Pronta, SituacaoDaLinha.Erro, SituacaoDaLinha.Erro);
        previa.Linhas[1].Motivo.Should().Contain("é operadora ANS").And.Contain("registro ANS");
        previa.Linhas[2].Motivo.Should().Contain("registro ANS (6 números)", "a coluna ans preenchida diz que é operadora");
        previa.Cadastros.Should().ContainSingle(x => x.Contains("Assistência Fictícia Leste (não é operadora ANS)"));

        var feita = await carga.ImportarPrecosAsync(planilha);
        feita.Gravadas.Should().Be(1);
        var cadastro = await a.Banco().Set<Contraparte>().SingleAsync(p => p.Nome == "Assistência Fictícia Leste");
        var criado = await a.Banco().Set<ConvenioDeFaturamento>().SingleAsync(x => x.ContraparteId == cadastro.Id);
        (criado.EhOperadoraAns, criado.RegistroAns).Should().Be((false, ""));
        var precos = await a.Servico<IServicoDaTabelaDoParticular>().LerAsync(criado.Id);
        precos.Precos.Should().ContainSingle().Which.Valor.Should().Be(141m);
    }

    [Fact]
    public void A_planilha_diz_de_que_aba_e()
    {
        ImportacaoPorPlanilha.EhTabelaDePrecos(["tabela", "tipo", "especialidade", "descrição", "valor"]).Should().BeTrue();
        ImportacaoPorPlanilha.EhTabelaDePrecos(["nome", "nascimento", "cpf"]).Should().BeFalse();
        ImportacaoPorPlanilha.EhListaDePacientes(["Nome", "Data de nascimento", "CPF", "Telefone"]).Should().BeTrue();
        ImportacaoPorPlanilha.EhListaDePacientes(["tabela", "tipo", "descrição", "valor"]).Should().BeFalse();
        ImportacaoPorPlanilha.EhListaDePacientes(["nome"]).Should().BeFalse("só o nome pode ser a descrição de um preço");
    }
}
