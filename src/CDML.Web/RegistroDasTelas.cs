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

    public static IServiceCollection AddTelas(this IServiceCollection servicos)
    {
        servicos.TryAddScoped<Dialogos>();
        servicos.TryAddScoped<Notificacoes>();
        servicos.TryAddScoped<TrocaDeVisao>();
        servicos.TryAddScoped<Moldura.LidosDaCentral>();
        // As telas sobre os serviços reais (Ligacoes/: só tradução). Cada chamada abre o próprio escopo (PorOperacao):
        // nenhum DbContext vive o circuito inteiro. Na prévia, os falsos valem por cima.
        servicos.TryAddSingleton<Ligacoes.MemoriaDaConciliacao>();
        Ligar<IContagensDoMenu, Ligacoes.ContagensSobreOMotor>(servicos);
        Ligar<IPainelFinanceiro, Ligacoes.PainelSobreOMotor>(servicos);
        Ligar<IPainelVivo, Ligacoes.PainelVivoSobreOMotor>(servicos);
        Ligar<IContasAReceber, Ligacoes.ContasAReceberSobreOMotor>(servicos);
        Ligar<IContasAPagar, Ligacoes.ContasAPagarSobreOMotor>(servicos);
        Ligar<ICaixaDoDia, Ligacoes.CaixaSobreOMotor>(servicos);
        Ligar<IConciliacao, Ligacoes.ConciliacaoSobreOMotor>(servicos);
        Ligar<IFluxoDeCaixa, Ligacoes.FluxoSobreOMotor>(servicos);
        Ligar<IFechamentoDoMes, Ligacoes.FechamentoSobreOMotor>(servicos);
        Ligar<ICadastros, Ligacoes.CadastrosSobreOMotor>(servicos);
        Ligar<IIntegracoesDaClinica, Ligacoes.IntegracoesSobreOMotor>(servicos);
        Ligar<IReguaDeCobranca, Ligacoes.ReguaSobreOServico>(servicos);
        Ligar<IConveniosDaClinica, Ligacoes.ConveniosSobreOMotor>(servicos);
        Ligar<IProfissionaisDaClinica, Ligacoes.ProfissionaisSobreOMotor>(servicos);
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
        Ligar<IPacientesNaTela, Ligacoes.PacientesSobreOMotor>(servicos);
        Ligar<IAgendaNaTela, Ligacoes.AgendaSobreOMotor>(servicos);
        Ligar<IFilaNaTela, Ligacoes.FilaSobreOMotor>(servicos);
        Ligar<IWhatsAppNaTela, Ligacoes.WhatsAppSobreOMotor>(servicos);
        Ligar<IBalcaoNaTela, Ligacoes.BalcaoSobreOMotor>(servicos);
        Ligar<ITabelaDoParticularNaTela, Ligacoes.TabelaDoParticularSobreOMotor>(servicos);
        Ligar<IMarcacaoNaTela, Ligacoes.MarcacaoSobreOMotor>(servicos);
        Ligar<IPreAtendimentoNaTela, Ligacoes.PreAtendimentoSobreOMotor>(servicos);
        Ligar<IExamesEmParceriaNaTela, Ligacoes.ExamesEmParceriaSobreOMotor>(servicos);
        // O atalho "Ligação" (moldura, Ctrl K, Pré-atendimento): uma porta por circuito para o mesmo painel.
        servicos.TryAddScoped<PortaDaLigacao>();
        Ligar<IPendenciasNaTela, Ligacoes.PendenciasSobreOMotor>(servicos);
        Ligar<IMesaNaTela, Ligacoes.MesaSobreOMotor>(servicos);
        Ligar<IRetencaoNaTela, Ligacoes.RetencaoSobreOMotor>(servicos);
        Ligar<IConsultorioNaTela, Ligacoes.ConsultorioSobreOMotor>(servicos);
        Ligar<IConsultorioV8NaTela, Ligacoes.ConsultorioV8SobreOMotor>(servicos);
        // A central de avisos fala com os contratos acima (já um escopo por chamada): vale igual no real e na prévia.
        servicos.TryAddScoped<IAvisosDaCentral, Ligacoes.AvisosSobreAsLeituras>();
        return servicos;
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

    /// <summary>Os serviços falsos da prévia. Registrados SEM "Try": na prévia, eles valem sobre qualquer outro.</summary>
    public static IServiceCollection AddPreviaDasTelas(this IServiceCollection servicos)
    {
        servicos.AddSingleton<BancoDaPrevia>();
        // "Ver como" outro perfil: só existe aqui. O mesmo objeto é o teto da barreira de cada tela (ILimiteDePermissoes).
        servicos.TryAddSingleton(_ => CatalogoDaPrevia.Value);
        servicos.AddSingleton<VerComoNaPrevia>();
        servicos.AddSingleton<CDML.Web.Entrada.Sessao.ILimiteDePermissoes>(sp => sp.GetRequiredService<VerComoNaPrevia>());
        servicos.AddScoped<IUsuarioAtual, UsuarioDaPrevia>();
        servicos.AddScoped<IContagensDoMenu, ContagensDaPrevia>();
        servicos.AddScoped<IPainelFinanceiro, PainelDaPrevia>();
        servicos.AddScoped<IPainelVivo, PainelVivoDaPrevia>();
        servicos.AddScoped<IContasAReceber, ContasAReceberDaPrevia>();
        servicos.AddScoped<IContasAPagar, ContasAPagarDaPrevia>();
        servicos.AddScoped<ICaixaDoDia, CaixaDaPrevia>();
        servicos.AddSingleton<IConciliacao, ConciliacaoDaPrevia>();
        servicos.AddScoped<IFluxoDeCaixa, FluxoDaPrevia>();
        servicos.AddScoped<IFechamentoDoMes, FechamentoDaPrevia>();
        servicos.AddScoped<ICadastros, CadastrosDaPrevia>();
        servicos.AddScoped<IIntegracoesDaClinica, IntegracoesDaPrevia>();
        servicos.AddScoped<IReguaDeCobranca, ReguaDaPrevia>();
        servicos.AddSingleton<FaturamentoDaPrevia>();
        servicos.AddScoped<IConveniosDaClinica, ConveniosDaPrevia>();
        servicos.AddScoped<IPainelDoFaturamento, PainelDoFaturamentoDaPrevia>();
        servicos.AddSingleton<CadastrosDoFaturamentoDaPrevia>();
        servicos.AddScoped<IProfissionaisDaClinica, ProfissionaisDaPrevia>();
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
        servicos.AddSingleton<IRepasses, RepassesDaPrevia>();
        servicos.TryAddSingleton<IGeradorDePix, PixDaPrevia>();
        // A recepção na prévia roda o MOTOR de verdade (serviços da recepção e o rascunho da guia) sobre dados fictícios em memória.
        servicos.AddSingleton<RecepcaoDaPrevia>();
        servicos.AddScoped<IPacientesNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Pacientes(sp));
        servicos.AddScoped<IAgendaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Agenda(sp));
        servicos.AddScoped<IFilaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Fila(sp));
        servicos.AddScoped<IWhatsAppNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().WhatsApp(sp));
        servicos.AddScoped<IBalcaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Balcao(sp));
        servicos.AddScoped<ITabelaDoParticularNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().TabelaDoParticular(sp));
        servicos.AddScoped<IMarcacaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Marcacao(sp));
        servicos.AddScoped<IPreAtendimentoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().PreAtendimento(sp));
        servicos.AddScoped<IExamesEmParceriaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().ExamesEmParceria(sp));
        servicos.AddScoped<IPendenciasNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Pendencias(sp));
        servicos.AddScoped<IMesaNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Mesa(sp));
        servicos.AddScoped<IRetencaoNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Retencao(sp));
        servicos.AddScoped<IEspecialidadesNaTela>(sp => sp.GetRequiredService<RecepcaoDaPrevia>().Especialidades(sp));
        // O consultório na prévia: a fila e os atos passam pela recepção da prévia; o prontuário fica em memória.
        servicos.AddSingleton<ConsultorioDaPrevia>();
        servicos.AddScoped<IConsultorioNaTela>(sp => sp.GetRequiredService<ConsultorioDaPrevia>().Servico(sp));
        servicos.AddSingleton<ConsultorioV8DaPrevia>();
        servicos.AddScoped<IConsultorioV8NaTela>(sp => sp.GetRequiredService<ConsultorioV8DaPrevia>().Servico(sp));
        return servicos;
    }
}
