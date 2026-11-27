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

    /// <summary>
    /// Um modelo gravado ANTES da regra do dono de 27/11 (com chaves como {paciente}), direto no banco: hoje o modelo é texto puro
    /// e a chave não se grava mais, mas os antigos recebem o dado real do paciente na emissão.
    /// </summary>
    private static async Task<CDML.Aplicacao.Financeiro.Resultado<Guid>> ModeloAntigoAsync(Cenario c, ModeloDeTextoInformado m)
    {
        var banco = c.A.Banco();
        var modelo = ModeloDeTexto.Criar(c.Profissional, m.Tipo, m.Nome, m.Texto, c.A.Relogio.Agora);
        banco.Add(modelo);
        await banco.SaveChangesAsync();
        return CDML.Aplicacao.Financeiro.Resultado.Ok(modelo.Id);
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
        var modelo = await ModeloAntigoAsync(c, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Encaminhamento, "Encaminhamento à ortopedia",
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

        var termoModelo = await ModeloAntigoAsync(c, new ModeloDeTextoInformado(TipoDeModeloDeTexto.TermoDeConsentimento, "Infiltração",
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
        var modelo = await ModeloAntigoAsync(c, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Encaminhamento, "Encaminhamento à cardiologia",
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
        var modelo = await ModeloAntigoAsync(c, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Aptidão física",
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

    // ───── Documentos profissionais (dono, 26/11/2026): o Master emite em nome do profissional ─────

    private static DocumentosProfissionais Pro(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static readonly Guid IdDoMaster = Guid.Parse("00000000-0000-0000-0000-00000000ad01");

    private static void Master(Cenario c) =>
        c.A.Usuario.Entrar("Master Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos, PermissoesDoConsultorio.EmitirEmNome], IdDoMaster);

    private static void Gerente(Cenario c) =>
        c.A.Usuario.Entrar("Gerente Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos], Guid.NewGuid());

    [FatoComBanco]
    public async Task DocPro_o_Master_emite_o_atestado_em_nome_da_Dra_que_assina_recebe_o_aviso_e_cancela_com_motivo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Master(c);
        var at = await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(2, null, false, null), c.Profissional);
        at.Sucesso.Should().BeTrue(at.Mensagem);
        at.Valor!.Profissional.Should().Be("Dra. Ana Exemplo", "a folha sai com o nome e o carimbo de quem assina, não do Master");

        var banco = a.Banco();
        var central = await banco.Set<DocumentoNaCentralDeDocumentos>().SingleAsync(d => d.OrigemId == at.Valor.Id);
        (central.AssinanteId, central.EmitidoEmNome, central.EmitidoPorId, central.EmitidoPorNome, central.ProfissionalNome)
            .Should().Be(((Guid?)c.Profissional, true, (Guid?)IdDoMaster, "Master Exemplo", "Dra. Ana Exemplo"));
        central.Conteudo.Should().NotContain("Master", "o papel é do médico: só a trilha e a lista dizem quem emitiu");
        (await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao == "documento.emitido-em-nome").Select(x => x.Resumo).SingleAsync())
            .Should().Be($"Documento emitido em nome de Dra. Ana Exemplo: Atestado nº {central.Numero} (código {central.Codigo}), emitido por Master Exemplo");
        (await a.Servico<IConsultasDoClinico>().DocumentosAsync(c.Paciente)).Should().ContainSingle(d => d.EmitidoEmNome && d.EmitidoPorNome == "Master Exemplo" && d.Profissional == "Dra. Ana Exemplo");

        // A Dra. vê no sino, confere e cancela com motivo.
        Dra(c);
        var meus = await Pro(a).EmitidosEmMeuNomeAsync(true);
        meus.Should().ContainSingle(d => d.Id == central.Id && d.EmitidoPorNome == "Master Exemplo" && d.Paciente == "Lívia Exemplo Prado" && !d.Visto);
        (await Pro(a).CancelarEmitidoEmMeuNomeAsync(central.Id, "não")).Campo.Should().Be("motivo", "o motivo é obrigatório");
        var cancelado = await Pro(a).CancelarEmitidoEmMeuNomeAsync(central.Id, "Não autorizei este atestado");
        cancelado.Sucesso.Should().BeTrue(cancelado.Mensagem);
        (await Pro(a).EmitidosEmMeuNomeAsync(true)).Should().BeEmpty("cancelado e visto, sai do sino");
        (await Pro(a).EmitidosEmMeuNomeAsync(false)).Single().Situacao.Should().Be(SituacaoNaCentral.Cancelado);
        (await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao == "documento.cancelado-pelo-assinante").Select(x => x.Motivo).SingleAsync())
            .Should().Be("Não autorizei este atestado");

        // O colega não cancela o que não assina.
        Colega(c);
        (await Pro(a).CancelarEmitidoEmMeuNomeAsync(central.Id, "Outro motivo qualquer")).Sucesso.Should().BeFalse();

        // Gestão › Auditoria: quem emitiu, em nome de quem, qual documento e o paciente; na área do prontuário.
        a.Usuario.Entrar("Gerente Exemplo", [CDML.Aplicacao.Gestao.PermissoesDaGestao.VerAuditoria], Guid.NewGuid());
        var trilha = await a.Servico<CDML.Aplicacao.Gestao.IConsultasDaAuditoria>().ListarAsync(
            new CDML.Aplicacao.Gestao.FiltroDaAuditoria(Hoje, Hoje, Area: CDML.Aplicacao.Gestao.AreaDaAuditoria.Prontuario));
        var emitido = trilha.Itens.Single(l => l.Acao == "documento.emitido-em-nome");
        (emitido.Quem, emitido.Paciente).Should().Be(("Master Exemplo", "Lívia Exemplo Prado"));
        emitido.Texto.Should().Contain("em nome de Dra. Ana Exemplo").And.Contain($"Atestado nº {central.Numero}");
        var cancelou = trilha.Itens.Single(l => l.Acao == "documento.cancelado-pelo-assinante");
        (cancelou.Quem, cancelou.Paciente, cancelou.Motivo).Should().Be(("Dra. Ana Exemplo", "Lívia Exemplo Prado", "Não autorizei este atestado"));
        cancelou.Texto.Should().Be($"Documento cancelado pelo assinante, Dra. Ana Exemplo: Atestado nº {central.Numero} (código {central.Codigo}), emitido em nome dele por Master Exemplo");
    }

    [FatoComBanco]
    public async Task DocPro_marcar_como_visto_zera_o_sino_e_o_documento_proprio_nao_avisa()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Master(c);
        (await Nucleo(a).PedirExameSemAtendimentoAsync(c.Paciente, new PedidoDeExameInformado(null, "Hemograma completo", null), c.Profissional)).Sucesso.Should().BeTrue();
        (await Nucleo(a).PrescreverSemAtendimentoAsync(c.Paciente, ["Paracetamol 750 mg"], null, false, c.Profissional)).Sucesso.Should().BeTrue();

        Dra(c);
        (await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(1, null, false, null), c.Profissional)).Sucesso.Should().BeTrue("o próprio assinante emite por si");
        (await Pro(a).EmitidosEmMeuNomeAsync(true)).Should().HaveCount(2, "o atestado que ela mesma emitiu não é 'em seu nome'");
        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().SingleAsync(d => d.Tipo == TipoNaCentral.Atestado))
            .Should().Match<DocumentoNaCentralDeDocumentos>(d => d.AssinanteId == c.Profissional && !d.EmitidoEmNome);
        (await Pro(a).MarcarComoVistosAsync()).Sucesso.Should().BeTrue();
        (await Pro(a).EmitidosEmMeuNomeAsync(true)).Should().BeEmpty();
        (await Pro(a).EmitidosEmMeuNomeAsync(false)).Should().HaveCount(2).And.OnlyContain(d => d.Visto);
    }

    [FatoComBanco]
    public async Task DocPro_Gerente_e_profissional_nao_emitem_em_nome_de_outro_e_controle_especial_nunca_sai_em_nome()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Gerente(c);
        (await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(1, null, false, null), c.Profissional)).Sucesso.Should().BeFalse("o Gerente não emite");
        (await Pro(a).AssinantesAsync(c.Paciente)).PodeEmitir.Should().BeFalse();

        Colega(c);
        var r = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Laudo fictício."), c.Profissional);
        (r.Sucesso, r.Mensagem).Should().Be((false, "Você emite só em seu nome: o documento sai com o seu carimbo."));

        Master(c);
        var controle = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.ReceitaDeControleEspecial,
            Itens: ["Medicamento fictício 10 mg"]), c.Profissional);
        (controle.Sucesso, controle.Campo).Should().Be((false, "tipo"));
        controle.Mensagem.Should().Contain("só do próprio prescritor", "decisão do Chefe (26/11): regulatória");
        (await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "x"), Guid.NewGuid())).Campo
            .Should().Be("assinante", "quem assina é um profissional ativo e com conselho");
        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().CountAsync()).Should().Be(0, "nada pela metade");
    }

    [FatoComBanco]
    public async Task DocPro_assinantes_o_profissional_assina_por_si_e_o_Master_escolhe_com_o_do_ultimo_atendimento_de_padrao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await AtendimentoAsync(c, 14);

        Dra(c);
        var dela = await Pro(a).AssinantesAsync(c.Paciente);
        (dela.PodeEmitir, dela.PodeEscolher, dela.PadraoId).Should().Be((true, false, (Guid?)c.Profissional));
        dela.Assinantes.Should().ContainSingle().Which.Conselho.Should().Be("CRM 112233/SP");

        Master(c);
        var doMaster = await Pro(a).AssinantesAsync(c.Paciente);
        (doMaster.PodeEmitir, doMaster.PodeEscolher, doMaster.PadraoId).Should().Be((true, true, (Guid?)c.Profissional));
        doMaster.Assinantes.Select(x => x.Nome).Should().BeEquivalentTo(["Dra. Ana Exemplo", "Dr. Bruno Exemplo", "Dra. Clara Exemplo"]);
        doMaster.Assinantes[0].DoUltimoAtendimento.Should().BeTrue("o do último atendimento vem primeiro");
    }

    [FatoComBanco]
    public async Task DocPro_os_campos_da_ficha_preenchem_o_laudo_e_o_que_falta_sai_marcado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Master(c);
        var ficha = (await Pro(a).FichaAsync(c.Paciente, null))!;
        ficha.Faltando.Select(f => f.Marcador).Should().BeEquivalentTo(["cpf", "endereço"], "a paciente fictícia não tem CPF nem endereço");
        ficha.Faltando.Should().OnlyContain(f => f.OndeCompletar == $"/pacientes/{c.Paciente}");
        ficha.Campos.Single(f => f.Marcador == "convênio").Valor.Should().Be("Particular");
        ficha.Campos.Select(f => f.Marcador).Should().BeSubsetOf(MarcadoresDoDocumento.Todos.Select(t => t.Marcador),
            "a ficha e o menu \"Inserir campo\" usam a mesma grafia (achado do Qualidade: endereco × endereço)");

        var laudo = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo,
            Texto: "{nome}, {idade}, {sexo}, nascida em {nascimento}, CPF {cpf}, mora em {endereço}. CID {cid}. {profissional}."), c.Profissional);
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        laudo.Valor!.Texto.Should().Be("Lívia Exemplo Prado, 36 anos, Feminino, nascida em 20/05/1990, CPF, mora em. CID. Dra. Ana Exemplo.",
            "o CID sem autorização some; o que a ficha não tem some do texto (dono, 27/11: o aviso fica ao lado, nunca \"[falta X]\")");

        Recepcao(c);
        (await Pro(a).FichaAsync(c.Paciente, null)).Should().BeNull("a recepção não emite documento clínico");
    }

    [FatoComBanco]
    public async Task DocPro_duplicar_devolve_o_rascunho_sem_gravar_e_registra_a_leitura()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var at = await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(3, "M54.5", true, "Repouso."));
        at.Sucesso.Should().BeTrue(at.Mensagem);
        var central = await a.Banco().Set<DocumentoNaCentralDeDocumentos>().SingleAsync();

        var rascunho = (await Pro(a).DuplicarAsync(central.Id))!;
        (rascunho.Tipo, rascunho.Dias, rascunho.Cid, rascunho.Texto, rascunho.AssinanteId, rascunho.PacienteId)
            .Should().Be((TipoNaCentral.Atestado, (int?)3, "M54.5", "Repouso.", (Guid?)c.Profissional, c.Paciente));
        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().CountAsync()).Should().Be(1, "duplicar não emite");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == central.Id)).Should().Be(1);

        Colega(c);
        (await Pro(a).DuplicarAsync(central.Id)).Should().BeNull("o colega não duplica o documento de outro");
        Master(c);
        (await Pro(a).DuplicarAsync(central.Id))!.AssinanteId.Should().Be(c.Profissional, "o Master duplica e mantém quem assina");
    }

    [FatoComBanco]
    public async Task DocPro_o_servico_preenche_os_marcadores_em_todo_tipo_antes_de_gravar_e_a_folha_nunca_sai_com_chaves()
    {
        // Chefe (26/11): o laudo emitido saía com {nome} e {idade} crus; o preenchimento é do serviço, nunca da tela.
        var c = await CenarioAsync();
        await using var a = c.A;
        var atendimento = await AtendimentoAsync(c, 14);
        const string Texto = "Paciente {nome}, {idade}, {sexo}, endereço {endereco}, {convênio}. {profissional}.";
        const string Esperado = "Paciente Lívia Exemplo Prado, 36 anos, Feminino, endereço, Particular. Dra. Ana Exemplo.";

        var laudo = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: Texto));
        var laudoNoAtendimento = await Atos(a).EmitirAsync(atendimento, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: Texto));
        var encaminhamento = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Texto: Texto,
            Especialidade: "Ortopedia"));
        var encaminhamentoNoAtendimento = await Atos(a).EmitirAsync(atendimento, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Texto: Texto,
            Especialidade: "Ortopedia"));
        foreach (var r in new[] { laudo, laudoNoAtendimento, encaminhamento, encaminhamentoNoAtendimento })
        {
            r.Sucesso.Should().BeTrue(r.Mensagem);
            r.Valor!.Texto.Should().Be(Esperado);
            (await Leituras(a).DocumentoAsync(r.Valor.Id))!.Texto.Should().Be(Esperado, "o que se grava é o texto já preenchido");
        }

        var atestado = await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(2, null, false, "{nome} afastada por {dias}."));
        atestado.Sucesso.Should().BeTrue(atestado.Mensagem);
        var receita = await Nucleo(a).PrescreverSemAtendimentoAsync(c.Paciente, ["Paracetamol 750 mg"], "Orientações para {nome}.", false);
        receita.Sucesso.Should().BeTrue(receita.Mensagem);
        var exame = await Nucleo(a).PedirExameSemAtendimentoAsync(c.Paciente, new PedidoDeExameInformado(null, "Hemograma completo", "Rotina de {nome}"));
        exame.Sucesso.Should().BeTrue(exame.Mensagem);

        var banco = a.Banco();
        (await banco.Set<Atestado>().SingleAsync()).Observacao.Should().Be("Lívia Exemplo Prado afastada por 2 dias.");
        (await banco.Set<Prescricao>().SingleAsync()).Orientacoes.Should().Be("Orientações para Lívia Exemplo Prado.");
        (await banco.Set<PedidoDeExame>().SingleAsync()).Indicacao.Should().Be("Rotina de Lívia Exemplo Prado");
        (await banco.Set<DocumentoNaCentralDeDocumentos>().Select(d => d.Conteudo).ToListAsync()).Should().NotContain(x => x.Contains('{') || x.Contains("[falta"),
            "nenhuma folha guardada (2ª via) sai com chave nem \"[falta\" (dono, 27/11)");
        (await banco.Set<DocumentoClinico>().Select(d => d.Texto).ToListAsync()).Should().NotContain(x => x != null && (x.Contains('{') || x.Contains("[falta")));
    }

    [FatoComBanco]
    public async Task DocPro_sem_chaves_o_modelo_e_texto_puro_o_antigo_recebe_os_dados_e_a_folha_traz_o_cabecalho_completo()
    {
        // Dono (27/11): "retire esse negócio de {nome}, {cpf}... ao selecionar o paciente já vem com todos os dados e o médico só
        // escreve o texto". O cabeçalho da folha traz os dados; modelo é texto puro; o antigo recebe o dado real na emissão.
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var novo = await Atos(a).SalvarTextoAsync(null, new ModeloDeTextoInformado(TipoDeModeloDeTexto.Laudo, "Declaração fictícia",
            "Declaro que {paciente} esteve em consulta. {profissional}"));
        novo.Sucesso.Should().BeTrue(novo.Mensagem);
        (await a.Banco().Set<ModeloDeTexto>().SingleAsync(m => m.Id == novo.Valor)).Texto
            .Should().Be("Declaro que esteve em consulta.", "a chave não volta a ser gravada");

        // Um modelo antigo, gravado antes da regra (direto no banco), com chaves.
        const string Antigo = "Declaro que {paciente}, {Idade}, CPF {cpf}, residente em {Endereco}, esteve em consulta em {data de hoje}. {profissional}";
        var banco = a.Banco();
        var modeloAntigo = ModeloDeTexto.Criar(c.Profissional, TipoDeModeloDeTexto.Laudo, "Modelo de antes", Antigo, a.Relogio.Agora);
        banco.Add(modeloAntigo);
        await banco.SaveChangesAsync();

        var preparado = (await Pro(a).PrepararTextoAsync(c.Paciente, Antigo))!;
        preparado.Texto.Should().Be("Declaro que Lívia Exemplo Prado, 36 anos, CPF, residente em, esteve em consulta em 12/11/2026. Dra. Ana Exemplo");
        preparado.Faltando.Select(f => (f.Rotulo, f.OndeCompletar)).Should().Equal(("CPF", $"/pacientes/{c.Paciente}"), ("Endereço", $"/pacientes/{c.Paciente}"));

        // Emitido pelo próprio modelo antigo (sem texto da tela): o serviço escreve os dados; nada de chave nem "[falta".
        var peloModelo = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, ModeloId: modeloAntigo.Id));
        peloModelo.Sucesso.Should().BeTrue(peloModelo.Mensagem);
        peloModelo.Valor!.Texto.Should().Be(preparado.Texto);

        // A emissão aceita o texto puro do editor e a folha traz o cabeçalho completo do paciente.
        var emitido = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Texto puro do laudo."));
        emitido.Sucesso.Should().BeTrue(emitido.Mensagem);
        var folha = (await Leituras(a).DocumentoAsync(emitido.Valor!.Id))!;
        folha.Texto.Should().Be("Texto puro do laudo.");
        folha.DadosDoPaciente!.Select(f => f.Rotulo).Should().Equal("Nome do paciente", "Idade", "CPF", "Data de nascimento", "Sexo", "Endereço", "Convênio e carteirinha");
        folha.DadosDoPaciente!.Where(f => !f.Falta).Select(f => f.Valor).Should().Equal("Lívia Exemplo Prado", "36 anos", "20/05/1990", "Feminino", "Particular");
        emitido.Valor.DadosDoPaciente.Should().NotBeNullOrEmpty("a folha da emissão também traz o cabeçalho");
        (await Pro(a).CabecalhoAsync(c.Paciente)).Should().HaveCount(7);

        Master(c);
        (await Pro(a).PrepararTextoAsync(c.Paciente, "{profissional}", c.Outro))!.Texto.Should().Be("Dr. Bruno Exemplo", "o assinante, em nome de quem");
        a.Usuario.Entrar("Sem permissão", [], Guid.NewGuid());
        (await Pro(a).CabecalhoAsync(c.Paciente)).Should().BeEmpty();
        (await Pro(a).PrepararTextoAsync(c.Paciente, "{nome}")).Should().BeNull();
    }
}

