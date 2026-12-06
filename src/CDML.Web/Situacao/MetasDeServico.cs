namespace CDML.Web.Situacao;

/// <summary>
/// As metas de serviço (SLO) que a tela da Situação mostra ao lado do medido. Um lugar só: a decisão
/// (docs/decisoes/slo-e-metas-de-desempenho.md) cita estes números, e o teste <c>MetasDeServicoTests</c> confere que os dois batem.
/// Mudar uma meta é mudar aqui e na decisão, no mesmo PR.
/// </summary>
public static class MetasDeServico
{
    /// <summary>Ação na tela (cdml.tela.tempo, o servidor respondendo a um clique): metade até isto.</summary>
    public const double AcaoP50Ms = 250;

    /// <summary>Ação na tela: 95 de cada 100 até isto (a mesma linha da "lenta" da Situação).</summary>
    public const double AcaoP95Ms = 1000;

    /// <summary>Ação na tela: 99 de cada 100 até isto.</summary>
    public const double AcaoP99Ms = 2500;

    /// <summary>Primeira tela pronta no navegador (prova de carga): 95 de cada 100 abaixo disto (CDML_CARGA_META_MS).</summary>
    public const double TelaProntaP95Ms = 1500;

    /// <summary>/saude: 95 de cada 100 até isto (uma consulta ao banco).</summary>
    public const double SaudeP95Ms = 300;

    /// <summary>Consulta ao banco: acima disto ela é "lenta", contada e registrada (Banco:ConsultaLentaMs).</summary>
    public const double ConsultaLentaMs = 500;

    /// <summary>Erros não tratados por mil ações na tela, no mês.</summary>
    public const double ErrosPorMilAcoes = 1;

    /// <summary>Disponibilidade no horário da clínica, no mês, em %.</summary>
    public const double DisponibilidadeNoHorario = 99.5;
}
