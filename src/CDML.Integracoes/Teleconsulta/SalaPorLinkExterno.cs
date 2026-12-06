using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Dominio.Consultorio.Teleconsulta;

namespace CDML.Integracoes.Teleconsulta;

/// <summary>
/// v115: o "link externo". A clínica já usa outra ferramenta de vídeo e cola o link da sala em cada horário (na agenda). O
/// sistema não chama ninguém: entrega o mesmo link ao médico e ao paciente, só a quem pode, na hora certa. A outra ferramenta é
/// de terceiro: ligar este adaptador pede a decisão da direção sobre ela (CLAUDE.md, CX 5).
/// </summary>
public sealed class SalaPorLinkExterno : ISalaDeVideo
{
    public const string Identificador = "link-externo";
    public const string FraseSemLink = "Falta o link da sala neste horário. Fale com a recepção.";

    public string Adaptador => OpcoesDaTeleconsulta.AdaptadorLinkExterno;

    public bool Configurada => true;

    public bool PedeLinkExterno => true;

    public string? Pendencia => null;

    public Task<ResultadoDaSala> AbrirAsync(PedidoDaSala pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return Task.FromResult(RegrasDaTeleconsulta.LinkValido(pedido.LinkExterno) is { } link
            ? ResultadoDaSala.Pronta(new SalaDeVideo(Identificador, new Uri(link), new Uri(link)))
            : ResultadoDaSala.Recusada(FraseSemLink));
    }

    public Task<RespostaDaSalaDeVideo> EncerrarAsync(string sala, CancellationToken ct = default) => Task.FromResult(RespostaDaSalaDeVideo.Pronta);
}
