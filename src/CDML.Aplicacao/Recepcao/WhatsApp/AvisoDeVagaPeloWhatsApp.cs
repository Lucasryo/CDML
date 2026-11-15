using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Recepcao.WhatsApp;

/// <summary>
/// A porta do aviso de vaga da lista de espera ligada ao WhatsApp oficial (<see cref="IServicoDoWhatsApp.OferecerVagaAsync"/>).
/// Fica ligada só quando o servidor tem o envio configurado (WhatsApp__Modo) E a clínica ligou a oferta de vaga (Integrações ›
/// WhatsApp); o consentimento, o celular e a oferta repetida são conferidos pelo serviço do WhatsApp. As três respostas (DX 8): enviado, recusado e não sei;
/// o que é regra da clínica (desligada, já oferecida) volta à recepção como frase, sem registrar oferta.
/// </summary>
public sealed class AvisoDeVagaPeloWhatsApp(IServicoDoWhatsApp whatsApp, IEnvioDeWhatsApp envio, IDadosDoFinanceiro dados) : IAvisoDeVagaAoPaciente
{
    public async Task<bool> LigadoAsync(CancellationToken ct = default) =>
        envio.Modo != ModoDoEnvioDeWhatsApp.Desligado && envio.Configurado
        && await dados.PrimeiroAsync(dados.Ler<ConfiguracaoDoWhatsApp>().Where(c => c.Id == ConfiguracaoDoWhatsApp.IdUnico).Select(c => (bool?)c.OfertaDeVagaLigada), ct)
            .ConfigureAwait(false) == true;

    public async Task<RespostaDoAvisoDeVaga> AvisarAsync(AvisoDeVaga aviso, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        var r = await whatsApp.OferecerVagaAsync(new OfertaDeVagaPorWhatsApp(aviso.PacienteId, aviso.ProfissionalId, aviso.Data, aviso.Inicio, aviso.PedidoId), ct)
            .ConfigureAwait(false);
        if (!r.Sucesso || r.Valor is null)
        {
            throw new RegraVioladaException(r.Mensagem ?? "A oferta por WhatsApp não foi feita: ligue para o paciente.", r.Campo ?? "aviso");
        }

        return Traduzir(r.Valor);
    }

    /// <summary>O desfecho do WhatsApp na resposta da porta. Gravada em arquivo (homologação) não chegou ao paciente: recusado.</summary>
    public static RespostaDoAvisoDeVaga Traduzir(OfertaFeita feita)
    {
        ArgumentNullException.ThrowIfNull(feita);
        return feita.Desfecho switch
        {
            DesfechoDaOferta.Enviada => RespostaDoAvisoDeVaga.Enviado,
            DesfechoDaOferta.NaoSeSabe => RespostaDoAvisoDeVaga.NaoSei,
            DesfechoDaOferta.Recusada or DesfechoDaOferta.SemConsentimento or DesfechoDaOferta.SemCelular or DesfechoDaOferta.SoEmArquivo => RespostaDoAvisoDeVaga.Recusado,
            _ => throw new RegraVioladaException(feita.Frase, "aviso"),
        };
    }
}
