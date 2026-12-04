namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// Os rascunhos dos formulários do atendimento: a evolução de hoje e o resumo (alergias e remédios em uso), como a pessoa está
/// digitando, antes de gravar. Arquivo à parte: a Atendimento.razor não cresce.
/// </summary>
public partial class Atendimento
{
    private sealed class Evolucao
    {
        public string? Queixa, Pas, Pad, Fc, Temp, Sat, Peso, Texto, Cid;
    }

    private sealed class FormularioDoResumo
    {
        public string? Alergias { get; set; }
        public string? Remedios { get; set; }
    }

    // ───────── v113 (.NET 10): o que está digitado e ainda não foi emitido volta depois da queda da conexão (GuardaDoDigitado). ─────────
    // A evolução não entra: ela se grava sozinha a cada pausa. Entram a receita, o atestado, o pedido de exame, o adendo e a aba.

    /// <summary>O que estava digitado no atendimento quando a conexão caiu. Só texto da tela; o Id confere na volta.</summary>
    private sealed record DigitadoNoAtendimento(Guid Atendimento, string? Aba, string? Itens, string? Orientacoes, string? Dias, string? CidAtestado,
        string? Exame, string? Indicacao, string? Adendo);

    private DigitadoNoAtendimento? _digitadoDeVolta;

    /// <summary>Nulo quando não há nada digitado fora da evolução: nada é guardado.</summary>
    private DigitadoNoAtendimento? DigitadoAgora() =>
        _a is null || new[] { _itens, _orientacoes, _cidAtestado, _exame, _indicacao, _adendo }.All(string.IsNullOrWhiteSpace)
            ? null
            : new DigitadoNoAtendimento(Id, _aba, _itens, _orientacoes, _dias, _cidAtestado, _exame, _indicacao, _adendo);

    private void VoltouODigitado(DigitadoNoAtendimento digitado)
    {
        _digitadoDeVolta = digitado;
        AplicarODigitado();
    }

    /// <summary>Aplica o que voltou, uma vez, depois que o atendimento foi lido (o CarregarAsync chama ao terminar).</summary>
    private void AplicarODigitado()
    {
        if (_digitadoDeVolta is not { } d || _a is null) return;
        _digitadoDeVolta = null;
        if (d.Atendimento != Id) return; // de outro atendimento: nunca se aplica

        (_itens, _orientacoes, _cidAtestado, _exame, _indicacao, _adendo) = (d.Itens, d.Orientacoes, d.CidAtestado, d.Exame, d.Indicacao, d.Adendo);
        if (!string.IsNullOrWhiteSpace(d.Dias)) _dias = d.Dias;
        _itensMudou = !string.IsNullOrWhiteSpace(d.Itens);
        if (d.Aba is AbaAtendimento or AbaEvolucoes || (d.Aba == AbaMapa && _mapaLigado)) _aba = d.Aba!;
        Notificacoes.Sucesso("A conexão voltou. O que você estava digitando continua aqui.");
    }
}
