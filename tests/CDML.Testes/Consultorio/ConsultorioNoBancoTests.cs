using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// O consultório sobre o motor e um PostgreSQL de verdade (dados fictícios): a fila do profissional, a chamada no painel, a
/// evolução imutável com adendo, prescrição, atestado, declaração, pedido de exame, anexos, a cobrança particular no balcão,
/// o convênio com guia pendente e a LGPD (quem lê o prontuário). Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private const string Consulta = "10101012";
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Chamar, PermissoesDaRecepcao.VerPainel, PermissoesDaRecepcao.ReceberNoBalcao,
        PermissoesDoConsultorio.Anexar,
    ];

    private static readonly string[] DoProfissional =
    [
        PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDoConsultorio.Atender, PermissoesDoConsultorio.VerProntuario,
        PermissoesDoConsultorio.Anexar,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Usuario, Guid OutroProfissional, Guid OutroUsuario, Guid Paciente, Guid Sala, Guid Convenio);

    private static ServicoDoConsultorio Atos(AmbienteComBanco a) =>
        new ServicoDoConsultorio(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, new CobrancaPelaTabelaDoParticular());

    private static ConsultasDoConsultorio Leituras(AmbienteComBanco a) =>
        new ConsultasDoConsultorio(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos);

    private static void Recepcao(Cenario c) => c.A.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static void Dra(Cenario c) => c.A.Usuario.Entrar("Dra. Ana Exemplo", DoProfissional, c.Usuario);

    private static void Gerente(Cenario c) => c.A.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, .. DoProfissional], Guid.NewGuid());

    private static void OutroDr(Cenario c) => c.A.Usuario.Entrar("Dr. Bruno Exemplo", DoProfissional, c.OutroUsuario);

    private static async Task<Guid> UsuarioAsync(AmbienteComBanco a, string nome, string email)
    {
        var perfil = new Perfil("Profissional " + nome, false, PerfilDePartida.Profissional, DoProfissional);
        var usuario = new Usuario(nome, email, perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = a.Banco();
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();
        return usuario.Id;
    }

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var contraparte = await a.ContraparteAsync("Convênio Gama Exemplo", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "765432", await a.CategoriaAsync("1.03")))).Valor;
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var prof = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Ana Exemplo", "CRM", "112233", "SP", "225125", "Clínica geral"))).Valor;
        var outro = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dr. Bruno Exemplo", "CRM", "445566", "SP", "225125", "Clínica geral"))).Valor;
        var usuario = await UsuarioAsync(a, "Dra. Ana Exemplo", "dra.ana@clinica.exemplo");
        var outroUsuario = await UsuarioAsync(a, "Dr. Bruno Exemplo", "dr.bruno@clinica.exemplo");

        // O financeiro cadastra a tabela do particular (consulta a R$ 280,00).
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m,
            new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        var agenda = a.Servico<IServicoDaAgenda>();
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await agenda.DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, Consulta, usuario))).Sucesso.Should().BeTrue(); }); // ligar é do Master (dono, 19/11)
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await agenda.DefinirGradeAsync(new DadosDaGrade(outro, 30, turnos, Consulta, outroUsuario))).Sucesso.Should().BeTrue(); }); // ligar é do Master (dono, 19/11)
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Lívia Exemplo Prado", null, new DateOnly(1990, 5, 20), null,
            SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        var fila = a.Servico<IServicoDaFila>();
        var sala = (await fila.CriarSalaAsync("Consultório 3")).Valor;
        (await fila.DefinirAtendimentoAsync(prof, false, sala)).Sucesso.Should().BeTrue();
        return new Cenario(a, prof, usuario, outro, outroUsuario, paciente.Valor, sala, convenio);
    }

    private static async Task<Guid> ChegouAsync(Cenario c, int hora, Guid? convenio = null)
    {
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        return marcado.Valor.AgendamentoId;
    }

    private static EvolucaoInformada Evolucao(string texto = "Paciente com dor de garganta há 2 dias. Orofaringe hiperemiada. Conduta sintomática.") =>
        new("Dor de garganta", "Sem febre medida em casa.", new SinaisVitais(120, 80, 76, 37.4m, 98, 62.5m, 165), texto, "J02.9");

    [FatoComBanco]
    public async Task B50_receita_atestado_alergia_e_central_saem_com_o_nome_do_profissional_e_nao_o_do_usuario()
    {
        // Produção de teste (19/11): o usuário se chamava "Medico" e estava ligado ao Dr. Teste Fictício; as folhas saíam com
        // "Medico" ao lado do CRM certo. Aqui o login "Medico" está ligado à Dra. Ana Exemplo.
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        a.Usuario.Entrar("Medico", DoProfissional, c.Usuario);

        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).PrescreverAsync(id, ["Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias"], null)).Sucesso.Should().BeTrue();
        (await Atos(a).EmitirAtestadoAsync(id, new AtestadoInformado(1, null, false, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoClinico>().AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave)))
            .Sucesso.Should().BeTrue();

        var banco = a.Banco();
        (await banco.Set<Prescricao>().SingleAsync()).ProfissionalNome.Should().Be("Dra. Ana Exemplo");
        (await banco.Set<Atestado>().SingleAsync()).ProfissionalNome.Should().Be("Dra. Ana Exemplo");
        (await banco.Set<DocumentoNaCentralDeDocumentos>().ToListAsync()).Should().NotBeEmpty().And.OnlyContain(d => d.ProfissionalNome == "Dra. Ana Exemplo");
        (await banco.Set<ProblemaDoPaciente>().SingleAsync()).RegistradoPorNome.Should().Be("Dra. Ana Exemplo");
        (await banco.Set<DocumentoNaCentralDeDocumentos>().ToListAsync()).Should().OnlyContain(d => d.EmitidoPorId == c.Usuario, "quem assina na trilha continua sendo o login");
    }

    [FatoComBanco]
    public async Task C22_a_gestante_marcada_na_chegada_aparece_no_cabecalho_do_atendimento()
    {
        // Bot Consultório (19/11): "Gestante" no Meu dia, mas nada no atendimento na hora de prescrever.
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null));
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId,
            new ConferenciaDaChegada("(11) 90000-0002", null, null, Prioridade: CondicaoDePrioridade.Gestante | CondicaoDePrioridade.MobilidadeReduzida))).Sucesso.Should().BeTrue();

        Dra(c);
        var id = (await Atos(a).IniciarAsync(marcado.Valor.AgendamentoId)).Valor;
        (await Leituras(a).AtendimentoAsync(id))!.Condicoes.Should().Equal(["Gestante"], "o que importa a quem prescreve; a mobilidade é só da fila");
    }

    [FatoComBanco]
    public async Task Particular_do_chamado_a_finalizacao_deixa_a_cobranca_no_balcao_num_salvamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);

        Dra(c);
        var fila = await Leituras(a).FilaAsync();
        fila.Ligado.Should().BeTrue();
        var linha = fila.Linhas.Single();
        (linha.Situacao, linha.Particular, linha.Paciente, linha.AtendimentoId).Should().Be((SituacaoDoAtendimentoClinico.Aguardando, true, "Lívia Exemplo Prado", (Guid?)null));

        var chamada = await Atos(a).ChamarAsync(ag, null);
        chamada.Sucesso.Should().BeTrue(chamada.Mensagem);
        (chamada.Valor!.NomeNoPainel, chamada.Valor.Sala, chamada.Valor.Vezes).Should().Be(("Lívia P.", "Consultório 3", 1));
        (await a.Banco().Set<ChamadaDoPaciente>().SingleAsync()).NomeNoPainel.Should().Be("Lívia P.", "o painel da TV lê a mesma chamada da recepção");
        (await Atos(a).ChamarAsync(ag, null)).Valor!.Vezes.Should().Be(2, "chamar de novo vale");
        (await a.Banco().Set<AtendimentoClinico>().CountAsync()).Should().Be(1, "chamar de novo não abre outro atendimento");

        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        id.Should().Be(chamada.Valor.AtendimentoId);
        (await Atos(a).SalvarEvolucaoAsync(id, Evolucao("Rascunho"))).Sucesso.Should().BeTrue();
        (await Atos(a).PrescreverAsync(id, ["Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias"], "Hidratação.")).Sucesso.Should().BeTrue();
        var atestado = await Atos(a).EmitirAtestadoAsync(id, new AtestadoInformado(1, null, false, null));
        atestado.Sucesso.Should().BeTrue(atestado.Mensagem);
        (atestado.Valor!.Paciente, atestado.Valor.Dias, atestado.Valor.Conselho).Should().Be(("Lívia Exemplo Prado", 1, "CRM 112233/SP"));
        var declaracao = await Atos(a).EmitirDeclaracaoAsync(id);
        declaracao.Sucesso.Should().BeTrue(declaracao.Mensagem);
        declaracao.Valor!.Chegada.Should().Be(new TimeOnly(10, 0));
        (await a.Banco().Set<DeclaracaoEmitida>().CountAsync()).Should().Be(1, "a ficha mostra a declaração, como na recepção");
        (await Atos(a).PedirExameAsync(id, new PedidoDeExameInformado(null, "Hemograma completo", "Controle"))).Sucesso.Should().BeTrue();

        var fim = await Atos(a).FinalizarAsync(id, Evolucao());
        fim.Sucesso.Should().BeTrue(fim.Mensagem);
        fim.Valor!.Cobranca.Should().Be(new CobrancaDoAtendimento(true, 280m, "Consulta em consultório", "A receber no balcão: R$ 280,00 (Consulta em consultório)."));
        fim.Valor.GuiaPendente.Should().BeNull();
        (await Atos(a).FinalizarAsync(id, null)).Mensagem.Should().Be("Este atendimento já foi finalizado.", "o duplo clique não finaliza duas vezes");

        var banco = a.Banco();
        var agendamento = await banco.Set<Agendamento>().SingleAsync(x => x.Id == ag);
        (agendamento.Situacao, agendamento.AtendidoPorNome).Should().Be((SituacaoDoAgendamento.Atendido, "Dra. Ana Exemplo"));
        (await banco.Set<AtendimentoClinico>().SingleAsync()).Evolucao.Should().Be(Evolucao().Texto, "a última versão enviada na finalização vale");
        // Regra nova (conferência do primeiro uso, 26/11/2026): a conta prevista nasce na chegada, pelo preço da tabela, e a finalização
        // sem extra não lança outra. Uma conta só, a da consulta, em aberto: quem recebe continua sendo o balcão.
        var contas = await banco.Set<Titulo>().Include(t => t.Parcelas).ToListAsync();
        contas.Should().ContainSingle().Which.Parcelas.Sum(p => p.Saldo).Should().Be(280m, "uma conta só, a da consulta, ainda a receber no balcão");

        // O balcão já tem o atendimento a receber, com o preço da tabela.
        Recepcao(c);
        var noBalcao = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!;
        (noBalcao.ValorSugerido, noBalcao.Impedimento).Should().Be((280m, (string?)null), "caixa simples: nada a abrir, a recepção recebe direto");

        // Depois de finalizada, a evolução não muda; a correção é adendo, com autor e hora.
        Dra(c);
        (await Atos(a).SalvarEvolucaoAsync(id, Evolucao("Outra"))).Mensagem.Should().Contain("Acrescente um adendo");
        (await Atos(a).AdicionarAdendoAsync(id, "Orientado retorno se febre.")).Sucesso.Should().BeTrue();
        var naTela = (await Leituras(a).AtendimentoAsync(id))!;
        (naTela.Finalizado, naTela.PodeEditar, naTela.Adendos.Single().Autor, naTela.Prescricoes.Single().Itens.Count, naTela.Exames.Single().Exame)
            .Should().Be((true, false, "Dra. Ana Exemplo", 1, "Hemograma completo"));
        naTela.Sinais.Should().Be(new SinaisVitais(120, 80, 76, 37.4m, 98, 62.5m, 165));

        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao.StartsWith("consultorio.")).Select(r => r.Resumo).ToListAsync())
            .Should().NotContain(r => r.Contains("garganta") || r.Contains("Dipirona") || r.Contains("Hemograma"), "a trilha diz o que foi feito, nunca o conteúdo clínico");
    }

    /// <summary>v107 (defeito da produção, 03/12/2026): o finalizar do médico cria a guia no mesmo salvamento (antes ficava "pendente").</summary>
    [FatoComBanco]
    public async Task Convenio_finalizado_cria_a_guia_no_mesmo_ato_e_nao_cobra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 15, c.Convenio);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        var fim = await Atos(a).FinalizarAsync(id, Evolucao());
        fim.Sucesso.Should().BeTrue(fim.Mensagem);
        (fim.Valor!.Cobranca, fim.Valor.GuiaPendente).Should().Be(((CobrancaDoAtendimento?)null, (string?)null));
        fim.Valor.Frase.Should().Be("Atendimento finalizado.");
        var agendamento = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == ag);
        (agendamento.Guia, agendamento.GuiaId is not null).Should().Be((GuiaDoAtendimento.Enviada, true));
        (await a.Banco().Set<CDML.Dominio.Faturamento.Guia>().SingleAsync()).Id.Should().Be(agendamento.GuiaId!.Value);
    }

    [FatoComBanco]
    public async Task So_o_profissional_de_saude_le_o_prontuario_a_recepcao_e_o_gestor_veem_so_que_houve_atendimento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).SalvarResumoClinicoAsync(c.Paciente, new ResumoClinicoInformado("Dipirona", "Losartana 50 mg"))).Sucesso.Should().BeTrue();
        (await Atos(a).PrescreverAsync(id, ["Amoxicilina 500 mg — 8/8 h por 7 dias"], null)).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(id, Evolucao())).Sucesso.Should().BeTrue();

        var completo = (await Leituras(a).HistoricoAsync(c.Paciente))!;
        completo.Prontuario.Should().BeTrue();
        (completo.Resumo!.Alergias, completo.Resumo.MedicamentosEmUso, completo.Resumo.UltimaConsulta, completo.Resumo.UltimoProfissional)
            .Should().Be(("Dipirona", "Losartana 50 mg", Hoje, "Dra. Ana Exemplo"));
        completo.Itens.Select(i => i.Tipo).Should().BeEquivalentTo([TipoNoHistorico.Atendimento, TipoNoHistorico.Prescricao]);
        completo.Itens.Single(i => i.Tipo == TipoNoHistorico.Atendimento).Detalhe.Should().StartWith("Paciente com dor de garganta");

        // Outro profissional de saúde lê (continuidade do cuidado), mas não escreve no atendimento alheio.
        OutroDr(c);
        (await Leituras(a).AtendimentoAsync(id)).Should().NotBeNull();
        (await Atos(a).AdicionarAdendoAsync(id, "Não é meu")).Mensagem.Should().Contain("outro profissional");
        (await Atos(a).IniciarAsync(ag)).Mensagem.Should().Contain("outro profissional");

        // A recepção e o gerente (com as permissões do consultório, que o Gerente recebe sozinho, mas sem ser profissional ligado) veem só que houve atendimento.
        foreach (var entrar in new Action[] { () => Recepcao(c), () => Gerente(c) })
        {
            entrar();
            (await Leituras(a).LeProntuarioAsync()).Should().BeFalse();
            (await Leituras(a).AtendimentoAsync(id)).Should().BeNull();
            var adm = (await Leituras(a).HistoricoAsync(c.Paciente))!;
            (adm.Prontuario, adm.Resumo).Should().Be((false, (ResumoClinico?)null));
            adm.Itens.Should().ContainSingle().Which.Should().Match<ItemDoHistorico>(i => i.Tipo == TipoNoHistorico.Atendimento && i.Detalhe == null && i.Titulo == "Consulta com Dra. Ana Exemplo");
            (await Atos(a).SalvarResumoClinicoAsync(c.Paciente, new ResumoClinicoInformado("x", "y"))).Sucesso.Should().BeFalse();
        }

        Gerente(c);
        (await Atos(a).SalvarResumoClinicoAsync(c.Paciente, new ResumoClinicoInformado("x", "y"))).Mensagem.Should().Be(BaseDoConsultorio.FraseSemProfissional);

        // Quem não tem nem a recepção nem o prontuário não lê histórico nenhum.
        a.Usuario.Entrar("Camila Financeiro", [PermissoesDoFinanceiro.Ver]);
        var semNada = () => Leituras(a).HistoricoAsync(c.Paciente);
        await semNada.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Anexo_clinico_aceita_so_pdf_jpg_e_png_de_verdade_e_grava_o_tipo_do_arquivo()
    {
        // Pentest 20/11: a extensão e os primeiros bytes decidem; o tipo que o navegador declara não vale.
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        AnexoInformado Anexo(string nome, string tipoDeclarado) => new(c.Paciente, null, TipoDeAnexo.Outro, "Arquivo fictício", null, nome, tipoDeclarado);

        var png = await Atos(a).AnexarAsync(Anexo("foto.png", "text/html"), new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]));
        png.Sucesso.Should().BeTrue(png.Mensagem);
        var jpg = await Atos(a).AnexarAsync(Anexo("foto.JPEG", "image/jpeg"), new MemoryStream([0xFF, 0xD8, 0xFF, 0xE0, 0, 1]));
        jpg.Sucesso.Should().BeTrue(jpg.Mensagem);

        var html = await Atos(a).AnexarAsync(Anexo("pagina.html", "image/png"), new MemoryStream("<script>alert(1)</script>"u8.ToArray()));
        (html.Sucesso, html.Campo, html.Mensagem).Should().Be((false, "arquivo", ArquivoAceito.FraseDoFormato));
        var disfarcado = await Atos(a).AnexarAsync(Anexo("exame.pdf", "application/pdf"), new MemoryStream("<svg onload=alert(1)>"u8.ToArray()));
        (disfarcado.Sucesso, disfarcado.Campo, disfarcado.Mensagem).Should().Be((false, "arquivo", ArquivoAceito.FraseDoConteudo));

        Dra(c);
        var tipos = (await Leituras(a).AnexosAsync(c.Paciente)).Select(x => x.Id).ToList();
        tipos.Should().HaveCount(2, "só o PNG e o JPG entraram");
        (await Leituras(a).AbrirAnexoAsync(png.Valor))!.TipoDeConteudo.Should().Be("image/png", "o tipo gravado vem do arquivo, não do \"text/html\" declarado");
    }

    [FatoComBanco]
    public async Task A_recepcao_anexa_o_exame_trazido_mas_so_o_profissional_abre_e_ele_entra_no_historico()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(c);
        var conteudo = new MemoryStream("%PDF-1.4 fictício de hemograma"u8.ToArray());
        var anexo = await Atos(a).AnexarAsync(new AnexoInformado(c.Paciente, null, TipoDeAnexo.ResultadoDeExame, "Hemograma", new DateOnly(2026, 11, 10), "hemograma.pdf", "application/pdf"), conteudo);
        anexo.Sucesso.Should().BeTrue(anexo.Mensagem);
        (await Leituras(a).AnexosAsync(c.Paciente)).Should().BeEmpty("anexar não dá leitura");
        (await Leituras(a).AbrirAnexoAsync(anexo.Valor)).Should().BeNull();

        var futura = await Atos(a).AnexarAsync(new AnexoInformado(c.Paciente, null, TipoDeAnexo.Laudo, null, Hoje.AddDays(1), "laudo.pdf", "application/pdf"), new MemoryStream([1]));
        (futura.Sucesso, futura.Campo).Should().Be((false, "data"));

        Dra(c);
        var lista = await Leituras(a).AnexosAsync(c.Paciente);
        lista.Single().Should().Match<AnexoNaTela>(x => x.Tipo == TipoDeAnexo.ResultadoDeExame && x.Descricao == "Hemograma" && x.EnviadoPor == "Joana Recepção" && x.DataDoDocumento == new DateOnly(2026, 11, 10));
        var aberto = (await Leituras(a).AbrirAnexoAsync(anexo.Valor))!;
        using (var leitor = new StreamReader(aberto.Conteudo))
        {
            (await leitor.ReadToEndAsync()).Should().Be("%PDF-1.4 fictício de hemograma");
        }

        (await Leituras(a).HistoricoAsync(c.Paciente))!.Itens.Should().ContainSingle(i => i.Tipo == TipoNoHistorico.Anexo && i.Titulo == "Resultado de exame: Hemograma");
    }

    [FatoComBanco]
    public async Task Fila_e_modelos_sao_do_proprio_profissional_e_quem_nao_esta_ligado_ve_o_aviso()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);

        OutroDr(c);
        (await Leituras(a).FilaAsync()).Linhas.Should().BeEmpty("a paciente é da Dra. Ana");
        (await Atos(a).ChamarAsync(ag, c.Sala)).Mensagem.Should().Contain("outro profissional");

        a.Usuario.Entrar("Profissional sem ligação", DoProfissional, Guid.NewGuid());
        var semLigacao = await Leituras(a).FilaAsync();
        (semLigacao.Ligado, semLigacao.Linhas.Count).Should().Be((false, 0));
        (await Atos(a).ChamarAsync(ag, c.Sala)).Mensagem.Should().Be(BaseDoConsultorio.FraseSemProfissional);

        Dra(c);
        var modelo = await Atos(a).SalvarModeloAsync(null, new ModeloInformado("Gripe adulto", ["Dipirona 500 mg — 6/6 h se dor", ""], "Repouso."));
        modelo.Sucesso.Should().BeTrue(modelo.Mensagem);
        (await Leituras(a).ModelosAsync()).Single().Itens.Should().Equal("Dipirona 500 mg — 6/6 h se dor");
        OutroDr(c);
        (await Leituras(a).ModelosAsync()).Should().BeEmpty();
        (await Atos(a).ArquivarModeloAsync(modelo.Valor)).Mensagem.Should().Be("Este modelo é de outro profissional.");
        Dra(c);
        (await Atos(a).ArquivarModeloAsync(modelo.Valor)).Sucesso.Should().BeTrue();
        (await Leituras(a).ModelosAsync()).Should().BeEmpty();
    }
}
