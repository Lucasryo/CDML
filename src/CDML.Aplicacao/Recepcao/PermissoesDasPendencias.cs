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
    [Permissao("Recados", "ver e responder os seus", PerfisDePartida = PerfilDePartida.Profissional | PerfilDePartida.Financeiro | PerfilDePartida.Gerente,
        Descricao = "Ver e responder os recados para você (se for profissional) ou para a sua área (faturamento, financeiro). Nada dos recados dos outros.")]
    public const string ResponderOsMeus = "Recados.ResponderOsMeus";

    /// <summary>Receber os recados para a gerência.</summary>
    [Permissao("Recados", "receber os da gerência", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Receber e responder os recados que a recepção anota para a gerência.")]
    public const string DaGerencia = "Recados.DaGerencia";

    /// <summary>Ler os recados da equipe para você ou para todos (toda a equipe; a conta da TV da sala de espera não).</summary>
    [Permissao("Recados", "ler os da equipe", PerfisDePartida = PerfilDePartida.Financeiro | PerfilDePartida.Recepcao | PerfilDePartida.Profissional
        | PerfilDePartida.Gerente | PerfilDePartida.Enfermagem,
        Descricao = "Ver e marcar como lidos os recados que a gerência, o Master ou a recepção deixaram para você ou para todos. Recebe o aviso no sino.")]
    public const string LerDaEquipe = "Recados.LerDaEquipe";

    /// <summary>Mandar recado interno para uma pessoa da equipe (com aviso no sino) ou para todos (decisão do dono, 19/11/2026).</summary>
    [Permissao("Recados", "mandar recado interno", PerfisDePartida = Balcao,
        Descricao = "Deixar um recado para uma pessoa da equipe, que recebe o aviso no sino, ou para todos. Receber e ler o que é para você não pede permissão.")]
    public const string Internos = "Recados.Internos";

    /// <summary>Acompanhar quem deve voltar e não marcou: agendar, registrar contato, dispensar com motivo.</summary>
    [Permissao("Retornos devidos", "acompanhar", PerfisDePartida = Balcao,
        Descricao = "Ver quem tem retorno a marcar (direito a retorno, pedido do profissional, encaminhamento), registrar a tentativa de contato e dispensar com o motivo.")]
    public const string RetornosDevidos = "Recepcao.RetornosDevidos";

    /// <summary>Protocolar, avisar e entregar documentos (laudo, receita, atestado, relatório).</summary>
    [Permissao("Documentos para entregar", "protocolar e entregar", PerfisDePartida = Balcao,
        Descricao = "Protocolar o documento do paciente (laudo, resultado, receita, atestado, relatório, declaração), pedir ao profissional, avisar o paciente e registrar a retirada (quem, com que documento) ou o envio.")]
    public const string Documentos = "Recepcao.Documentos";
}
