using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// Consultório v8 sobre o motor e um PostgreSQL de verdade (dados fictícios): os documentos novos, a ficha estruturada pelo modelo
/// (do profissional ou da especialidade), os atalhos, o histórico, o rodapé da clínica e a LGPD. Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class DocumentosNoBancoTests
{
    private const string Consulta = "10101012";
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Chamar, PermissoesDaRecepcao.VerPainel,
    ];

    private static readonly string[] DoProfissional =
    [
        PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDoConsultorio.Atender, PermissoesDoConsultorio.VerProntuario,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Usuario, Guid Outro, Guid OutroUsuario, Guid Cardio, Guid CardioUsuario, Guid Paciente);

    private static ServicoDoConsultorio Nucleo(AmbienteComBanco a) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, new CobrancaPelaTabelaDoParticular());

    private static ConsultasDoConsultorio LeituraDoNucleo(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos);

    private static ServicoDosDocumentos Atos(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static ConsultasDosDocumentos Leituras(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static void Recepcao(Cenario c) => c.A.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static void Dra(Cenario c) => c.A.Usuario.Entrar("Dra. Ana Exemplo", DoProfissional, c.Usuario);

    private static void Colega(Cenario c) => c.A.Usuario.Entrar("Dr. Bruno Exemplo", DoProfissional, c.OutroUsuario);

    private static void Cardiologista(Cenario c) => c.A.Usuario.Entrar("Dra. Clara Exemplo", DoProfissional, c.CardioUsuario);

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
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        var prof = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Ana Exemplo", "CRM", "112233", "SP", "225125", "Clínica geral"))).Valor;
        var outro = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dr. Bruno Exemplo", "CRM", "445566", "SP", "225125", "Clínica geral"))).Valor;
        var cardio = (await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Clara Exemplo", "CRM", "778899", "SP", "225135", "Dermatologia"))).Valor;
        var usuario = await UsuarioAsync(a, "Dra. Ana Exemplo", "dra.ana@clinica.exemplo");
        var outroUsuario = await UsuarioAsync(a, "Dr. Bruno Exemplo", "dr.bruno@clinica.exemplo");
        var cardioUsuario = await UsuarioAsync(a, "Dra. Clara Exemplo", "dra.clara@clinica.exemplo");

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        var agenda = a.Servico<IServicoDaAgenda>();
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await agenda.DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, Consulta, usuario))).Sucesso.Should().BeTrue(); }); // ligar é do Master (dono, 19/11)
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await agenda.DefinirGradeAsync(new DadosDaGrade(outro, 30, turnos, Consulta, outroUsuario))).Sucesso.Should().BeTrue(); }); // ligar é do Master (dono, 19/11)
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await agenda.DefinirGradeAsync(new DadosDaGrade(cardio, 30, turnos, Consulta, cardioUsuario))).Sucesso.Should().BeTrue(); }); // ligar é do Master (dono, 19/11)
        var paciente = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Lívia Exemplo Prado", null, new DateOnly(1990, 5, 20), null,
            SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null));
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        return new Cenario(a, prof, usuario, outro, outroUsuario, cardio, cardioUsuario, paciente.Valor);
    }

    /// <summary>A paciente chega às <paramref name="hora"/>h e a Dra. Ana abre o atendimento.</summary>
    private static async Task<Guid> AtendimentoAsync(Cenario c, int hora)
    {
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        Dra(c);
        var id = await Nucleo(c.A).IniciarAsync(marcado.Valor.AgendamentoId);
        id.Sucesso.Should().BeTrue(id.Mensagem);
        return id.Valor;
    }

    [FatoComBanco]
    public async Task B54_as_marcas_do_modelo_saem_preenchidas_na_folha_com_ou_sem_o_modelo_informado()
    {
        // Bot Consultório (19/11): o modelo "Encaminhamento à cardiologia" saía com "{paciente}", "{data}" e "{profissional}".
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendimentoAsync(c, 14);
        var modelo = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Encaminhamento, "Encaminhamento à ortopedia",
            "Encaminho {paciente} à Ortopedia. Em {data}. {profissional}."));
        modelo.Sucesso.Should().BeTrue(modelo.Mensagem);

        var semModelo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento,
            Texto: "Encaminho {paciente} à Ortopedia. Em {data}. {profissional}.", Especialidade: "Ortopedia"));
        var comModelo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Especialidade: "Ortopedia", ModeloId: modelo.Valor));

        foreach (var r in new[] { semModelo, comModelo })
        {
            r.Sucesso.Should().BeTrue(r.Mensagem);
            r.Valor!.Texto.Should().Be("Encaminho Lívia Exemplo Prado à Ortopedia. Em 12/11/2026. Dra. Ana Exemplo.");
        }
    }

    [FatoComBanco]
    public async Task Modelo_do_catalogo_vira_modelo_da_especialidade_na_primeira_ficha_e_a_ficha_guarda_os_campos()
    {
        // Fase 2 da nova evolução: a Dra. Ana (clínica geral) recebe o modelo da especialidade dela; troca para a Pediatria e grava.
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendimentoAsync(c, 14);
        var catalogo = CDML.Aplicacao.Consultorio.Modelos.CatalogoDeModelosDeEvolucao.Padrao;

        var extras = (await Leituras(a).ExtrasAsync(id))!;
        extras.Sugerido[UsoDoModeloDeFicha.Evolucao].Should().Be(catalogo.Da("Clínica geral")!.Id, "o modelo da especialidade dela vem escolhido");
        extras.ModelosDe(UsoDoModeloDeFicha.Evolucao).Should().HaveCount(12);

        var pediatria = catalogo.Da("Pediatria")!;
        var r = await Atos(a).PreencherFichaAsync(id, pediatria.Id, new Dictionary<string, string?> { ["Peso"] = "18,2", ["Vacinas em dia?"] = "sim" });
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var gravados = await a.Banco().Set<ModeloDeFicha>().Where(m => m.Especialidade == "Pediatria").ToListAsync();
        gravados.Should().ContainSingle().Which.Nome.Should().Be("Evolução · Pediatria");
        var ficha = await a.Banco().Set<FichaPreenchida>().SingleAsync(f => f.AtendimentoId == id);
        (ficha.Uso, ficha.ModeloNome, ficha.ModeloId).Should().Be((UsoDoModeloDeFicha.Evolucao, "Evolução · Pediatria", gravados[0].Id));
        ficha.Respostas.Select(x => x.Rotulo).Should().Equal(pediatria.Campos.Select(x => x.Rotulo), "a ficha copia os campos como estavam");
        ficha.Respostas.Single(x => x.Rotulo == "Peso").Valor.Should().Be("18,2");

        // De novo pelo Id do catálogo: usa o modelo já gravado (um só por especialidade).
        (await Atos(a).PreencherFichaAsync(id, pediatria.Id, new Dictionary<string, string?> { ["Peso"] = "18,4" })).Sucesso.Should().BeTrue();
        (await a.Banco().Set<ModeloDeFicha>().CountAsync(m => m.Especialidade == "Pediatria")).Should().Be(1);
        var depois = (await Leituras(a).ExtrasAsync(id))!;
        depois.ModelosDe(UsoDoModeloDeFicha.Evolucao).Should().HaveCount(12, "o gravado toma o lugar do catálogo, sem repetir");
    }

    [FatoComBanco]
    public async Task Os_quatro_documentos_saem_do_atendimento_entram_no_historico_e_so_o_prontuario_le()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendimentoAsync(c, 14);

        var laudo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Paciente em acompanhamento por lombalgia.", Cid: "M54.5", CidAutorizadoPeloPaciente: true));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        (laudo.Valor!.Titulo, laudo.Valor.Cid, laudo.Valor.Conselho, laudo.Valor.Paciente).Should().Be(("Relatório médico", "M54.5", "CRM 112233/SP", "Lívia Exemplo Prado"));
        laudo.Valor.Codigo.Should().MatchRegex("^LD-2026-[0-9A-F]{8}$");

        (await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Texto: "Avaliar.", Cid: "M54.5"))).Mensagem
            .Should().Contain("autorização do paciente", "sem a concordância o CID não vai");
        (await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Texto: "Lombalgia há 8 semanas.", Especialidade: "Ortopedia"))).Sucesso.Should().BeTrue();

        var termoModelo = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.TermoDeConsentimento, "Infiltração",
            "Eu, {paciente}, autorizo {profissional} a realizar infiltração em {data}."));
        termoModelo.Sucesso.Should().BeTrue(termoModelo.Mensagem);
        var termo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.TermoDeConsentimento, ModeloId: termoModelo.Valor));
        termo.Valor!.Texto.Should().Be("Eu, Lívia Exemplo Prado, autorizo Dra. Ana Exemplo a realizar infiltração em 12/11/2026.");

        var rce = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.ReceitaDeControleEspecial,
            Itens: ["Sertralina 50 mg, 30 (trinta) comprimidos. Tomar 1 pela manhã.", "Amitriptilina 25 mg, 30 (trinta) comprimidos. 1 à noite."]));
        rce.Sucesso.Should().BeTrue(rce.Mensagem);
        rce.Valor!.Codigo.Should().StartWith("RC-2026-");
        // B51: a folha leva o número e o código de conferência da central, como a receita comum (o RC-… é só a reserva).
        var naCentral = await a.Banco().Set<DocumentoNaCentralDeDocumentos>().SingleAsync(d => d.OrigemId == rce.Valor.Id);
        var paraImprimir = (await Leituras(a).DocumentoAsync(rce.Valor.Id))!;
        (paraImprimir.NumeroNaCentral, paraImprimir.CodigoDeConferencia).Should().Be((naCentral.Numero, naCentral.Codigo));
        paraImprimir.NumeroNaCentral.Should().MatchRegex(@"^2026/\d{4}$");

        // Outro profissional não escreve no atendimento alheio, mas lê o prontuário (como no núcleo).
        Colega(c);
        (await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "x"))).Mensagem.Should().Contain("outro profissional");
        (await Leituras(a).DocumentoAsync(laudo.Valor.Id)).Should().NotBeNull();

        // A recepção não lê o documento nem os extras; no histórico, só "houve atendimento".
        Recepcao(c);
        (await Leituras(a).DocumentoAsync(laudo.Valor.Id)).Should().BeNull("conteúdo clínico é do prontuário");
        (await Leituras(a).ExtrasAsync(id)).Should().BeNull();
        (await LeituraDoNucleo(a).HistoricoAsync(c.Paciente))!.Itens.Should().OnlyContain(i => i.Tipo == TipoNoHistorico.Atendimento);

        Dra(c);
        var historico = (await LeituraDoNucleo(a).HistoricoAsync(c.Paciente))!;
        historico.Itens.Where(i => i.Tipo == TipoNoHistorico.Documento).Select(i => i.Titulo).Should()
            .BeEquivalentTo("Laudo: Relatório médico", "Encaminhamento a Ortopedia", "Termo de consentimento: Infiltração", "Receita de controle especial (2 itens)");
        historico.Itens.Where(i => i.Tipo == TipoNoHistorico.Documento).Should().OnlyContain(i => i.AtendimentoId == id, "a ficha mostra cada documento no seu atendimento");
        (await Leituras(a).ExtrasAsync(id))!.Documentos.Should().HaveCount(4);

        (await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "consultorio.documento").Select(r => r.Resumo).ToListAsync())
            .Should().HaveCount(4).And.NotContain(r => r.Contains("lombalgia", StringComparison.OrdinalIgnoreCase) || r.Contains("Sertralina", StringComparison.Ordinal),
                "a trilha diz o código, nunca o conteúdo clínico");
    }

    [FatoComBanco]
    public async Task O_encaminhamento_e_o_laudo_do_modelo_saem_com_os_marcadores_preenchidos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendimentoAsync(c, 14);

        // B54 (Bot Consultório, 19/11): o modelo de encaminhamento saía com "{paciente}", "{data}" e "{profissional}" escritos.
        var modelo = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Encaminhamento, "Encaminhamento à cardiologia",
            "Encaminho {paciente} à Cardiologia para avaliação. Em {data}. {profissional}."));
        modelo.Sucesso.Should().BeTrue(modelo.Mensagem);
        var comModelo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Especialidade: "Cardiologia", ModeloId: modelo.Valor));
        comModelo.Sucesso.Should().BeTrue(comModelo.Mensagem);
        comModelo.Valor!.Texto.Should().Be("Encaminho Lívia Exemplo Prado à Cardiologia para avaliação. Em 12/11/2026. Dra. Ana Exemplo.");

        // Sem o modelo informado (texto colado ou editado), os marcadores também se trocam.
        var semModelo = await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Atesto que {PACIENTE} esteve em consulta em {data}."));
        semModelo.Sucesso.Should().BeTrue(semModelo.Mensagem);
        semModelo.Valor!.Texto.Should().Be("Atesto que Lívia Exemplo Prado esteve em consulta em 12/11/2026.");
        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().Select(d => d.Conteudo).ToListAsync()).Should().NotContain(t => t.Contains('{'), "a 2ª via sai da central");
    }

    [Theory]
    [InlineData("Encaminhamento à cardiologia", "Cardiologia")]
    [InlineData("Encaminhamento para a Ortopedia", "Ortopedia")]
    [InlineData("encaminhamento ao gastroenterologista", "Gastroenterologista")]
    [InlineData("Avaliação cardiológica", null)]
    public void A_especialidade_vem_do_nome_do_modelo_de_encaminhamento(string nome, string? esperada) =>
        ModeloDeTexto.EspecialidadeDoEncaminhamento(nome).Should().Be(esperada);

    [FatoComBanco]
    public async Task A_ficha_vem_do_modelo_do_profissional_ou_da_especialidade_e_fica_imutavel_ao_finalizar()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        // O Dr. Bruno cria um modelo para toda a Clínica geral; a Dra. Clara (dermatologia) cria um só dela.
        Colega(c);
        var daEspecialidade = await Atos(a).SalvarModeloDeFichaAsync(null, new ModeloDeFichaInformado(UsoDoModeloDeFicha.Anamnese, "Check-up adulto", "Clínica geral",
            [new("Vacinas em dia?", TipoDeCampo.SimNao), new("Circunferência abdominal", TipoDeCampo.Numero, "cm")]));
        daEspecialidade.Sucesso.Should().BeTrue(daEspecialidade.Mensagem);
        Cardiologista(c);
        (await Atos(a).SalvarModeloDeFichaAsync(null, new ModeloDeFichaInformado(UsoDoModeloDeFicha.Anamnese, "Lesão de pele", null, [new("Coça?", TipoDeCampo.SimNao)])))
            .Sucesso.Should().BeTrue();

        var id = await AtendimentoAsync(c, 15);
        var extras = (await Leituras(a).ExtrasAsync(id))!;
        extras.ModelosDeFicha.Where(m => !m.Nome.StartsWith("Evolução · ", StringComparison.Ordinal)).Select(m => m.Nome)
            .Should().Equal(["Check-up adulto"], "o da especialidade serve; o da dermatologista, não (os 12 do catálogo de evolução ficam à parte)");
        extras.Sugerido[UsoDoModeloDeFicha.Anamnese].Should().Be(daEspecialidade.Valor);

        // O modelo dela passa na frente do da especialidade.
        var meu = await Atos(a).SalvarModeloDeFichaAsync(null, new ModeloDeFichaInformado(UsoDoModeloDeFicha.Anamnese, "Primeira consulta", null,
            [new("Fuma?", TipoDeCampo.SimNao), new("Glicemia capilar", TipoDeCampo.Numero, "mg/dL")]));
        (await Leituras(a).ExtrasAsync(id))!.Sugerido[UsoDoModeloDeFicha.Anamnese].Should().Be(meu.Valor);
        (await Atos(a).ArquivarModeloDeFichaAsync(daEspecialidade.Valor)).Mensagem.Should().Contain("outro profissional", "só quem criou arquiva");

        (await Atos(a).PreencherFichaAsync(id, meu.Valor, new Dictionary<string, string?> { ["Fuma?"] = "talvez" })).Mensagem.Should().Be("Fuma?: responda sim ou não.");
        (await Atos(a).PreencherFichaAsync(id, meu.Valor, new Dictionary<string, string?> { ["fuma?"] = "não", ["Glicemia capilar"] = "98,0" })).Sucesso.Should().BeTrue();
        (await Atos(a).PreencherFichaAsync(id, meu.Valor, new Dictionary<string, string?> { ["Fuma?"] = "sim", ["Glicemia capilar"] = "101" })).Sucesso.Should().BeTrue("grava de novo enquanto aberto");
        (await a.Banco().Set<FichaPreenchida>().CountAsync()).Should().Be(1, "uma ficha de anamnese por atendimento");

        var ficha = (await Leituras(a).ExtrasAsync(id))!.Fichas.Single();
        ficha.Resumo.Should().Be("Fuma?: sim · Glicemia capilar: 101 mg/dL");
        (await LeituraDoNucleo(a).HistoricoAsync(c.Paciente))!.Itens.Should().ContainSingle(i => i.Tipo == TipoNoHistorico.Ficha)
            .Which.Titulo.Should().Be("Anamnese · Primeira consulta");

        (await Nucleo(a).FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Sem queixas. Orientado.", null))).Sucesso.Should().BeTrue();
        (await Atos(a).PreencherFichaAsync(id, meu.Valor, new Dictionary<string, string?> { ["Fuma?"] = "não" })).Mensagem.Should().Contain("já foi finalizado");
    }

    [FatoComBanco]
    public async Task Os_atalhos_repetem_a_ultima_receita_e_guardam_frases_e_cids_do_profissional()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var primeiro = await AtendimentoAsync(c, 14);
        (await Leituras(a).ExtrasAsync(primeiro))!.UltimaReceita.Should().BeNull("primeira consulta: não há receita anterior");
        (await Nucleo(a).PrescreverAsync(primeiro, ["Losartana 50 mg, 1 comprimido ao dia"], "Controlar a pressão.")).Sucesso.Should().BeTrue();
        (await Leituras(a).ExtrasAsync(primeiro))!.UltimaReceita.Should().BeNull("a receita deste atendimento não é a anterior");
        (await Nucleo(a).FinalizarAsync(primeiro, new EvolucaoInformada(null, null, null, "Hipertensão controlada.", null))).Sucesso.Should().BeTrue();

        var segundo = await AtendimentoAsync(c, 16);
        var ultima = (await Leituras(a).ExtrasAsync(segundo))!.UltimaReceita!;
        (ultima.Itens.Single(), ultima.Orientacoes, ultima.Profissional).Should().Be(("Losartana 50 mg, 1 comprimido ao dia", "Controlar a pressão.", "Dra. Ana Exemplo"));

        (await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.FraseDaEvolucao, null, "Exame físico sem alterações."))).Sucesso.Should().BeTrue();
        var cid = await Atos(a).FavoritarCidAsync("i10", "Hipertensão essencial");
        (await Atos(a).FavoritarCidAsync("I10", null)).Valor.Should().Be(cid.Valor, "favoritar de novo não duplica");
        var extras = (await Leituras(a).ExtrasAsync(segundo))!;
        extras.TextosDe(TipoDeModeloDeTexto.FraseDaEvolucao).Single().Nome.Should().Be("Exame físico sem alterações.");
        extras.Cids.Single().Should().Be(new CidFavoritoNaTela(cid.Valor, "I10", "Hipertensão essencial"));

        Colega(c);
        (await Leituras(a).ModelosAsync()).Cids.Should().BeEmpty("os favoritos são de cada profissional");
        (await Atos(a).DesfavoritarCidAsync(cid.Valor)).Mensagem.Should().Contain("outro profissional");
        Dra(c);
        (await Atos(a).DesfavoritarCidAsync(cid.Valor)).Sucesso.Should().BeTrue();
        (await Leituras(a).ModelosAsync()).Cids.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task O_rodape_de_todo_documento_e_a_clinica_da_configuracao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendimentoAsync(c, 16);
        var rce = (await Atos(a).EmitirAsync(id, new DocumentoInformado(TipoDeDocumentoClinico.ReceitaDeControleEspecial, Itens: ["Fluoxetina 20 mg, 30 (trinta) cápsulas"]))).Valor!;
        var clinica = await Leituras(a).ClinicaAsync();
        rce.Clinica.Should().Be(clinica, "o documento e a leitura própria dizem a mesma clínica");
        clinica.Rodape.Should().StartWith(clinica.Nome).And.NotContain("configuração", "nunca um texto no lugar do dado");
        CodigosDeConferencia.Receita(new Guid("1a2b3c4d-0000-0000-0000-000000000000"), new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3))).Should().Be("RE-2026-1A2B3C4D");
    }

    // ───── Documento sem atendimento (Documentos › Novo documento; dono, 20/11/2026) ─────

    private static ServicoDoClinico Clinico(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    [FatoComBanco]
    public async Task A_receita_sem_atendimento_sai_com_numero_da_central_e_fica_na_ficha_no_portal_e_na_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var r = await Nucleo(a).PrescreverSemAtendimentoAsync(c.Paciente, ["Paracetamol 750 mg — 1 comprimido de 8/8 h se dor"], "Hidratação.", false);
        r.Sucesso.Should().BeTrue(r.Mensagem);

        var banco = a.Banco();
        var receita = await banco.Set<Prescricao>().SingleAsync(p => p.Id == r.Valor);
        (receita.AtendimentoId, receita.PacienteId, receita.ProfissionalId).Should().Be(((Guid?)null, c.Paciente, c.Profissional));
        (await banco.Set<AtendimentoClinico>().CountAsync()).Should().Be(0, "nenhum atendimento é aberto para emitir");
        var central = await banco.Set<DocumentoNaCentralDeDocumentos>().SingleAsync(d => d.OrigemId == r.Valor);
        (central.AtendimentoId, central.PacienteId).Should().Be(((Guid?)null, c.Paciente));
        central.Numero.Should().MatchRegex(@"^\d{4}/\d{4}$");
        (await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao == "consultorio.prescricao").Select(x => x.Resumo).SingleAsync()).Should().Contain("sem atendimento");

        var historico = (await LeituraDoNucleo(a).HistoricoAsync(c.Paciente))!;
        historico.Itens.Should().ContainSingle(i => i.Tipo == TipoNoHistorico.Prescricao && i.Id == r.Valor && i.AtendimentoId == null, "a receita aparece na ficha");
        var folha = (await LeituraDoNucleo(a).FolhaSemAtendimentoAsync("receita", r.Valor))!;
        (folha.Paciente, folha.Prescricoes.Single().Id, folha.Prescricoes.Single().Conselho).Should().Be(("Lívia Exemplo Prado", r.Valor, "CRM 112233/SP"));

        var portal = await a.Servico<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>().DocumentosAsync(c.Paciente);
        portal.Should().ContainSingle(d => d.Tipo == "receita" && d.Id == r.Valor, "o paciente vê a receita no portal");
    }

    [FatoComBanco]
    public async Task A_receita_sem_atendimento_pede_confirmacao_da_alergia_como_no_atendimento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        (await Clinico(a).AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave))).Sucesso.Should().BeTrue();

        var semConfirmar = await Nucleo(a).PrescreverSemAtendimentoAsync(c.Paciente, ["Novalgina 1 g — se dor"], null, false);
        (semConfirmar.Sucesso, semConfirmar.Campo).Should().Be((false, "alergia"));
        (await a.Banco().Set<Prescricao>().CountAsync()).Should().Be(0, "sem a confirmação, nada sai");

        var confirmada = await Nucleo(a).PrescreverSemAtendimentoAsync(c.Paciente, ["Novalgina 1 g — se dor"], null, true);
        confirmada.Sucesso.Should().BeTrue(confirmada.Mensagem);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "consultorio.alerta-de-alergia")).Should().Be(1);
    }

    [FatoComBanco]
    public async Task O_atestado_sem_atendimento_respeita_o_cid_e_a_folha_traz_o_registro_no_conselho()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        (await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(2, "M54.5", false, null))).Campo.Should().Be("cid");

        var at = await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(2, "M54.5", true, null));
        at.Sucesso.Should().BeTrue(at.Mensagem);
        (await a.Banco().Set<Atestado>().SingleAsync()).AtendimentoId.Should().BeNull();
        var folha = (await LeituraDoNucleo(a).FolhaSemAtendimentoAsync("atestado", at.Valor!.Id))!;
        var papel = folha.Atestados.Single();
        (papel.Dias, papel.Cid, papel.Conselho, papel.Profissional).Should().Be((2, "M54.5", "CRM 112233/SP", "Dra. Ana Exemplo"));
        (await LeituraDoNucleo(a).FolhaSemAtendimentoAsync("receita", at.Valor.Id)).Should().BeNull("o id é de um atestado, não de receita");
    }

    [FatoComBanco]
    public async Task O_laudo_do_modelo_e_o_exame_saem_sem_atendimento_com_os_marcadores_preenchidos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var modelo = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Aptidão física",
            "Atesto que {paciente} está apta para atividade física em {data}. {profissional}."));
        modelo.Sucesso.Should().BeTrue(modelo.Mensagem);
        var laudo = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, ModeloId: modelo.Valor));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        laudo.Valor!.AtendimentoId.Should().BeNull();
        laudo.Valor.Texto.Should().Be("Atesto que Lívia Exemplo Prado está apta para atividade física em 12/11/2026. Dra. Ana Exemplo.");
        (await Leituras(a).DocumentoAsync(laudo.Valor.Id))!.Texto.Should().Be(laudo.Valor.Texto, "a folha reabre pelo id do documento");

        var exame = await Nucleo(a).PedirExameSemAtendimentoAsync(c.Paciente, new PedidoDeExameInformado(null, "Hemograma completo", "Rotina"));
        exame.Sucesso.Should().BeTrue(exame.Mensagem);
        (await LeituraDoNucleo(a).FolhaSemAtendimentoAsync("exames", exame.Valor))!.Exames.Single().Exame.Should().Be("Hemograma completo");
        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().CountAsync(d => d.AtendimentoId == null)).Should().Be(2);
    }

    [FatoComBanco]
    public async Task Quem_nao_e_o_profissional_ligado_nao_emite_e_paciente_inexistente_e_recusado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Master Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos], Guid.NewGuid());
        (await Nucleo(a).PrescreverSemAtendimentoAsync(c.Paciente, ["Paracetamol 750 mg"], null, false)).Mensagem.Should().Be(BaseDoConsultorio.FraseSemProfissional);
        (await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "x"))).Mensagem.Should().Be(BaseDoConsultorio.FraseSemProfissional);

        Recepcao(c);
        (await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(1, null, false, null))).Sucesso.Should().BeFalse("a recepção não atende");

        Dra(c);
        (await Nucleo(a).PedirExameSemAtendimentoAsync(Guid.NewGuid(), new PedidoDeExameInformado(null, "Glicemia", null))).Campo.Should().Be("paciente");
        (await a.Banco().Set<PedidoDeExame>().CountAsync()).Should().Be(0);
    }
}

