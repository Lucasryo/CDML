using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Moldura;
using CDML.Web.Previa;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Web;

/// <summary>Registro do que é das telas (diálogos, notificações) e, só na prévia, dos serviços falsos com dados fictícios.</summary>
public static class RegistroDasTelas
{
    /// <summary>A chave de configuração que liga a prévia: Telas__Previa=true. Nunca ligada em produção.</summary>
    public const string ChaveDaPrevia = "Telas:Previa";

    /// <summary>
    /// A prévia sobre o banco (Telas__PreviaNoBanco=true): as telas no motor real sobre o PostgreSQL da prévia, com o "ver como".
    /// Nunca ligada em produção. Ver <see cref="Previa.UsuarioComVerComo"/>.
    /// </summary>
    public const string ChaveDaPreviaNoBanco = "Telas:PreviaNoBanco";

    public static IServiceCollection AddTelas(this IServiceCollection servicos)
    {
        Situacao.RegistroDaSituacao.AddSituacaoDoSistema(servicos);   // v113: medidores do sistema e caixa de erros (Gestão › Auditoria)
        servicos.TryAddScoped<Dialogos>();
        servicos.TryAddScoped<EstadoQueVolta>(); // v113 (.NET 10): o digitado que volta depois da queda da conexão
        // v98 item 8: a versão no nome dos arquivos estáticos; sem wwwroot (testes de tela), o endereço sai como veio.
        servicos.TryAddSingleton(sp => new Estaticos.ArquivosComVersao(
            sp.GetService<IWebHostEnvironment>()?.WebRootFileProvider ?? new Microsoft.Extensions.FileProviders.NullFileProvider()));
        // O endereço público (Acesso:EnderecoPublico) vem do Program; sem ele (testes de tela), o da tela aberta (EnderecoDoPortal).
        servicos.TryAddSingleton(new CDML.Aplicacao.Email.EnderecoPublicoDoSistema(null));
        // O passo "Valores e repasse" do guia do profissional (v88): a Clínica o desenha por DynamicComponent.
        servicos.TryAddSingleton(new Telas.Configuracao.PassoDosValoresDoProfissional(typeof(Telas.Configuracao.ValoresERepasseDoProfissional)));
        servicos.TryAddScoped<Notificacoes>();
        servicos.TryAddSingleton<Portal.LimiteDeEnviosDoPortal>();   // v112: limite de tentativas nos envios do portal
        // v98 (item 15): "Algo não funcionou?" grava o relato numa pasta do servidor (sem banco).
        servicos.TryAddSingleton(sp => new CDML.Web.Moldura.RelatosDeProblema(CDML.Web.Moldura.RelatosDeProblema.PastaDe(sp), sp.GetRequiredService<ILogger<CDML.Web.Moldura.RelatosDeProblema>>()));
        servicos.TryAddScoped<CDML.Web.Moldura.FreioDosRelatos>();
        servicos.TryAddScoped<CDML.Web.Moldura.TituloDaTela>();
        // Os dados da clínica das peças da folha A4 (timbre, assinatura e pé), uma leitura por circuito.
        servicos.TryAddScoped<CDML.Web.Design.ClinicaDaFolha>();
        servicos.TryAddScoped<CDML.Web.Design.AssinaturasDaFolha>(); // v107: a assinatura digitalizada na folha
        // O último acesso ao portal gerado, só na memória da conexão, para a folha A4 imprimir a senha provisória.
        servicos.TryAddScoped<Telas.Recepcao.Portal.CofreDaFolhaDeAcesso>();
        servicos.TryAddScoped<Telas.Financeiro.MemoriaDaDmed>();
        servicos.TryAddScoped<TrocaDeVisao>();
        servicos.TryAddScoped<Moldura.LidosDaCentral>();
        // As telas sobre os serviços reais (Ligacoes/: só tradução). Cada chamada abre o próprio escopo (PorOperacao):
        // nenhum DbContext vive o circuito inteiro. Na prévia, os falsos valem por cima.
        servicos.TryAddSingleton<Ligacoes.MemoriaDaConciliacao>();
        // O teto de conexões ao banco ao mesmo tempo, por circuito (v96): toda chamada PorOperacao passa por ele.
        servicos.TryAddScoped<Ligacoes.LimiteDeLeituras>();
        // v102: quanto uma leitura de apoio (opções de filtro e de campo) espera antes de dizer que falhou.
        servicos.TryAddSingleton(Design.PrazoDasLeiturasDeApoio.Padrao);
        // A moldura (menu, sino, anel) lê de uma vez, numa vaga, com o retrato da pessoa guardado por 20 s (v98).
        servicos.TryAddSingleton<Moldura.CacheDaMoldura>();
        servicos.TryAddScoped<Moldura.LeituraDaMoldura>();
        servicos.TryAddScoped<Moldura.MemoriaDaLeitura>();
        // Recursos (feature flags): o serviço de aplicação é o próprio contrato; na tela, um escopo por chamada (PorOperacao), como
        // as outras ligações. Replace: o AddRecursos() do motor registra antes, sem o escopo por chamada.
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Recursos.IServicoDeRecursos, CDML.Aplicacao.Recursos.ServicoDeRecursos>(sp)));
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Recursos.IAdministracaoDeRecursos, CDML.Aplicacao.Recursos.ServicoDeRecursos>(sp)));
        // A auditoria da gestão: o serviço de aplicação é o contrato; um escopo por chamada, como as outras.
        servicos.TryAddScoped<CDML.Aplicacao.Gestao.ConsultasDaAuditoria>();
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Gestao.IConsultasDaAuditoria, CDML.Aplicacao.Gestao.ConsultasDaAuditoria>(sp)));
        // v107: a assinatura digitalizada do profissional (aba Assinatura e folha A4): o serviço é o contrato; um escopo por chamada.
        servicos.TryAddScoped<CDML.Aplicacao.Cadastros.Profissionais.AssinaturaDoProfissional>();
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Cadastros.Profissionais.IAssinaturaDoProfissional,
            CDML.Aplicacao.Cadastros.Profissionais.AssinaturaDoProfissional>(sp)));
        // v111: os profissionais duplicados (parecidos no guia, aviso na Equipe, juntar): o serviço é o contrato; um escopo por chamada.
        servicos.TryAddScoped<CDML.Aplicacao.Cadastros.Profissionais.ServicoDeProfissionaisDuplicados>();
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Cadastros.Profissionais.IProfissionaisDuplicados,
            CDML.Aplicacao.Cadastros.Profissionais.ServicoDeProfissionaisDuplicados>(sp)));
        // v98 (robô no sistema de verdade, "The reader is closed"): a central de relatórios e o estoque eram injetados direto na
        // tela, com o banco do circuito. Agora, como as outras: um escopo e uma vaga por chamada. Só as telas os usam.
        servicos.TryAddScoped<CDML.Aplicacao.Analise.Relatorios.CentralDeRelatorios>();
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Analise.Relatorios.ICentralDeRelatorios, CDML.Aplicacao.Analise.Relatorios.CentralDeRelatorios>(sp)));
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Analise.Radar.IRadarDoDia, CDML.Aplicacao.Analise.Relatorios.CentralDeRelatorios>(sp)));   // v111
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Analise.Radar.IMesQueVemAi, CDML.Aplicacao.Analise.Relatorios.CentralDeRelatorios>(sp)));   // v111
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Analise.Gestao.IResultadoEProjecao, CDML.Aplicacao.Analise.Relatorios.CentralDeRelatorios>(sp)));   // v122
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Analise.Gestao.IProducaoEAgenda, CDML.Aplicacao.Analise.Relatorios.CentralDeRelatorios>(sp)));   // v122
        servicos.TryAddScoped<CDML.Aplicacao.Analise.Resumo.ServicoDoResumoDaGestao>();
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Analise.Resumo.IResumoDaGestao, CDML.Aplicacao.Analise.Resumo.ServicoDoResumoDaGestao>(sp)));   // v115
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Financeiro.Estoque.IServicoDeEstoque, CDML.Aplicacao.Financeiro.Estoque.ServicoDeEstoque>(sp)));
        // v114: o "atendido sem conta" de Contas a receber lê ao lado da lista: um escopo por chamada.
        servicos.TryAddScoped<CDML.Aplicacao.Recepcao.ServicoDosAtendidosSemConta>();
        servicos.TryAddScoped<CDML.Aplicacao.Recepcao.ServicoDasDevolucoesPendentes>();
        servicos.TryAddScoped<CDML.Aplicacao.Recepcao.ServicoDoUsoDoPacote>();
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Recepcao.IUsoDoPacoteNoAtendimento, CDML.Aplicacao.Recepcao.ServicoDoUsoDoPacote>(sp)));
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Recepcao.IDevolucoesPendentes, CDML.Aplicacao.Recepcao.ServicoDasDevolucoesPendentes>(sp)));
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Recepcao.IAtendidosSemConta, CDML.Aplicacao.Recepcao.ServicoDosAtendidosSemConta>(sp)));
        servicos.TryAddScoped<CDML.Aplicacao.Cadastros.Servicos.ServicoDeJuntarTipos>();
        servicos.Replace(ServiceDescriptor.Scoped(sp => Ligacoes.PorOperacao.Criar<CDML.Aplicacao.Cadastros.Servicos.IJuntarTiposDeAtendimento, CDML.Aplicacao.Cadastros.Servicos.ServicoDeJuntarTipos>(sp)));
        Ligar<IContagensDoMenu, Ligacoes.ContagensSobreOMotor>(servicos);
        Ligar<IPainelFinanceiro, Ligacoes.PainelSobreOMotor>(servicos);
        Ligar<IPainelVivo, Ligacoes.PainelVivoSobreOMotor>(servicos);
        Ligar<Telas.Financeiro.IInicioDoParticular, Telas.Financeiro.InicioDoParticularSobreOMotor>(servicos);
        Ligar<IContasAReceber, Ligacoes.ContasAReceberSobreOMotor>(servicos);
        Ligar<IReciboDaConta, Ligacoes.ContasAReceberSobreOMotor>(servicos);
        Ligar<IContasAPagar, Ligacoes.ContasAPagarSobreOMotor>(servicos);
        Ligar<IContasSimplesNaTela, Ligacoes.ContasSimplesSobreOMotor>(servicos);
        Ligar<INotasFiscaisNaTela, Ligacoes.NotasFiscaisSobreOMotor>(servicos);
        Ligar<ISugestoesDoLancamento, Ligacoes.SugestoesSobreOMotor>(servicos);
        Ligar<ICaixaDoDia, Ligacoes.CaixaSobreOMotor>(servicos);
        Ligar<IConciliacao, Ligacoes.ConciliacaoSobreOMotor>(servicos);
        Ligar<IFluxoDeCaixa, Ligacoes.FluxoSobreOMotor>(servicos);
        Ligar<IFechamentoDoMes, Ligacoes.FechamentoSobreOMotor>(servicos);
        Ligar<ICadastros, Ligacoes.CadastrosSobreOMotor>(servicos);
        Ligar<IIntegracoesDaClinica, Ligacoes.IntegracoesSobreOMotor>(servicos);
        Ligar<IConveniosDaClinica, Ligacoes.ConveniosSobreOMotor>(servicos);
        Ligar<IProfissionaisDaClinica, Ligacoes.ProfissionaisSobreOMotor>(servicos);
        Ligar<IProfissionalCompletoNaTela, Ligacoes.ProfissionalCompletoSobreOMotor>(servicos);
        Ligar<IEspecialidadesNaTela, Ligacoes.EspecialidadesSobreOMotor>(servicos);
        Ligar<ICarteirinhasDoPaciente, Ligacoes.CarteirinhasSobreOMotor>(servicos);
        Ligar<IPainelDoFaturamento, Ligacoes.PainelDoFaturamentoSobreOMotor>(servicos);
        Ligar<IGuiasNaTela, Ligacoes.GuiasSobreOMotor>(servicos);
        Ligar<IAutorizacoesNaTela, Ligacoes.AutorizacoesSobreOMotor>(servicos);
        Ligar<IGlosasNaTela, Ligacoes.GlosasSobreOMotor>(servicos);
        Ligar<IAuditoriaNaTela, Ligacoes.AuditoriaSobreOMotor>(servicos);
        Ligar<ILotesNaTela, Ligacoes.LotesSobreOMotor>(servicos);
        Ligar<IIndicadoresNaTela, Ligacoes.IndicadoresSobreOMotor>(servicos);
        Ligar<IRepasses, Ligacoes.RepassesSobreOMotor>(servicos);
        Ligar<IRepassesDoDia, Ligacoes.RepassesDoDiaSobreOMotor>(servicos);
        Ligar<ITabelaDoRepasseNaTela, Ligacoes.TabelaDoRepasseSobreOMotor>(servicos);
        Ligar<IPacientesNaTela, Ligacoes.PacientesSobreOMotor>(servicos);
        Ligar<IAgendaNaTela, Ligacoes.AgendaSobreOMotor>(servicos);
        Ligar<IFilaNaTela, Ligacoes.FilaSobreOMotor>(servicos);
        Ligar<IRecepcaoV8ANaTela, Ligacoes.RecepcaoV8ASobreOMotor>(servicos);
        Ligar<IPacotesNaTela, Ligacoes.PacotesSobreOMotor>(servicos);
        Ligar<IWhatsAppNaTela, Ligacoes.WhatsAppSobreOMotor>(servicos);
        Ligar<Ligacoes.IRiscoDeFaltaNaTela, Ligacoes.RiscoDeFaltaSobreOMotor>(servicos);
        Ligar<IBalcaoNaTela, Ligacoes.BalcaoSobreOMotor>(servicos);
        Ligar<IEntradasESaidasNaTela, Ligacoes.EntradasESaidasSobreOMotor>(servicos);
        Ligar<Ligacoes.ITrocaDeAtendimentoNaTela, Ligacoes.TrocaDeAtendimentoSobreOMotor>(servicos);
        Ligar<Ligacoes.ICorrecaoDoHorarioNaTela, Ligacoes.CorrecaoDoHorarioSobreOMotor>(servicos); // v118 (A1)
        Ligar<Ligacoes.IProcedimentosNoBalcaoNaTela, Ligacoes.ProcedimentosNoBalcaoSobreOMotor>(servicos);
        Ligar<Ligacoes.IPerguntasNaTela, Ligacoes.PerguntasSobreOMotor>(servicos);
        Ligar<Ligacoes.IComandoDaAgendaNaTela, Ligacoes.ComandoDaAgendaSobreOMotor>(servicos);
        servicos.TryAddScoped<Ligacoes.ComandoDaAgendaPendente>();
        Ligar<ITabelaDoParticularNaTela, Ligacoes.TabelaDoParticularSobreOMotor>(servicos);
        Ligar<Ligacoes.IServicosEPrecosNaTela, Ligacoes.ServicosEPrecosSobreOMotor>(servicos);
        Ligar<IMarcacaoNaTela, Ligacoes.MarcacaoSobreOMotor>(servicos);
        Ligar<IRelacionamentoNaTela, Ligacoes.RelacionamentoSobreOMotor>(servicos);
        Ligar<IPendenciasNaTela, Ligacoes.PendenciasSobreOMotor>(servicos);
        Ligar<IMesaNaTela, Ligacoes.MesaSobreOMotor>(servicos);
        Ligar<IRetencaoNaTela, Ligacoes.RetencaoSobreOMotor>(servicos);
        Ligar<ICrmNaTela, Ligacoes.CrmSobreOMotor>(servicos);
        Ligar<ITermoEDocumentosNaTela, Ligacoes.TermoEDocumentosSobreOMotor>(servicos);
        Ligar<IFaltasNaTela, Ligacoes.FaltasSobreOMotor>(servicos);
        Ligar<IReciboAnualNaTela, Ligacoes.ReciboAnualSobreOMotor>(servicos);
        Ligar<IVisaoDoConsultorioNaTela, Ligacoes.VisaoDoConsultorioSobreOMotor>(servicos);
        Ligar<IAcessoDoPortalNaTela, Ligacoes.AcessoDoPortalSobreOMotor>(servicos);
        Ligar<IRecadosInternosNaTela, Ligacoes.RecadosInternosSobreOMotor>(servicos);
        // O chat da equipe (dono, 21/11/2026): um canal de aviso por servidor; a tela relê no próprio circuito.
        servicos.TryAddSingleton<Moldura.CanalDoChat>();
        // v98-2, item 4: o aviso de agenda mudada (a Infraestrutura publica ao salvar); sem banco (testes de tela, prévia em memória),
        // ninguém publica e as telas só releem quando a própria pessoa grava.
        servicos.TryAddSingleton<CDML.Aplicacao.Recepcao.AvisosDaAgenda>();
        // Revisão da Qualidade do 4f51ddab: ao reconectar o circuito (a rede, a troca de cor), a tela relê o que pode ter perdido.
        if (servicos.All(d => d.ServiceType != typeof(Ligacoes.ConexaoDoCircuito)))
        {
            servicos.AddScoped<Ligacoes.ConexaoDoCircuito>();
            servicos.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler>(sp => sp.GetRequiredService<Ligacoes.ConexaoDoCircuito>());
        }
        Ligar<IChatNaTela, Ligacoes.ChatSobreOMotor>(servicos);
        Ligar<ITreinamentoNaTela, Ligacoes.TreinamentoSobreOMotor>(servicos);
        Ligar<IConsultorioNaTela, Ligacoes.ConsultorioSobreOMotor>(servicos);
        Ligar<IDmedNaTela, Ligacoes.DmedSobreOMotor>(servicos);
        Ligar<IExportacaoNaTela, Ligacoes.ExportacaoSobreOMotor>(servicos);
        Ligar<IDadosDoPacienteNaTela, Ligacoes.DadosDoPacienteSobreOMotor>(servicos);
        Ligar<IConsultorioV8NaTela, Ligacoes.ConsultorioV8SobreOMotor>(servicos);
        Ligar<IImportacaoNaTela, Ligacoes.ImportacaoSobreOMotor>(servicos);
        Ligar<IDocumentosNaTela, Ligacoes.DocumentosSobreOMotor>(servicos);
        Ligar<IClinicoNaTela, Ligacoes.ClinicoSobreOMotor>(servicos);
        Ligar<CDML.Web.Telas.Consultorio.Evolucoes.IEvolucoesNaTela, Ligacoes.EvolucoesSobreOMotor>(servicos);
        Ligar<CDML.Web.Telas.Consultorio.Evolucoes.IKitsNaTela, Ligacoes.KitsSobreOMotor>(servicos);
        Ligar<CDML.Web.Telas.Consultorio.Escrita.IEscritaNaTela, Ligacoes.EscritaSobreOMotor>(servicos); // v111: atalhos, conferência e busca no prontuário
        Ligar<ISalaNaTela, Ligacoes.SalaSobreOMotor>(servicos);
        // A central de avisos fala com os contratos acima (já um escopo por chamada): vale igual no real e na prévia.
        servicos.TryAddScoped<IAvisosDaCentral, Ligacoes.AvisosSobreAsLeituras>();
        // A primeira configuração também só lê os contratos das telas de Cadastros: real e prévia iguais.
        servicos.TryAddScoped<IPrimeiraConfiguracao, Ligacoes.PrimeiraConfiguracaoSobreAsTelas>();
        // v98-2 (Chefe, 30/11/2026, robô no sistema de verdade): nenhuma tela injeta serviço que use o banco do circuito. Os serviços
        // de aplicação que as telas recebem direto passam pelo PorOperacao, sem mudar a tela. TelasSemBancoDoCircuitoTests reprova
        // o que faltar.
        servicos.TryAddScoped<Ligacoes.DentroDeUmaOperacao>();
        PelaOperacao<CDML.Aplicacao.Consultorio.Dicom.IServicoDeExamesDicom, CDML.Aplicacao.Consultorio.Dicom.ServicoDeExamesDicom>(servicos);
        PelaOperacao<CDML.Aplicacao.Consultorio.IDocumentosProfissionais, CDML.Aplicacao.Consultorio.DocumentosProfissionais>(servicos);
        PelaOperacao<CDML.Aplicacao.Consultorio.IMedidasDosLaudos, CDML.Aplicacao.Consultorio.MedidasDosLaudos>(servicos);
        PelaOperacao<CDML.Aplicacao.Consultorio.IServicoDosExamesTrazidos, CDML.Aplicacao.Consultorio.ServicoDosExamesTrazidos>(servicos);
        PelaOperacao<CDML.Aplicacao.Consultorio.Copiloto.IServicoDoAntesDeEntrar, CDML.Aplicacao.Consultorio.Copiloto.ServicoDoAntesDeEntrar>(servicos);
        PelaOperacao<CDML.Aplicacao.Consultorio.Assistente.IServicoDoAssistenteDaConsulta, CDML.Aplicacao.Consultorio.Assistente.ServicoDoAssistenteDaConsulta>(servicos); // v115
        PelaOperacao<CDML.Aplicacao.Portal.IServicoDosPedidosDoPortal, CDML.Aplicacao.Portal.ServicoDosPedidosDoPortal>(servicos);
        PelaOperacao<CDML.Aplicacao.Portal.IServicoDosAvisosDoPaciente, CDML.Aplicacao.Portal.ServicoDosAvisosDoPaciente>(servicos);
        PelaOperacao<CDML.Aplicacao.Portal.IServicoDoOrcamentoNoPortal, CDML.Aplicacao.Portal.ServicoDoOrcamentoNoPortal>(servicos);   // orçamento aceito no portal
        servicos.TryAddScoped<CDML.Web.Telas.Recepcao.AvisosDoPacienteNoDia>();
        PelaOperacao<CDML.Aplicacao.Portal.DepoisDaConsulta.IServicoDepoisDaConsulta, CDML.Aplicacao.Portal.DepoisDaConsulta.ServicoDepoisDaConsulta>(servicos);
        PelaOperacao<CDML.Aplicacao.Analise.Satisfacao.IServicoDaSatisfacao, CDML.Aplicacao.Analise.Satisfacao.ServicoDaSatisfacao>(servicos);
        PelaOperacao<CDML.Aplicacao.Portal.IServicoDaPreConsulta, CDML.Aplicacao.Portal.ServicoDaPreConsulta>(servicos);
        PelaOperacao<CDML.Aplicacao.Consultorio.Teleconsulta.IServicoDaTeleconsulta, CDML.Aplicacao.Consultorio.Teleconsulta.ServicoDaTeleconsulta>(servicos);   // v115
        PelaOperacao<CDML.Aplicacao.Financeiro.Nfse.IServicoDaNfse, CDML.Aplicacao.Financeiro.Nfse.ServicoDaNfse>(servicos);
        PelaOperacao<CDML.Aplicacao.Cadastros.Profissionais.IGravacaoDosValoresDoProfissional, CDML.Aplicacao.Financeiro.Particular.GravacaoDosValoresDoProfissional>(servicos);
        PelaOperacao<CDML.Aplicacao.Crm.IServicoDoCrmNaTela, CDML.Aplicacao.Crm.ServicoDoWhatsAppDoCrm>(servicos);
        PelaOperacao<CDML.Aplicacao.Crm.IConversasDoCrm, CDML.Aplicacao.Crm.ServicoDoWhatsAppDoCrm>(servicos);
        PelaOperacao<CDML.Aplicacao.Recursos.IServicoDeNovidades, CDML.Aplicacao.Recursos.ServicoDeNovidades>(servicos);   // v111: O que há de novo
        PelaOperacao<CDML.Aplicacao.Situacao.IServicoDaCaixaDeErros, CDML.Aplicacao.Situacao.ServicoDaCaixaDeErros>(servicos);   // v113: caixa de erros
        PelaOperacao<CDML.Aplicacao.Situacao.IServicoDasRecusas, CDML.Aplicacao.Situacao.ServicoDasRecusas>(servicos);   // v114: recusas visíveis
        PelaOperacao<CDML.Aplicacao.Analise.Metas.IMetasDaClinica, CDML.Aplicacao.Analise.Metas.ServicoDasMetasDaClinica>(servicos);   // v111: Metas da clínica
        PelaOperacao<CDML.Aplicacao.Recepcao.Retencao.IQuemChamarDeVolta, CDML.Aplicacao.Recepcao.Retencao.ServicoDeQuemChamar>(servicos);   // v111: Quem chamar de volta
        // v111: o "Agora", a história do horário e o melhor horário do paciente (leituras; as peças das telas as injetam direto).
        PelaOperacao<CDML.Aplicacao.Recepcao.Apoio.IServicoDoAgora, CDML.Aplicacao.Recepcao.Apoio.ServicoDoAgora>(servicos);
        PelaOperacao<CDML.Aplicacao.Recepcao.Apoio.IServicoDaHistoriaDoHorario, CDML.Aplicacao.Recepcao.Apoio.ServicoDaHistoriaDoHorario>(servicos);
        PelaOperacao<CDML.Aplicacao.Recepcao.Apoio.IServicoDoMelhorHorario, CDML.Aplicacao.Recepcao.Apoio.ServicoDoMelhorHorario>(servicos);
        // v115: o "A fazer agora" (docs/decisoes/acoes-sugeridas.md): lê a fila e grava só adiar/dispensar, numa operação por chamada.
        PelaOperacao<CDML.Aplicacao.Recepcao.AFazer.IServicoDoAFazer, CDML.Aplicacao.Recepcao.AFazer.ServicoDoAFazer>(servicos);
        return servicos;
    }

    /// <summary>
    /// O serviço de aplicação que a tela injeta: fora de uma operação (a tela, o circuito), o PorOperacao; dentro de uma (outro
    /// serviço que o recebe no construtor, como o guia do profissional com os valores), o próprio serviço, no banco e na transação
    /// dela.
    /// </summary>
    private static void PelaOperacao<TContrato, TServico>(IServiceCollection servicos)
        where TContrato : class
        where TServico : class, TContrato
    {
        servicos.TryAddScoped<TServico>();
        servicos.Replace(ServiceDescriptor.Scoped<TContrato>(sp => sp.GetService<Ligacoes.DentroDeUmaOperacao>() is { Sim: true }
            ? sp.GetRequiredService<TServico>()
            : Ligacoes.PorOperacao.Criar<TContrato, TServico>(sp)));
    }

    private static void Ligar<TContrato, TLigacao>(IServiceCollection servicos)
        where TContrato : class
        where TLigacao : class, TContrato
    {
        servicos.TryAddScoped<TLigacao>();
        servicos.TryAddScoped(sp => Ligacoes.PorOperacao.Criar<TContrato, TLigacao>(sp));
    }

    /// <summary>O catálogo lido uma vez por processo (a reflexão nos assemblies é cara e o resultado não muda).</summary>
    private static readonly Lazy<CDML.Aplicacao.Acesso.CatalogoDePermissoes> CatalogoDaPrevia =
        new(() => new CDML.Aplicacao.Acesso.CatalogoDePermissoes(CDML.Aplicacao.Acesso.CatalogoDePermissoes.AssembliesDoSistema()));

    /// <summary>
    /// A prévia sobre o banco: nada de serviço falso. Por cima dos registros da produção, só o "ver como" (o usuário e o teto da
    /// barreira das telas) e a consulta de CNPJ desligada. Os números saem todos do mesmo banco.
    /// </summary>
    public static IServiceCollection AddPreviaNoBanco(this IServiceCollection servicos)
    {
        servicos.AddSingleton<VerComoNaPrevia>();
        servicos.AddSingleton<CDML.Web.Entrada.Sessao.ILimiteDePermissoes>(sp => sp.GetRequiredService<VerComoNaPrevia>());
        servicos.AddScoped<CDML.Web.Entrada.Sessao.UsuarioAtualDaSessao>();
        servicos.AddScoped<IUsuarioAtual>(sp => new UsuarioComVerComo(
            sp.GetRequiredService<CDML.Web.Entrada.Sessao.UsuarioAtualDaSessao>(), sp.GetRequiredService<VerComoNaPrevia>()));
        servicos.AddSingleton<IConsultaDeCnpj, ConsultaDeCnpjDaPrevia>();
        return servicos;
    }

    /// <summary>Os serviços falsos da prévia. Registrados SEM "Try": na prévia, eles valem sobre qualquer outro.</summary>
    public static IServiceCollection AddPreviaDasTelas(this IServiceCollection servicos)
    {
        servicos.AddSingleton<BancoDaPrevia>();
        // Pacotes (25/11/2026): a tela usa o motor de verdade sobre os dados da recepção da prévia (o mesmo IServicoDePacotes da
        // chegada e do sino), para a venda na tela ser vista pela cobertura. Antes era um banco em memória à parte (PacotesDaPrevia).
        servicos.AddScoped<IPacotesNaTela>(sp => new Ligacoes.PacotesSobreOMotor(sp.GetRequiredService<CDML.Aplicacao.Financeiro.Particular.IServicoDePacotes>()));
        // "Ver como" outro perfil: só existe aqui. O mesmo objeto é o teto da barreira de cada tela (ILimiteDePermissoes).
        servicos.TryAddSingleton(_ => CatalogoDaPrevia.Value);
        servicos.AddSingleton<VerComoNaPrevia>();
        servicos.AddSingleton<CDML.Web.Entrada.Sessao.ILimiteDePermissoes>(sp => sp.GetRequiredService<VerComoNaPrevia>());
        servicos.AddScoped<IUsuarioAtual, UsuarioDaPrevia>();
        servicos.AddScoped<IContagensDoMenu, ContagensDaPrevia>();
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Cadastros.Servicos.IJuntarTiposDeAtendimento, JuntarTiposDaPrevia>());
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recepcao.IAtendidosSemConta, AtendidosSemContaDaPrevia>());
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recepcao.IDevolucoesPendentes, DevolucoesPendentesDaPrevia>());
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recepcao.IUsoDoPacoteNoAtendimento, UsoDoPacoteDaPrevia>());
        servicos.AddScoped<IPainelFinanceiro, PainelDaPrevia>();
        servicos.AddScoped<IPainelVivo, PainelVivoDaPrevia>();
        servicos.AddScoped<Telas.Financeiro.IInicioDoParticular, Telas.Financeiro.InicioDoParticularDaPrevia>();
        // v84: a lista nova de Contas a receber é do motor; Recibo, Estornar e Cancelar dela vão ao motor sobre os dados da prévia.
        servicos.AddScoped<ContasAReceberDaPrevia>();
        servicos.AddScoped<IContasAReceber>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ContasAReceber(sp, sp.GetRequiredService<ContasAReceberDaPrevia>()));
        servicos.AddScoped<IContasAPagar, ContasAPagarDaPrevia>();
        // Rodada v84: as contas simples e as notas usam o motor de verdade sobre os dados da prévia (semente em BalcaoDaPrevia).
        servicos.AddScoped<IContasSimplesNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ContasSimples(sp));
        servicos.AddScoped<IReciboDaConta>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ReciboDaConta(sp));
        servicos.AddScoped<INotasFiscaisNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().NotasFiscais(sp));
        servicos.AddScoped<ISugestoesDoLancamento, SugestoesDaPrevia>();
        servicos.AddScoped<ICaixaDoDia, CaixaDaPrevia>();
        servicos.AddSingleton<IConciliacao, ConciliacaoDaPrevia>();
        servicos.AddScoped<IFluxoDeCaixa, FluxoDaPrevia>();
        servicos.AddScoped<IFechamentoDoMes, FechamentoDaPrevia>();
        servicos.AddScoped<ICadastros, CadastrosDaPrevia>();
        servicos.AddScoped<IIntegracoesDaClinica, IntegracoesDaPrevia>();
        servicos.AddSingleton<FaturamentoDaPrevia>();
        servicos.AddScoped<IConveniosDaClinica, ConveniosDaPrevia>();
        servicos.AddScoped<IPainelDoFaturamento, PainelDoFaturamentoDaPrevia>();
        servicos.AddSingleton<CadastrosDoFaturamentoDaPrevia>();
        servicos.AddScoped<IProfissionaisDaClinica, ProfissionaisDaPrevia>();
        servicos.AddSingleton<EquipeDaPrevia>();
        servicos.AddScoped<IProfissionalCompletoNaTela, ProfissionalCompletoDaPrevia>();
        servicos.AddScoped<ICarteirinhasDoPaciente, CarteirinhasDaPrevia>();
        servicos.AddSingleton<BancoDasGuiasDaPrevia>();
        servicos.AddScoped<IGuiasNaTela, GuiasDaPrevia>();
        servicos.AddScoped<IAutorizacoesNaTela, AutorizacoesDaPrevia>();
        servicos.AddScoped<IGlosasNaTela, GlosasDaPrevia>();
        servicos.AddScoped<IAuditoriaNaTela, AuditoriaDaPrevia>();
        servicos.AddSingleton<MetasDaPrevia>();
        servicos.AddSingleton<BancoDosLotesDaPrevia>();
        servicos.AddScoped<ILotesNaTela, LotesDaPrevia>();
        servicos.TryAddSingleton<IGeradorDeLoteTiss, CDML.Integracoes.Tiss.GeradorDeLoteTiss>();
        servicos.AddScoped<IIndicadoresNaTela, IndicadoresDaPrevia>();
        servicos.AddSingleton<RepassesDoDiaDaPrevia>();
        servicos.AddSingleton<IRepassesDoDia>(sp => sp.GetRequiredService<RepassesDoDiaDaPrevia>());
        servicos.AddSingleton<IRepasses, RepassesDaPrevia>();
        servicos.AddSingleton<ITabelaDoRepasseNaTela, TabelaDoRepasseDaPrevia>();
        servicos.TryAddSingleton<IGeradorDePix, PixDaPrevia>();
        // A recepção na prévia roda o MOTOR de verdade (serviços da recepção e o rascunho da guia) sobre dados fictícios em memória.
        servicos.AddSingleton<RecepcaoDaPrevia>();
        servicos.AddScoped<CDML.Aplicacao.Financeiro.Estoque.IServicoDeEstoque>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Estoque(sp));
        servicos.AddScoped<CDML.Aplicacao.Financeiro.Nfse.IServicoDaNfse>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Nfse(sp));
        servicos.AddScoped<IPacientesNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Pacientes(sp));
        servicos.AddScoped<CDML.Aplicacao.Analise.Relatorios.ICentralDeRelatorios>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Relatorios(sp));
        servicos.AddScoped<CDML.Aplicacao.Analise.Radar.IRadarDoDia>(sp => (CDML.Aplicacao.Analise.Radar.IRadarDoDia)sp.GetRequiredService<RecepcaoDaPrevia>().Relatorios(sp));   // v111
        servicos.AddScoped<CDML.Aplicacao.Analise.Radar.IMesQueVemAi>(sp => (CDML.Aplicacao.Analise.Radar.IMesQueVemAi)sp.GetRequiredService<RecepcaoDaPrevia>().Relatorios(sp));   // v111
        servicos.AddScoped<CDML.Aplicacao.Analise.Gestao.IResultadoEProjecao>(sp => (CDML.Aplicacao.Analise.Gestao.IResultadoEProjecao)sp.GetRequiredService<RecepcaoDaPrevia>().Relatorios(sp));   // v122
        servicos.AddScoped<CDML.Aplicacao.Analise.Gestao.IProducaoEAgenda>(sp => (CDML.Aplicacao.Analise.Gestao.IProducaoEAgenda)sp.GetRequiredService<RecepcaoDaPrevia>().Relatorios(sp));   // v122
        // v115: o resumo do dia da gestão junta o motor real (RDO, painel, glosas, repasses); a prévia em memória mistura serviços falsos
        // (o painel daqui não é o do motor), e os números não bateriam (lição B4). Sem o serviço, o Início não desenha o resumo.
        servicos.RemoveAll<CDML.Aplicacao.Analise.Resumo.IResumoDaGestao>();
        servicos.AddScoped<IAgendaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Agenda(sp));
        servicos.AddScoped<IFilaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Fila(sp));
        servicos.AddScoped<IRecepcaoV8ANaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().V8A(sp));
        servicos.AddScoped<IWhatsAppNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().WhatsApp(sp));
        servicos.AddScoped<Ligacoes.IRiscoDeFaltaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().RiscoDeFalta(sp));
        servicos.AddScoped<IBalcaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Balcao(sp));
        servicos.AddScoped<IEntradasESaidasNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().EntradasESaidas(sp));
        servicos.AddScoped<Ligacoes.ITrocaDeAtendimentoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().TrocaDeAtendimento(sp));
        servicos.AddScoped<Ligacoes.ICorrecaoDoHorarioNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().CorrecaoDoHorario(sp));
        servicos.AddScoped<Ligacoes.IProcedimentosNoBalcaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ProcedimentosNoBalcao(sp));
        servicos.AddScoped<Ligacoes.IPerguntasNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Perguntas(sp));
        servicos.AddScoped<Ligacoes.IComandoDaAgendaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ComandoDaAgenda(sp));
        servicos.AddScoped<ITabelaDoParticularNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().TabelaDoParticular(sp));
        servicos.AddScoped<Ligacoes.IServicosEPrecosNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ServicosEPrecos(sp));
        servicos.AddScoped<CDML.Aplicacao.Cadastros.Profissionais.IGravacaoDosValoresDoProfissional>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ValoresDoProfissional(sp));
        servicos.AddScoped<IMarcacaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Marcacao(sp));
        servicos.AddScoped<IRelacionamentoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Relacionamento(sp));
        servicos.AddScoped<IPendenciasNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Pendencias(sp));
        servicos.AddScoped<IMesaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Mesa(sp));
        servicos.AddScoped<IRetencaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Retencao(sp));
        servicos.AddScoped<ICrmNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Crm(sp));
        servicos.AddScoped<ITermoEDocumentosNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().TermoEDocumentos(sp));
        servicos.AddScoped<IEspecialidadesNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Especialidades(sp));
        servicos.AddScoped<IFaltasNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Faltas(sp));
        servicos.AddScoped<CDML.Aplicacao.Gestao.IConsultasDaAuditoria>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Auditoria(sp));
        servicos.AddScoped<IReciboAnualNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ReciboAnual(sp));
        servicos.AddScoped<IVisaoDoConsultorioNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().VisaoDoConsultorio(sp));
        servicos.AddScoped<IAcessoDoPortalNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().AcessoDoPortal(sp));
        // O portal do paciente na prévia: o mesmo serviço, sobre os dados fictícios da recepção (quem ganhou acesso na prévia entra).
        servicos.AddScoped<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().PortalDoPaciente(sp));
        servicos.AddScoped<CDML.Aplicacao.Portal.IServicoDosPedidosDoPortal>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().PedidosDoPortal(sp));
        servicos.AddScoped<CDML.Aplicacao.Portal.IServicoDosAvisosDoPaciente>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().AvisosDoPaciente(sp));
        servicos.AddScoped<CDML.Aplicacao.Portal.IServicoDoOrcamentoNoPortal>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().OrcamentoNoPortal(sp));
        servicos.TryAddScoped<CDML.Web.Telas.Recepcao.AvisosDoPacienteNoDia>();
        servicos.AddScoped<CDML.Aplicacao.Portal.DepoisDaConsulta.IServicoDepoisDaConsulta>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().DepoisDaConsulta(sp));
        servicos.AddScoped<CDML.Aplicacao.Analise.Satisfacao.IServicoDaSatisfacao>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Satisfacao(sp));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Portal.IServicoDaPreConsulta>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().PreConsultas(sp)));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Consultorio.Teleconsulta.IServicoDaTeleconsulta>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Teleconsulta(sp))); // v115
        servicos.AddScoped<CDML.Aplicacao.Recepcao.Apoio.IServicoDoAgora>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Agora(sp));
        servicos.AddScoped<CDML.Aplicacao.Recepcao.Apoio.IServicoDaHistoriaDoHorario>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().HistoriaDoHorario(sp));
        servicos.AddScoped<CDML.Aplicacao.Recepcao.Apoio.IServicoDoMelhorHorario>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().MelhorHorario(sp));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recepcao.AFazer.IServicoDoAFazer>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().AFazer(sp)));   // v115
        // Documentos profissionais (dono, 26/11/2026): o serviço de verdade sobre os dados fictícios; o Master emite em nome da Dra. Lívia.
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Consultorio.IDocumentosProfissionais>(sp => new DocumentosProfissionaisDaPrevia(
            sp.GetRequiredService<RecepcaoDaPrevia>().DocumentosProfissionais(sp), sp.GetRequiredService<ConsultorioDaPrevia>(), sp.GetRequiredService<ClinicoDaPrevia>(),
            sp.GetRequiredService<CDML.Aplicacao.Portas.IUsuarioAtual>(), () => sp.GetRequiredService<IClinicoNaTela>()))); // v119: o "Corrigir" sobre os documentos da prévia
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Consultorio.IMedidasDosLaudos>(sp => sp.GetRequiredService<ConsultorioDaPrevia>().MedidasDosLaudos(sp))); // v111
        // Rodada v84: o exame DICOM na prévia, o serviço de verdade sobre os dados e os arquivos da prévia.
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Consultorio.Dicom.IServicoDeExamesDicom>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ExamesDicom(sp)));
        servicos.AddScoped<CDML.Aplicacao.Financeiro.Particular.IServicoDePacotes>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().PacotesDaRecepcao(sp));
        servicos.AddScoped<IRecadosInternosNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().RecadosInternos(sp));
        servicos.AddScoped<IChatNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Chat(sp));
        servicos.AddScoped<ITreinamentoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Treinamento(sp));
        // O consultório na prévia: a fila e os atos passam pela recepção da prévia; o prontuário fica em memória.
        servicos.AddSingleton<ConsultorioDaPrevia>();
        servicos.AddScoped<IConsultorioNaTela>(sp => sp.GetRequiredService<ConsultorioDaPrevia>().Servico(sp));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Consultorio.IServicoDosExamesTrazidos>(sp => sp.GetRequiredService<ConsultorioDaPrevia>().ExamesTrazidos(sp)));
        servicos.AddScoped<IDmedNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Dmed(sp));
        servicos.AddScoped<IImportacaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Importacao(sp));
        servicos.AddScoped<IExportacaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Exportacao(sp));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recursos.IServicoDeRecursos>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Recursos(sp)));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recursos.IAdministracaoDeRecursos>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Recursos(sp)));
        // O WhatsApp do CRM na prévia: o serviço de verdade sobre os dados fictícios, sempre em modo simulado.
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Crm.IServicoDoCrmNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().WhatsAppDoCrm(sp)));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Crm.IConversasDoCrm>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().WhatsAppDoCrm(sp)));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recursos.IServicoDeNovidades>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().NovidadesV111(sp)));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Situacao.IServicoDaCaixaDeErros>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().CaixaDeErros(sp)));   // v113
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Situacao.IServicoDasRecusas>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Recusas(sp)));   // v114
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Analise.Metas.IMetasDaClinica>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().MetasDaClinicaV111(sp)));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recepcao.Retencao.IQuemChamarDeVolta>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().QuemChamarV111(sp)));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Crm.IEnvioDeMensagemDoCrm>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().WhatsAppDoCrm(sp)));
        servicos.AddScoped<IDadosDoPacienteNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().DadosDoPaciente(sp));
        servicos.AddSingleton<ConsultorioV8DaPrevia>();
        servicos.AddScoped<IConsultorioV8NaTela>(sp => sp.GetRequiredService<ConsultorioV8DaPrevia>().Servico(sp));
        servicos.AddScoped<IDocumentosNaTela>(sp => sp.GetRequiredService<ConsultorioDaPrevia>().Documentacao(sp));
        servicos.AddSingleton<ClinicoDaPrevia>();
        servicos.AddScoped<IClinicoNaTela>(sp => sp.GetRequiredService<ClinicoDaPrevia>().Servico(sp));
        // v111: o "Antes de entrar" na prévia é a MESMA leitura e a mesma regra do motor, sobre os contratos das telas da prévia.
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Consultorio.Copiloto.IServicoDoAntesDeEntrar, AntesDeEntrarDaPrevia>());
        // v115: o assistente da consulta na prévia: a regra do motor com o adaptador falso (proposta fictícia, nada sai para a rede).
        servicos.Replace(ServiceDescriptor.Singleton<CDML.Aplicacao.Portas.IAssistenteClinico, CDML.Integracoes.Assistente.AssistenteFalso>());
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Consultorio.Assistente.IServicoDoAssistenteDaConsulta, Previa.Assistente.AssistenteDaPrevia>());
        servicos.AddSingleton<EvolucoesDaPrevia>();
        servicos.AddScoped<CDML.Web.Telas.Consultorio.Evolucoes.IEvolucoesNaTela>(sp => sp.GetRequiredService<EvolucoesDaPrevia>().Servico(sp));
        servicos.AddSingleton<KitsDaPrevia>();
        servicos.AddScoped<CDML.Web.Telas.Consultorio.Evolucoes.IKitsNaTela>(sp => sp.GetRequiredService<KitsDaPrevia>().Servico(sp));
        servicos.AddSingleton<EscritaDaPrevia>();
        servicos.AddScoped<CDML.Web.Telas.Consultorio.Escrita.IEscritaNaTela>(sp => sp.GetRequiredService<EscritaDaPrevia>().Servico(sp));
        // v107: a assinatura digitalizada na prévia, em memória (as regras do motor; vale para o id de quem a recebeu).
        servicos.AddSingleton<AssinaturasDaPrevia>();
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Cadastros.Profissionais.IAssinaturaDoProfissional>(sp =>
            sp.GetRequiredService<AssinaturasDaPrevia>().Servico(sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>())));
        servicos.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Cadastros.Profissionais.IProfissionaisDuplicados, ProfissionaisDuplicadosDaPrevia>());
        servicos.AddSingleton<SalaDaPrevia>();
        servicos.AddScoped<ISalaNaTela>(sp => sp.GetRequiredService<SalaDaPrevia>().Servico(sp));
        return servicos;
    }
}
