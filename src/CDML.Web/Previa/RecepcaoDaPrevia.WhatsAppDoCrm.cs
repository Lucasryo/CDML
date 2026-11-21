using CDML.Aplicacao.Crm;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Crm;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Previa;

/// <summary>
/// O WhatsApp do CRM na prévia: o serviço de verdade sobre os dados fictícios, com um envio que nunca vai à rede (a prévia é
/// sempre "modo simulado"). Semeia os dois modelos sugeridos e três envios fictícios: um simulado, um que falhou e um respondido.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private bool _whatsAppDoCrmSemeado;

    public ServicoDoWhatsAppDoCrm WhatsAppDoCrm(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        lock (_trava)
        {
            if (!_whatsAppDoCrmSemeado)
            {
                _whatsAppDoCrmSemeado = true;
                var autor = new Autor(null, "Joana Exemplo");
                ModeloDeWhatsAppDoCrm? confirmacao = null;
                foreach (var s in ServicoDoWhatsAppDoCrm.Sugeridos)
                {
                    var m = dados.Por(ModeloDeWhatsAppDoCrm.Criar(s.Nome, s.Idioma, s.Categoria, s.Finalidade, s.Corpo, s.Botoes, autor, relogio.Agora.AddDays(-3)));
                    confirmacao ??= m;
                }

                // Os envios vão para pacientes fictícios da prévia (os que já têm celular e consentimento), para a caixa de conversas
                // mostrar a conversa inteira; sem eles, números fictícios fora do cadastro.
                var pacientes = dados.Ler<CDML.Dominio.Cadastros.Contraparte>()
                    .Where(c => c.Tipo == CDML.Dominio.Cadastros.TipoDeContraparte.Paciente && c.Consentimento.WhatsApp && c.Telefone != null).Take(3).ToList();
                // Uma conversa com a janela de 24 h fechada: a resposta de três dias atrás (só modelo aprovado agora).
                if (dados.Ler<CDML.Dominio.Cadastros.Contraparte>().FirstOrDefault(c => c.Nome.StartsWith("Dalva", StringComparison.Ordinal)) is { } dalva)
                {
                    dados.Por(CDML.Dominio.Recepcao.MensagemRecebidaDoWhatsApp.Registrar("wamid.PREVIA-crm-dalva", "5599900090009",
                        CDML.Dominio.Recepcao.TipoDaMensagemRecebida.Texto, "Obrigada pelo atendimento de ontem!", relogio.Agora.AddDays(-3), null, dalva.Id,
                        CDML.Dominio.Recepcao.RespostaDoPaciente.Nenhuma, "Mensagem do paciente (prévia).", false));
                }

                var exemplos = new (string Nome, string Fone, int Horas)[] { ("Ana", "5511900000101", 2), ("Bruno", "5511900000102", 5), ("Carla", "5511900000103", 26) };
                for (var i = 0; i < exemplos.Length; i++)
                {
                    var (nome, fone, horas) = exemplos[i];
                    Guid? pacienteId = null;
                    if (i < pacientes.Count && CDML.Dominio.Recepcao.TelefoneCelular.Normalizar(pacientes[i].Telefone) is { } cel)
                    {
                        (nome, fone, pacienteId) = (pacientes[i].Nome.Split(' ')[0], cel, pacientes[i].Id);
                    }

                    var v = new Dictionary<string, string>(ServicoDoWhatsAppDoCrm.Exemplo) { ["primeiro_nome"] = nome };
                    var e = dados.Por(EnvioDeWhatsAppDoCrm.Enfileirar($"previa:crm:{i}", confirmacao!, fone, pacienteId, null, System.Text.Json.JsonSerializer.Serialize(v),
                        confirmacao!.Preencher(v), autor, relogio.Agora.AddHours(-horas)));
                    switch (i)
                    {
                        case 0: e.MarcarSimulado(relogio.Agora.AddHours(-horas)); break;
                        case 1: e.MarcarFalhou("Número sem WhatsApp (exemplo fictício).", relogio.Agora.AddHours(-horas)); break;
                        default:
                            e.MarcarSimulado(relogio.Agora.AddHours(-horas));
                            e.RegistrarResposta(IntencaoDaResposta.Confirmou, "Confirmo", relogio.Agora.AddHours(-horas + 1));
                            break;
                    }
                }
            }
        }

        return new ServicoDoWhatsAppDoCrm(dados, usuario, relogio, new EnvioDeTemplateDaPreviaDoCrm(), Recursos(sp));
    }

    /// <summary>A prévia nunca manda nada: sempre "não configurado" (modo simulado).</summary>
    private sealed class EnvioDeTemplateDaPreviaDoCrm : IEnvioDeTemplateDoWhatsApp
    {
        public bool Real => false;

        public IReadOnlyList<string> Pendencias => ["Na prévia nada é enviado: o envio de verdade só existe com a API oficial configurada no servidor."];

        public Task<RespostaDoWhatsApp> EnviarAsync(TemplateDoWhatsApp modelo, CancellationToken ct = default) =>
            Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.NaoConfigurado, null, "Prévia: nada sai."));

        public Task<RespostaDoWhatsApp> EnviarTextoAsync(string para, string texto, string chaveDeIdempotencia, CancellationToken ct = default) =>
            Task.FromResult(new RespostaDoWhatsApp(DesfechoExterno.NaoConfigurado, null, "Prévia: nada sai."));
    }
}
