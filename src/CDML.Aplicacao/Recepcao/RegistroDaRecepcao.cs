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
        // Implantação: pacientes e tabela do particular trazidos por planilha, com prévia, pelos serviços de sempre.
        servicos.AddScoped<Implantacao.IImportacaoPorPlanilha, Implantacao.ImportacaoPorPlanilha>();
        servicos.AddScoped<IServicoDoTermoEDosDocumentos, ServicoDoTermoEDosDocumentos>();
        servicos.AddScoped<IServicoDaAgenda, ServicoDaAgenda>();
        servicos.AddScoped<IServicoDoAtendimentoSeguro, ServicoDoAtendimentoSeguro>();
        servicos.AddScoped<IServicoDoAtendimento, ServicoDoAtendimento>();
        servicos.AddScoped<IServicoDosExamesEmParceria, ServicoDosExamesEmParceria>();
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
        // CRM (dono, 21/11/2026): contatos, funil e linha do tempo ligados à agenda. O envio é pela porta IEnvioDeMensagemDoCrm, simulada
        // até o Financeiro CDML ligar o adaptador do WhatsApp (TryAdd: o registro dele vence).
        servicos.AddScoped<CDML.Aplicacao.Crm.IServicoDoCrm, CDML.Aplicacao.Crm.ServicoDoCrm>();
        servicos.TryAddScoped<CDML.Aplicacao.Crm.IEnvioDeMensagemDoCrm, CDML.Aplicacao.Crm.EnvioSimuladoDoCrm>();
        // O webhook do WhatsApp (Financeiro CDML) registra a resposta da confirmação por esta porta, com origem "whatsapp".
        servicos.AddScoped<CDML.Aplicacao.Crm.IRegistroDaRespostaDoCrm>(sp => sp.GetRequiredService<CDML.Aplicacao.Crm.IServicoDoCrm>());

        // WhatsApp oficial (Cloud API): a porta IEnvioDeWhatsApp vem das Integrações (AddIntegracoes).
        servicos.AddScoped<WhatsApp.IServicoDoWhatsApp, WhatsApp.ServicoDoWhatsApp>();
        servicos.AddScoped<WhatsApp.ExecutorDaConfirmacaoPorWhatsApp>();
        servicos.AddScoped<WhatsApp.ProcessadorDoWebhookDoWhatsApp>();
        servicos.AddScoped<IServicoDoBalcao, ServicoDoBalcao>();
        servicos.AddScoped<IContaDoAtendimento>(sp => (IContaDoAtendimento)sp.GetRequiredService<IServicoDoBalcao>());
        // A trava do pagamento (rodada v13): quanto falta receber para o atendimento começar.
        servicos.AddScoped<IPagamentoDoAtendimento>(sp => (IPagamentoDoAtendimento)sp.GetRequiredService<IServicoDoBalcao>());
        servicos.AddScoped<IRecebimentoNaVenda>(sp => (IRecebimentoNaVenda)sp.GetRequiredService<IServicoDoBalcao>());
        servicos.AddScoped<IServicoDaTabelaDoParticular, ServicoDaTabelaDoParticular>();
        servicos.AddScoped<IServicoDaMarcacao, ServicoDaAgenda>();
        servicos.AddScoped<IConsultasDaAgenda, ConsultasDaRecepcao>();
        // O aviso de vaga da lista de espera sai pelo WhatsApp oficial; sem o envio configurado no servidor, fica desligado (Ligado falso).
        servicos.AddScoped<IAvisoDeVagaAoPaciente, WhatsApp.AvisoDeVagaPeloWhatsApp>();
        // A autorização prévia do convênio (a agenda e o atendimento leem o estado; as confirmações e os pedidos são do ServicoDoWhatsApp).
        servicos.AddScoped<IServicoDoPreAtendimento, ServicoDoPreAtendimento>();
        servicos.AddScoped<IConsultasDoPreAtendimento, ServicoDoPreAtendimento>();
        // A mesa da secretária. O aviso do imprevisto por mensagem fica desligado até a clínica ter o modelo aprovado na Meta.
        servicos.TryAddScoped<IAvisoDeImprevistoAoPaciente, AvisoDeImprevistoDesligado>();
        servicos.AddScoped<IServicoDaMesa, ServicoDaMesa>();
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
