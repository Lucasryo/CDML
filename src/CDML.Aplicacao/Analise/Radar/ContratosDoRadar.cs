using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Radar;

/// <summary>As regras do Radar do dia. Cada uma tem o nome que a tela mostra em <see cref="RegrasDoRadar.Nome"/>.</summary>
public enum RegraDoRadar
{
    AtendidoSemConta = 1,
    RecebidoSemAtendimento = 2,
    ContaDeQuemNaoVeio = 3,
    RecebimentoEmDobro = 4,
    EstornoSemMotivoClaro = 5,
    ExtraNaoRecebido = 6,
    SaiuSemPagar = 7,
    ConvenioSemGuia = 8,
    FaltasAcimaDoNormal = 9,
    MovimentoAbaixoDoNormal = 10,
}

/// <summary>
/// Os limiares do Radar, num lugar só (v111). Mudar um número aqui muda a regra e o texto do "por que apareceu" juntos.
/// </summary>
public static class LimiaresDoRadar
{
    /// <summary>Com quantas semanas (o mesmo dia da semana) o dia é comparado.</summary>
    public const int Semanas = 4;

    /// <summary>Com menos semanas com movimento que isto, não há comparação (a clínica nova não recebe alarme falso).</summary>
    public const int SemanasMinimas = 2;

    /// <summary>O motivo do estorno com menos letras que isto não explica o que houve ("erro", "ok").</summary>
    public const int LetrasDoMotivoClaro = 10;

    /// <summary>Faltas acima do normal: ao menos tantas faltas no dia…</summary>
    public const int FaltasMinimas = 3;

    /// <summary>…e a taxa do dia tantos pontos percentuais acima da média das semanas.</summary>
    public const decimal PontosDeFaltaAcimaDaMedia = 15m;

    /// <summary>Movimento abaixo do normal: atendidos tantos por cento abaixo da média…</summary>
    public const decimal QuedaDosAtendidos = 30m;

    /// <summary>…numa clínica que atende, em média, ao menos tantos no mesmo dia da semana.</summary>
    public const decimal MediaMinimaDeAtendidos = 5m;
}

/// <summary>Um horário do dia, só com o que as regras olham.</summary>
/// <param name="SemCobranca">Sessão de pacote, ou retorno sem preço na tabela: atendimento que não gera conta, de propósito.</param>
/// <param name="TemConta">Há conta do atendimento (não cancelada), mesmo que já paga ou de valor zero (cortesia).</param>
/// <param name="ContaAberta">O que falta receber da conta do atendimento.</param>
/// <param name="ExtraAberto">O que falta receber da conta do extra (procedimento a mais).</param>
/// <param name="Recebido">O que entrou no balcão por este atendimento, sem o estornado e sem o devolvido.</param>
public sealed record HorarioNoRadar(Guid Id, string Paciente, SituacaoDoAgendamento Situacao, bool Convenio, bool SemCobranca, bool GuiaPendente,
    bool TemConta, decimal ContaAberta, decimal ExtraAberto, decimal Recebido);

/// <summary>Um recebimento do balcão no dia (o comprovante), com o que ficou dele depois de devoluções.</summary>
public sealed record RecebimentoNoRadar(Guid Id, Guid PacienteId, Guid AgendamentoId, string Paciente, decimal Liquido, string Numero);

/// <summary>Um estorno ou devolução do dia.</summary>
public sealed record EstornoNoRadar(string Descricao, string? Paciente, decimal Valor, string? Motivo, string Por);

/// <summary>O mesmo dia da semana, numa semana anterior.</summary>
public sealed record DiaComparado(DateOnly Dia, int Atendidos, int Faltas, decimal Recebido);

/// <summary>Tudo o que as regras leem. <paramref name="DiaFechado"/>: o dia já passou (a comparação com a média só vale no dia inteiro).</summary>
public sealed record FatosDoDia(DateOnly Dia, bool DiaFechado, IReadOnlyList<HorarioNoRadar> Horarios, IReadOnlyList<RecebimentoNoRadar> Recebimentos,
    IReadOnlyList<EstornoNoRadar> Estornos, IReadOnlyList<DiaComparado> SemanasAntes);

/// <summary>Uma linha do Radar: o que foi achado, por que apareceu e onde se acerta.</summary>
/// <param name="Quem">O paciente, ou o assunto quando a linha é do dia inteiro.</param>
/// <param name="Acao">O rótulo do botão que leva à tela onde se acerta.</param>
/// <param name="Endereco">O endereço dessa tela (já com o dia e o atendimento, quando há).</param>
public sealed record AchadoDoRadar(RegraDoRadar Regra, string Quem, string PorQue, decimal? Valor, string Acao, string Endereco);

/// <summary>Os três números do resumo.</summary>
public sealed record NumerosDoRadar(int Atendidos, decimal Faturado, decimal Recebido);

/// <summary>A média das semanas anteriores (só as que tiveram movimento).</summary>
public sealed record MediaDoRadar(int Semanas, decimal Atendidos, decimal Recebido, decimal? TaxaDeFaltas);

/// <summary>
/// As três contas que provam que o dia fecha: quem foi atendido e paga na clínica tem conta; o recebido é o que entrou menos o
/// estornado; e a soma por forma de pagamento dá o mesmo recebido.
/// </summary>
public sealed record ProvaDoRadar(int AtendidosQuePagam, int ComConta, decimal Entradas, decimal Estornos, decimal Recebido, decimal SomaDasFormas)
{
    public bool AtendidosBatem => AtendidosQuePagam == ComConta;
    public bool RecebidoBate => Recebido == Entradas - Estornos;
    public bool FormasBatem => SomaDasFormas == Recebido;
    public bool Bate => AtendidosBatem && RecebidoBate && FormasBatem;
}

/// <summary>O Radar de um dia: o resumo em frases, o que pede atenção e a prova.</summary>
public sealed record RadarDoDia(DateOnly Dia, bool DiaFechado, NumerosDoRadar DoDia, NumerosDoRadar DoMes, MediaDoRadar? Media, IReadOnlyList<string> Resumo,
    IReadOnlyList<AchadoDoRadar> Achados, ProvaDoRadar Prova)
{
    public bool TudoBatendo => Achados.Count == 0 && Prova.Bate;
}

/// <summary>O Radar do dia (v111): só leitura, para quem vê o financeiro. Sem serviço de fora e sem modelo: regras e a média do próprio histórico.</summary>
public interface IRadarDoDia
{
    Task<RadarDoDia> DoDiaAsync(DateOnly dia, CancellationToken ct = default);
}
