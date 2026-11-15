using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// As permissões do que circula entre a recepção, os profissionais e o paciente: recados, retornos devidos e documentos para
/// entregar (docs/decisoes/recepcao-recados-retornos-documentos.md). A recepção (e o Gerente) cuida de tudo; quem recebe
/// recado (profissional, faturamento, financeiro) vê e responde só os seus. O profissional pede retorno e vê os documentos
/// pedidos a ele pela permissão da própria agenda (<see cref="PermissoesDaRecepcao.VerPropriaAgenda"/>), sempre só os dele.
/// </summary>
public static class PermissoesDasPendencias
{
    private const PerfilDePartida Balcao = PerfilDePartida.Recepcao | PerfilDePartida.Gerente;

    /// <summary>Anotar recados, acompanhar todos, ligar de volta e resolver.</summary>
    [Permissao("Recados", "anotar e acompanhar", PerfisDePartida = Balcao,
        Descricao = "Anotar o recado de quem ligou ou veio ao balcão, para um profissional ou uma área; acompanhar todos, ligar de volta e resolver. O recado de saúde só mostra o assunto a quem anotou e ao profissional.")]
    public const string Recados = "Recepcao.Recados";

    /// <summary>Ver e responder os recados para você (profissional) ou para a sua área (faturamento, financeiro).</summary>
    [Permissao("Recados", "ver e responder os seus", PerfisDePartida = PerfilDePartida.Profissional | PerfilDePartida.Faturamento | PerfilDePartida.Financeiro | PerfilDePartida.Gerente,
        Descricao = "Ver e responder os recados para você (se for profissional) ou para a sua área (faturamento, financeiro). Nada dos recados dos outros.")]
    public const string ResponderOsMeus = "Recados.ResponderOsMeus";

    /// <summary>Receber os recados para a gerência.</summary>
    [Permissao("Recados", "receber os da gerência", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Receber e responder os recados que a recepção anota para a gerência.")]
    public const string DaGerencia = "Recados.DaGerencia";

    /// <summary>Acompanhar quem deve voltar e não marcou: agendar, registrar contato, dispensar com motivo.</summary>
    [Permissao("Retornos devidos", "acompanhar", PerfisDePartida = Balcao,
        Descricao = "Ver quem tem retorno a marcar (direito a retorno, pedido do profissional, encaminhamento), registrar a tentativa de contato e dispensar com o motivo.")]
    public const string RetornosDevidos = "Recepcao.RetornosDevidos";

    /// <summary>Protocolar, avisar e entregar documentos (laudo, receita, atestado, relatório).</summary>
    [Permissao("Documentos para entregar", "protocolar e entregar", PerfisDePartida = Balcao,
        Descricao = "Protocolar o documento do paciente (laudo, resultado, receita, atestado, relatório, declaração), pedir ao profissional, avisar o paciente e registrar a retirada (quem, com que documento) ou o envio.")]
    public const string Documentos = "Recepcao.Documentos";
}
