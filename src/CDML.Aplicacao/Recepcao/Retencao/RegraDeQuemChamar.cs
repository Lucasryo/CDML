using System.Globalization;

namespace CDML.Aplicacao.Recepcao.Retencao;

/// <summary>O que se sabe do histórico administrativo do paciente (agenda e balcão). Nada clínico entra aqui.</summary>
/// <param name="DiasSem">Há quantos dias foi o último atendimento.</param>
/// <param name="Visitas">Quantas vezes foi atendido.</param>
/// <param name="Faltas">Quantas vezes faltou.</param>
/// <param name="ValorHistorico">O que já pagou no balcão (sem os estornados).</param>
/// <param name="RetornoPedidoPara">A data do retorno que o profissional pediu, depois do último atendimento e já passada; nula se não há.</param>
/// <param name="IntervaloMedioEmDias">A média de dias entre um atendimento e o seguinte; nula com menos de 3 atendimentos.</param>
public sealed record HistoricoParaVoltar(int DiasSem, int Visitas, int Faltas, decimal ValorHistorico, DateOnly? RetornoPedidoPara, int? IntervaloMedioEmDias);

/// <summary>A situação escolhe o texto pronto da mensagem (fixo, sem dado clínico).</summary>
public enum SituacaoDoContato
{
    RetornoPedido = 1,
    VinhaSempre = 2,
    Geral = 3,
}

/// <summary>Um paciente sugerido: a pontuação (só para ordenar a oferta de contato), o porquê em uma linha e a mensagem para copiar.</summary>
/// <param name="NaLista">Está na lista da regra (abre o detalhe dela); falso é quem tem retorno em aberto, cuja porta é Recados e pendências › Retornos.</param>
public sealed record SugeridoParaVoltar(Guid PacienteId, string Paciente, string? Telefone, int DiasSem, int Pontos, string PorQue, SituacaoDoContato Situacao, string Mensagem,
    bool NaLista = true);

/// <summary>
/// v111, "Quem chamar de volta primeiro": a ordem sugerida da lista de Pacientes para voltar, por regra fixa e explicável
/// (nenhum modelo). A pontuação soma cinco partes e serve SÓ para ordenar a oferta de contato: ninguém sai da lista, ninguém é
/// bloqueado nem rebaixado por ela (LGPD, art. 20), e nada clínico entra na conta nem na mensagem.
/// <list type="bullet">
/// <item>Retorno pedido pelo profissional, com a data já passada e ainda em aberto: 35.</item>
/// <item>Quantas vezes veio: 6 ou mais, 25; 3 a 5, 15; 2, 8.</item>
/// <item>Há quanto tempo não vem (quem parou há pouco volta mais fácil): até 120 dias, 20; até 240, 12; até 365, 6.</item>
/// <item>Valor histórico contra a mediana da lista: o dobro ou mais, 10; a mediana ou mais, 5.</item>
/// <item>Costuma comparecer (atendidos ÷ atendidos mais faltas): 90% ou mais, 10; 70% ou mais, 5.</item>
/// </list>
/// </summary>
public static class RegraDeQuemChamar
{
    public const int PontosDoRetorno = 35;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static int Pontos(HistoricoParaVoltar h, decimal medianaDoValor)
    {
        ArgumentNullException.ThrowIfNull(h);
        var pontos = h.RetornoPedidoPara is null ? 0 : PontosDoRetorno;
        pontos += h.Visitas switch { >= 6 => 25, >= 3 => 15, 2 => 8, _ => 0 };
        pontos += h.DiasSem switch { <= 120 => 20, <= 240 => 12, <= 365 => 6, _ => 0 };
        if (medianaDoValor > 0m) pontos += h.ValorHistorico >= medianaDoValor * 2 ? 10 : h.ValorHistorico >= medianaDoValor ? 5 : 0;
        pontos += Presenca(h) switch { >= 90 => 10, >= 70 => 5, _ => 0 };
        return pontos;
    }

    /// <summary>Atendidos ÷ (atendidos + faltas), em % inteiro; sem nenhum dos dois, zero.</summary>
    public static int Presenca(HistoricoParaVoltar h)
    {
        ArgumentNullException.ThrowIfNull(h);
        var marcados = h.Visitas + h.Faltas;
        return marcados <= 0 ? 0 : h.Visitas * 100 / marcados;
    }

    /// <summary>O porquê em uma linha: "Vinha todo mês; última vez há 74 dias; retorno pedido para 10/11".</summary>
    public static string PorQue(HistoricoParaVoltar h)
    {
        ArgumentNullException.ThrowIfNull(h);
        var partes = new List<string>
        {
            h.IntervaloMedioEmDias switch
            {
                <= 45 => "Vinha todo mês",
                <= 135 => $"Vinha a cada {Math.Max(2, (int)Math.Round(h.IntervaloMedioEmDias.Value / 30m, MidpointRounding.AwayFromZero))} meses",
                _ => h.Visitas == 1 ? "Veio 1 vez" : $"Veio {h.Visitas} vezes",
            },
            $"última vez há {h.DiasSem} dias",
        };
        if (h.RetornoPedidoPara is { } retorno) partes.Add($"retorno pedido para {retorno.ToString("dd/MM", PtBr)}");
        if (h.Faltas > 0 && Presenca(h) < 70) partes.Add(h.Faltas == 1 ? "faltou 1 vez" : $"faltou {h.Faltas} vezes");
        return string.Join("; ", partes);
    }

    public static SituacaoDoContato Situacao(HistoricoParaVoltar h)
    {
        ArgumentNullException.ThrowIfNull(h);
        return h.RetornoPedidoPara is not null ? SituacaoDoContato.RetornoPedido
            : h.IntervaloMedioEmDias is <= 135 ? SituacaoDoContato.VinhaSempre
            : SituacaoDoContato.Geral;
    }

    /// <summary>
    /// A mensagem pronta para a recepção copiar: texto fixo por situação, com o primeiro nome e o nome da clínica postos pelo
    /// código. Sem dado clínico, sem diagnóstico, sem o motivo da consulta. O sistema não envia: a recepção copia e manda.
    /// </summary>
    /// <summary>
    /// "do Centro Médico…", "da Clínica…": a concordância sai da primeira palavra do nome. Sem saber o gênero, "a equipe de …".
    /// </summary>
    public static string DeQuem(string clinica)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        var nome = clinica.Trim();
        var primeira = nome.Split(' ', 2)[0];
        bool Eh(string[] palavras) => palavras.Contains(primeira, StringComparer.OrdinalIgnoreCase);
        return Eh(Masculinas) ? $"do {nome}" : Eh(Femininas) ? $"da {nome}" : $"a equipe de {nome}";
    }

    private static readonly string[] Masculinas = ["Centro", "Instituto", "Consultório", "Hospital", "Núcleo", "Espaço", "Laboratório", "Ambulatório", "Grupo"];

    private static readonly string[] Femininas = ["Clínica", "Policlínica", "Casa", "Unidade", "Associação", "Fundação", "Santa"];

    public static string Mensagem(SituacaoDoContato situacao, string primeiroNome, string clinica)
    {
        var ola = string.IsNullOrWhiteSpace(primeiroNome) ? "Olá!" : $"Olá, {primeiroNome.Trim()}!";
        var daClinica = string.IsNullOrWhiteSpace(clinica) ? "Aqui é da clínica." : $"Aqui é {DeQuem(clinica.Trim())}.";
        return situacao switch
        {
            SituacaoDoContato.RetornoPedido => $"{ola} {daClinica} Vimos que o seu retorno ainda não foi marcado. Quer que eu veja um horário para você?",
            SituacaoDoContato.VinhaSempre => $"{ola} {daClinica} Faz um tempo que você não vem. Quer que eu veja um horário para você?",
            _ => $"{ola} {daClinica} Estamos com a agenda aberta e lembramos de você. Quer marcar um horário?",
        };
    }

    /// <summary>A mediana dos valores maiores que zero (quem nunca pagou no balcão não puxa a régua para baixo); zero sem nenhum.</summary>
    public static decimal Mediana(IEnumerable<decimal> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        var lista = valores.Where(v => v > 0m).OrderBy(v => v).ToList();
        if (lista.Count == 0) return 0m;
        return lista.Count % 2 == 1 ? lista[lista.Count / 2] : (lista[(lista.Count / 2) - 1] + lista[lista.Count / 2]) / 2m;
    }

    /// <summary>A ordem "Sugeridos": mais pontos primeiro; no empate, quem parou há menos tempo; depois o nome (ordem estável).</summary>
    public static IReadOnlyList<SugeridoParaVoltar> Ordenar(IEnumerable<SugeridoParaVoltar> sugeridos)
    {
        ArgumentNullException.ThrowIfNull(sugeridos);
        return sugeridos.OrderByDescending(s => s.Pontos).ThenBy(s => s.DiasSem).ThenBy(s => s.Paciente, StringComparer.Create(PtBr, true)).ThenBy(s => s.PacienteId).ToList();
    }

    /// <summary>O corte da lista do dia: os primeiros da ordem e o total de quem estava nela (a tela diz "30 de N" quando corta).</summary>
    public static ListaDeSugeridos Cortar(IReadOnlyList<SugeridoParaVoltar> ordenados, int maximo)
    {
        ArgumentNullException.ThrowIfNull(ordenados);
        return new ListaDeSugeridos(ordenados.Count <= maximo ? ordenados : [.. ordenados.Take(Math.Max(0, maximo))], ordenados.Count);
    }
}

/// <summary>Os sugeridos que a recepção vê e o total de quem estava na ordem (maior que a lista quando ela foi cortada).</summary>
public sealed record ListaDeSugeridos(IReadOnlyList<SugeridoParaVoltar> Itens, int Total)
{
    public static ListaDeSugeridos Vazia { get; } = new([], 0);
}
