using CDML.Aplicacao.Implantacao;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>
/// A primeira configuração como Trilha viva: um passo por etapa. Só traduz o <see cref="RoteiroAvaliado"/> (nenhuma regra
/// nova): pronto vira "feita"; o que falta espera a pessoa, com a ação "Configurar" quando ela pode abrir a tela do passo;
/// o que não foi lido fica pendente, com a frase de quem confere. "Atual" nunca: nada roda sozinho aqui.
/// </summary>
public static class TrilhaDaPrimeiraConfiguracao
{
    public const string Configurar = "configurar";

    public static EstadoTrilha Montar(RoteiroAvaliado roteiro, Func<string, bool> podeAbrir)
    {
        ArgumentNullException.ThrowIfNull(roteiro);
        ArgumentNullException.ThrowIfNull(podeAbrir);
        var etapas = roteiro.Passos.Select(p => p.Situacao switch
        {
            SituacaoDoPasso.Pronto => new EtapaDaTrilha(p.Id, p.Rotulo, EstadoDaEtapa.Feita, p.Frase),
            SituacaoDoPasso.Falta => new EtapaDaTrilha(p.Id, p.Rotulo, EstadoDaEtapa.Espera, p.Frase, "Falta",
                podeAbrir(p.Endereco) ? new AcaoDaEtapa(Configurar, "Configurar") : null),
            _ => new EtapaDaTrilha(p.Id, p.Rotulo, EstadoDaEtapa.Pendente, p.Frase),
        }).ToList();
        var contexto = roteiro.ProntoParaAbrir ? "pronta para abrir" : $"{roteiro.Prontos} de {roteiro.Passos.Count} prontos";
        return new EstadoTrilha("Primeira configuração", etapas, contexto,
            Anuncio: roteiro.Proximo is { } prox ? $"Próximo passo: {prox.Rotulo}." : "Tudo pronto para o primeiro atendimento.");
    }
}
