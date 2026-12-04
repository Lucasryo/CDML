using System.Globalization;

namespace CDML.Dominio.Recepcao;

/// <summary>A faixa do risco de falta. A ordem do número é a da prioridade do contato (Alto primeiro).</summary>
public enum FaixaDoRiscoDeFalta
{
    Baixo = 0,
    Medio = 1,
    Alto = 2
}

/// <summary>O que a regra olha, e só isso: o histórico do paciente na clínica e como este horário foi marcado.</summary>
/// <param name="Veio">Quantas vezes o paciente veio (chegou ou foi atendido) antes deste horário.</param>
/// <param name="Faltou">Quantas vezes faltou antes deste horário.</param>
/// <param name="Ultimas">As últimas situações (veio ou faltou), da mais recente para a mais antiga; a regra olha as 4 primeiras.</param>
/// <param name="PrimeiraVez">Nunca veio nem faltou no histórico que a regra olha: sem consulta anterior registrada.</param>
/// <param name="DiasDeAntecedencia">Quantos dias antes da consulta o horário foi marcado.</param>
/// <param name="Confirmou">O horário já está confirmado.</param>
public sealed record SinaisDoRiscoDeFalta(int Veio, int Faltou, IReadOnlyList<SituacaoDoAgendamento> Ultimas, bool PrimeiraVez, int DiasDeAntecedencia, bool Confirmou);

/// <summary>A faixa e o porquê, em uma linha. Sem sinal nenhum: Baixo e texto vazio.</summary>
public sealed record RiscoDeFalta(FaixaDoRiscoDeFalta Faixa, string PorQue, int Pontos)
{
    public string Rotulo => RegraDoRiscoDeFalta.Rotulo(Faixa);
}

/// <summary>
/// v111, "Confirmar primeiro": a chance de falta de um horário, por REGRA (pontos somados, sem modelo de IA nem serviço de fora),
/// sempre com o porquê em português simples.
/// LGPD, art. 20: o risco serve SÓ para a recepção escolher quem contatar primeiro. Nunca esconde, nega, cancela nem muda o horário
/// de ninguém, e não entra em nenhuma outra decisão do sistema. Quem lê esta regra recebe a lista inteira, só reordenada.
/// Os limiares moram todos aqui.
/// </summary>
public static class RegraDoRiscoDeFalta
{
    /// <summary>Quantas das últimas situações a regra olha.</summary>
    public const int Ultimas = 4;

    public const int PontosDeDuasFaltasRecentes = 4;
    public const int PontosDeUmaFaltaRecente = 2;

    /// <summary>Sem falta recente, o histórico inteiro ainda pesa um pouco: a partir de 2 faltas e de 25% das vezes.</summary>
    public const int PontosDoHistorico = 1;
    public const int FaltasNoHistorico = 2;
    public const int PorCentoNoHistorico = 25;

    public const int DiasDeMuitaAntecedencia = 30;
    public const int PontosDeMuitaAntecedencia = 2;
    public const int DiasDeAntecedencia = 14;
    public const int PontosDeAntecedencia = 1;

    public const int PontosDaPrimeiraVez = 1;

    /// <summary>Só pesa quando já há outro sinal: sozinho, "não confirmou" não diz nada.</summary>
    public const int PontosSemConfirmar = 1;
    public const int DescontoDeQuemConfirmou = 1;

    public const int PontosDoAlto = 5;
    public const int PontosDoMedio = 3;

    public static RiscoDeFalta Avaliar(SinaisDoRiscoDeFalta sinais)
    {
        ArgumentNullException.ThrowIfNull(sinais);
        var pontos = 0;
        var partes = new List<string>();

        var ultimas = sinais.Ultimas.Take(Ultimas).ToList();
        var recentes = ultimas.Count(s => s == SituacaoDoAgendamento.Faltou);
        var total = sinais.Veio + sinais.Faltou;
        if (recentes > 0)
        {
            pontos += recentes >= 2 ? PontosDeDuasFaltasRecentes : PontosDeUmaFaltaRecente;
            partes.Add(ultimas.Count == 1 ? "faltou na última consulta" : $"faltou {Numero(recentes)} das últimas {Numero(ultimas.Count)}");
        }
        else if (sinais.Faltou >= FaltasNoHistorico && sinais.Faltou * 100 >= PorCentoNoHistorico * total)
        {
            pontos += PontosDoHistorico;
            partes.Add($"faltou {Numero(sinais.Faltou)} de {Numero(total)} vezes");
        }

        if (sinais.DiasDeAntecedencia >= DiasDeAntecedencia)
        {
            pontos += sinais.DiasDeAntecedencia >= DiasDeMuitaAntecedencia ? PontosDeMuitaAntecedencia : PontosDeAntecedencia;
            partes.Add($"marcado {Numero(sinais.DiasDeAntecedencia)} dias antes da consulta");
        }

        if (sinais.PrimeiraVez)
        {
            pontos += PontosDaPrimeiraVez;
            partes.Add("sem consulta anterior registrada");
        }

        if (pontos == 0) return new RiscoDeFalta(FaixaDoRiscoDeFalta.Baixo, string.Empty, 0);

        pontos += sinais.Confirmou ? -DescontoDeQuemConfirmou : PontosSemConfirmar;
        partes.Add(sinais.Confirmou ? "já confirmou" : "ainda não confirmou");

        var faixa = pontos >= PontosDoAlto ? FaixaDoRiscoDeFalta.Alto : pontos >= PontosDoMedio ? FaixaDoRiscoDeFalta.Medio : FaixaDoRiscoDeFalta.Baixo;
        // Quem já confirmou nunca é Alto: a recepção já falou com ele.
        if (sinais.Confirmou && faixa == FaixaDoRiscoDeFalta.Alto) faixa = FaixaDoRiscoDeFalta.Medio;

        var texto = string.Join(" · ", partes);
        return new RiscoDeFalta(faixa, char.ToUpper(texto[0], CultureInfo.GetCultureInfo("pt-BR")) + texto[1..], pontos);
    }

    public static string Rotulo(FaixaDoRiscoDeFalta faixa) => faixa switch
    {
        FaixaDoRiscoDeFalta.Alto => "Risco alto",
        FaixaDoRiscoDeFalta.Medio => "Risco médio",
        _ => "Risco baixo",
    };

    private static string Numero(int n) => n.ToString(CultureInfo.InvariantCulture);
}
