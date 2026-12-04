namespace CDML.Dominio.Recursos;

/// <summary>
/// v111: os recursos do "Depois da consulta" (Portal) e da satisfação dos pacientes (Análise). Cada um liga e desliga sozinho em
/// Configuração › Recursos; a pergunta "Como foi a consulta?" mora na página do "Depois da consulta" e desliga junto com ela.
/// A visão Satisfação não depende da pergunta: com a pergunta desligada, a gerência continua lendo o que já foi respondido.
/// </summary>
public sealed class RecursosDoPortalDepois : IRecursosDaArea
{
    public const string DepoisDaConsulta = "depois-da-consulta";
    public const string ComoFoiAConsulta = "como-foi-a-consulta";
    public const string Satisfacao = "satisfacao-dos-pacientes";

    /// <summary>A rota da página do paciente (sem barra no começo); o id da consulta vem depois.</summary>
    public const string RotaDoDepois = "portal/depois";

    /// <summary>A rota da visão da gerência, dentro da porta "Números e relatórios".</summary>
    public const string RotaDaSatisfacao = "satisfacao";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(DepoisDaConsulta, "Depois da consulta",
            "Para cada consulta realizada, o paciente vê o que ficou combinado: documentos para baixar, retorno, pagamento, recibo e a próxima consulta.",
            "Portal", "Portal › Consultas › Ver o que ficou combinado", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.PortalDoPaciente, Rotas: [RotaDoDepois]),
        new(ComoFoiAConsulta, "Como foi a consulta?",
            "Até 7 dias depois da consulta, o paciente dá uma nota de 0 a 10 e, se quiser, um comentário curto. Uma resposta por consulta.",
            "Portal", "Portal › Consultas › Ver o que ficou combinado › Como foi a consulta?", NovoDesde: "v111", DependeDe: DepoisDaConsulta),
        new(Satisfacao, "Satisfação dos pacientes",
            "O NPS das notas que os pacientes deram no portal: por período, por mês e por profissional, com os comentários. Só Master e Gerente.",
            "Análise", "Análise › Números e relatórios › Satisfação", NovoDesde: "v111", Rotas: [RotaDaSatisfacao]),
    ];
}
