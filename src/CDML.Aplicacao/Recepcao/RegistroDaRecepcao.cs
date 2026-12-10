using CDML.Aplicacao.Portas;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// Registro da recepção. O Program.cs chama depois de <c>AddFaturamento()</c>: usa a mesma porta de dados, o relógio, o usuário
/// atual e o calendário da clínica, e cria o rascunho da guia pelo caso de uso do faturamento.
/// </summary>
public static class RegistroDaRecepcao
{
    public static IServiceCollection AddRecepcao(this IServiceCollection servicos)
    {
        servicos.AddScoped<IServicoDePacientes, ServicoDePacientes>();
        // O acesso do paciente ao portal: gerado no cadastro (decisão do dono, 19/11/2026). Pede IHashDeSenha e IEnvioDeEmail.
        servicos.AddScoped<Portal.IServicoDeAcessoDoPaciente, Portal.ServicoDeAcessoDoPaciente>();
        // O portal do paciente (entrar, consultas, documentos, pagar e marcar), só sobre o paciente da sessão.
        servicos.AddScoped<Portal.IServicoDoPortalDoPaciente, Portal.ServicoDoPortalDoPaciente>();
        // O pedido de agendamento pelo portal (dono, 22/11/2026): pedir, reservar, a recepção responder, expirar; e os avisos.
        servicos.AddScoped<Portal.IAvisoDoPedidoAoPaciente, Portal.AvisoDoPedidoAoPaciente>();
        servicos.AddScoped<Portal.IServicoDosPedidosDoPortal, Portal.ServicoDosPedidosDoPortal>();
        // v111: "Cheguei", "Vou me atrasar", confirmar presença e a vez na espera, pelo portal (avisos; a recepção confirma).
        servicos.AddScoped<Portal.IServicoDosAvisosDoPaciente, Portal.ServicoDosAvisosDoPaciente>();
        // O orçamento enviado ao portal para o paciente aceitar (docs/decisoes/orcamento-aceito-no-portal.md).
        servicos.AddScoped<Portal.IServicoDoOrcamentoNoPortal, Portal.ServicoDoOrcamentoNoPortal>();
        // v111: "Depois da consulta" e "Como foi a consulta?" no portal, e a visão Satisfação da gerência.
        servicos.AddScoped<Portal.DepoisDaConsulta.IServicoDepoisDaConsulta, Portal.DepoisDaConsulta.ServicoDepoisDaConsulta>();
        servicos.AddScoped<Analise.Satisfacao.IServicoDaSatisfacao, Analise.Satisfacao.ServicoDaSatisfacao>();
        // Implantação: pacientes e tabela do particular trazidos por planilha, com prévia, pelos serviços de sempre.
        servicos.AddScoped<Implantacao.IImportacaoPorPlanilha, Implantacao.ImportacaoPorPlanilha>();
        servicos.AddScoped<IServicoDoTermoEDosDocumentos, ServicoDoTermoEDosDocumentos>();
        servicos.AddScoped<IServicoDaAgenda, ServicoDaAgenda>();
        // Rodada v88: o cadastro do profissional completo (quem é, agenda, acesso e valores numa transação; pede ITransacaoDoBanco).
        servicos.AddScoped<Cadastros.Profissionais.IServicoDoProfissionalCompleto, Cadastros.Profissionais.ServicoDoProfissionalCompleto>();
        servicos.AddScoped<Cadastros.Profissionais.IProfissionaisDuplicados, Cadastros.Profissionais.ServicoDeProfissionaisDuplicados>();
        // v107: a assinatura digitalizada do profissional (o Master envia; a folha impressa usa).
        servicos.AddScoped<Cadastros.Profissionais.IAssinaturaDoProfissional, Cadastros.Profissionais.AssinaturaDoProfissional>();
        servicos.AddScoped<IServicoDoAtendimentoSeguro, ServicoDoAtendimentoSeguro>();
        servicos.AddScoped<IServicoDoAtendimento, ServicoDoAtendimento>();
        servicos.AddScoped<IConsultasDaRecepcao, ConsultasDaRecepcao>();
        servicos.AddScoped<IServicoDaFila, ServicoDaFila>();
        // Recepção v8, parte A: orçamento, foto, responsável e espera do dia (a senha saiu na rodada v13).
        servicos.AddScoped<IServicoDaRecepcaoV8A, ServicoDaRecepcaoV8A>();
        servicos.AddScoped<IServicoDeMescla, ServicoDeMescla>();
        servicos.AddScoped<IServicoDasPendencias, ServicoDasPendencias>();
        // Recados internos: para uma pessoa da equipe (aviso no sino) ou para todos (decisão do dono, 19/11/2026).
        servicos.AddScoped<IServicoDosRecadosInternos, ServicoDosRecadosInternos>();
        servicos.AddScoped<IServicoDoChat, ServicoDoChat>();
        // A retenção de pacientes: regras da clínica, a lista de quem não volta e o convite pelo WhatsApp oficial (docs/decisoes/retencao.md).
        servicos.AddScoped<Retencao.IServicoDaRetencao, Retencao.ServicoDaRetencao>();
        servicos.AddScoped<Retencao.IQuemChamarDeVolta, Retencao.ServicoDeQuemChamar>();   // v111
        // CRM (dono, 21/11/2026): contatos de relacionamento e linha do tempo ligados à agenda. O envio é pela porta IEnvioDeMensagemDoCrm, simulada
        // até o Financeiro CDML ligar o adaptador do WhatsApp (TryAdd: o registro dele vence).
        servicos.AddScoped<CDML.Aplicacao.Crm.IServicoDoCrm, CDML.Aplicacao.Crm.ServicoDoCrm>();
        servicos.TryAddScoped<CDML.Aplicacao.Crm.IEnvioDeMensagemDoCrm, CDML.Aplicacao.Crm.EnvioSimuladoDoCrm>();
        // O webhook do WhatsApp (Financeiro CDML) registra a resposta da confirmação por esta porta, com origem "whatsapp".
        servicos.AddScoped<CDML.Aplicacao.Crm.IRegistroDaRespostaDoCrm>(sp => sp.GetRequiredService<CDML.Aplicacao.Crm.IServicoDoCrm>());

        // WhatsApp oficial (Cloud API): a porta IEnvioDeWhatsApp vem das Integrações (AddIntegracoes).
        servicos.AddScoped<WhatsApp.IServicoDoWhatsApp, WhatsApp.ServicoDoWhatsApp>();
        servicos.AddScoped<RiscoDeFalta.IServicoDoRiscoDeFalta, RiscoDeFalta.ServicoDoRiscoDeFalta>();
        servicos.AddScoped<WhatsApp.ExecutorDaConfirmacaoPorWhatsApp>();
        servicos.AddScoped<WhatsApp.ProcessadorDoWebhookDoWhatsApp>();
        // O lado WhatsApp do CRM (21/11/2026): modelos no banco, fila de saída idempotente e a porta que o núcleo do CRM chama.
        // A resposta do paciente vai a IRegistroDaRespostaDoCrm, que o núcleo do CRM registra (o webhook a pede como opcional).
        servicos.AddScoped<Crm.ServicoDoWhatsAppDoCrm>();
        // A porta do CRM (PortaDoCrm.cs): o núcleo registra o simulado com TryAdd; este registro vale por cima, em qualquer ordem.
        servicos.AddScoped<Crm.IEnvioDeMensagemDoCrm>(sp => sp.GetRequiredService<Crm.ServicoDoWhatsAppDoCrm>());
        servicos.AddScoped<Crm.IServicoDoCrmNaTela>(sp => sp.GetRequiredService<Crm.ServicoDoWhatsAppDoCrm>());
        servicos.AddScoped<Crm.IConversasDoCrm>(sp => sp.GetRequiredService<Crm.ServicoDoWhatsAppDoCrm>());
        // Sem as Integrações (testes, ferramentas de linha de comando): o envio do CRM é sempre simulado. As Integrações registram o real.
        servicos.TryAddSingleton<IEnvioDeTemplateDoWhatsApp, Crm.EnvioDoCrmSempreSimulado>();
        servicos.AddScoped<IServicoDoBalcao, ServicoDoBalcao>();
        servicos.AddScoped<IContaDoAtendimento>(sp => (IContaDoAtendimento)sp.GetRequiredService<IServicoDoBalcao>());
        // A trava do pagamento (rodada v13): quanto falta receber para o atendimento começar.
        servicos.AddScoped<IPagamentoDoAtendimento>(sp => (IPagamentoDoAtendimento)sp.GetRequiredService<IServicoDoBalcao>());
        servicos.AddScoped<IRecebimentoNaVenda>(sp => (IRecebimentoNaVenda)sp.GetRequiredService<IServicoDoBalcao>());
        // Caixa simples (26/11/2026): o fechamento automático do dia, chamado pela tarefa das 00h05.
        servicos.AddScoped<IFechamentoAutomatico>(sp => (IFechamentoAutomatico)sp.GetRequiredService<IServicoDoBalcao>());
        // v104: a passada das contas previstas que faltam (a mesma tarefa, na subida e às 00h05).
        servicos.AddScoped<IContaQueFaltou, ServicoDaContaQueFaltou>();
        servicos.AddScoped<IAtendidosSemConta, ServicoDosAtendidosSemConta>();
        servicos.AddScoped<IDevolucoesPendentes, ServicoDasDevolucoesPendentes>();
        servicos.AddScoped<CDML.Aplicacao.Cadastros.Servicos.IJuntarTiposDeAtendimento, CDML.Aplicacao.Cadastros.Servicos.ServicoDeJuntarTipos>();
        servicos.AddScoped<IServicoDasEntradasESaidas>(sp => (IServicoDasEntradasESaidas)sp.GetRequiredService<IServicoDoBalcao>());
        servicos.AddScoped<IServicoDaTabelaDoParticular, ServicoDaTabelaDoParticular>();
        servicos.AddScoped<CDML.Aplicacao.Cadastros.Servicos.IServicosEPrecos, CDML.Aplicacao.Cadastros.Servicos.ServicoDosServicosEPrecos>();
        servicos.AddScoped<CDML.Aplicacao.Cadastros.Profissionais.IGravacaoDosValoresDoProfissional, CDML.Aplicacao.Financeiro.Particular.GravacaoDosValoresDoProfissional>();
        servicos.AddScoped<IServicoDaMarcacao, ServicoDaAgenda>();
        // v100: trocar o atendimento já marcado e ajustar o valor (a regra do dinheiro num lugar só).
        servicos.AddScoped<IServicoDaTrocaDeAtendimento, ServicoDaTrocaDeAtendimento>();
        // v118 (A1): corrigir o profissional ou o paciente do horário de hoje; o dinheiro pelo contrato do Financeiro.
        servicos.AddScoped<IServicoDaCorrecaoDoHorario, ServicoDaCorrecaoDoHorario>();
        servicos.AddScoped<CDML.Aplicacao.Financeiro.IContaNaCorrecaoDoAtendimento, ContaNaCorrecaoProvisoria>();
        servicos.AddScoped<IUsoDoPacoteNoAtendimento, ServicoDoUsoDoPacote>();
        servicos.AddScoped<IServicoDosProcedimentosNoBalcao, ServicoDosProcedimentosNoBalcao>(); // v109
        servicos.AddScoped<CDML.Aplicacao.Perguntas.IServicoDePerguntas, CDML.Aplicacao.Perguntas.ServicoDePerguntas>(); // v111: Pergunte ao CDML
        servicos.AddScoped<ComandoDaAgenda.IServicoDoComandoDaAgenda, ComandoDaAgenda.ServicoDoComandoDaAgenda>(); // agenda por comando escrito
        servicos.AddScoped<IConsultasDaAgenda, ConsultasDaRecepcao>();
        // O aviso de vaga da lista de espera sai pelo WhatsApp oficial; sem o envio configurado no servidor, fica desligado (Ligado falso).
        servicos.AddScoped<IAvisoDeVagaAoPaciente, WhatsApp.AvisoDeVagaPeloWhatsApp>();
        // A autorização prévia do convênio (a agenda e o atendimento leem o estado; as confirmações e os pedidos são do ServicoDoWhatsApp).
        servicos.AddScoped<IServicoDoPreAtendimento, ServicoDoPreAtendimento>();
        servicos.AddScoped<IConsultasDoPreAtendimento, ServicoDoPreAtendimento>();
        // A mesa da secretária. O aviso do imprevisto por mensagem fica desligado até a clínica ter o modelo aprovado na Meta.
        servicos.TryAddScoped<IAvisoDeImprevistoAoPaciente, AvisoDeImprevistoDesligado>();
        servicos.AddScoped<IServicoDaMesa, ServicoDaMesa>();
        // v111: o cartão "Agora", a história do horário e o melhor horário do paciente (só leituras, sobre o que já existe).
        servicos.AddScoped<Apoio.IServicoDoAgora, Apoio.ServicoDoAgora>();
        servicos.AddScoped<Apoio.IServicoDaHistoriaDoHorario, Apoio.ServicoDaHistoriaDoHorario>();
        servicos.AddScoped<Apoio.IServicoDoMelhorHorario, Apoio.ServicoDoMelhorHorario>();
        // v115: o "A fazer agora" (docs/decisoes/acoes-sugeridas.md): sugestões calculadas; só a decisão de adiar ou dispensar é gravada.
        servicos.AddScoped<AFazer.IServicoDoAFazer, AFazer.ServicoDoAFazer>();
        // As especialidades da clínica e o catálogo inicial (docs/decisoes/especialidades-e-exames.md).
        servicos.AddScoped<Cadastros.Especialidades.IServicoDeEspecialidades, Cadastros.Especialidades.ServicoDeEspecialidades>();
        // Recepção v8 · relacionamento: aniversariantes e comprovante de agendamento (só leitura).
        servicos.AddScoped<Relacionamento.IConsultasDoRelacionamento, Relacionamento.ConsultasDoRelacionamento>();
        // Recepção v8 (parte B): o paciente faltoso e o recibo anual do particular para o IR (só lê o balcão, pela porta).
        servicos.AddScoped<Faltas.IServicoDasFaltas, Faltas.ServicoDasFaltas>();
        servicos.TryAddScoped<Recibos.ILeituraDosPagamentosDoParticular, Recibos.LeituraDosPagamentosPeloBalcao>();
        servicos.AddScoped<Recibos.IServicoDoReciboAnual, Recibos.ServicoDoReciboAnual>();
        return servicos;
    }
}
