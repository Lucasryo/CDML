using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Recepcao.ComandoDaAgenda;

/// <summary>
/// A segunda metade da leitura da frase (arquivo à parte: novo até 400 linhas, conferir-tamanho): qual dia e hora são do ato e quais
/// são os de antes (remarcar), os nomes que sobram e o texto normalizado com o que já foi lido.
/// </summary>
public static partial class InterpretadorDoComandoDaAgenda
{
    // ───────────────────────── o do ato e o de antes ─────────────────────────

    private static bool De(string? prep) => prep is "de" or "do" or "da" or "das" or "dos";

    private static bool Para(string? prep) => prep is "para" or "pra" or "pro" or "pras" or "ate";

    /// <summary>
    /// Um dia só por ato. No remarcar, o dia com "de" é o de antes e o com "para" (ou, sem preposição, o último) é o novo. O dia colado
    /// depois de uma hora ("para as 10h de segunda", "das 14h de amanhã") é da mesma hora: o "de" ali só liga a hora ao dia, e quem diz
    /// se é o novo ou o de antes é a preposição da hora (v115, revisão: "para as 10h de segunda" virava o dia de antes).
    /// </summary>
    private static (Lido<DateOnly>? Ato, Lido<DateOnly>? Antes) Separar(List<Lido<DateOnly>> lidos, List<Lido<TimeOnly>> horas, string texto, IntencaoDoComando intencao,
        List<DuvidaDoComando> duvidas)
    {
        if (lidos.Count == 0) return (null, null);
        if (intencao != IntencaoDoComando.Remarcar)
        {
            if (lidos.Count == 1) return (lidos[0], null);
            duvidas.Add(new(CampoDoComando.Dia, $"Dois dias na frase ({string.Join(" e ", lidos.Select(l => $"“{l.Trecho}”"))}): escolha no pop-out."));
            return (null, null);
        }

        string? PrepDoDia(Lido<DateOnly> d) =>
            De(d.Prep) && horas.FirstOrDefault(h => h.Fim <= d.Inicio && texto[h.Fim..d.Inicio].Trim().Length == 0) is { } colada ? colada.Prep : d.Prep;
        var (novos, antes) = Repartir(lidos, PrepDoDia, (_, _) => null);
        if (antes.Count > 1 || novos.Count > 1)
        {
            duvidas.Add(new(CampoDoComando.Dia, "Dias demais na frase: diga o de antes com “de” e o novo com “para”."));
            return (null, null);
        }

        return (novos.FirstOrDefault(), antes.FirstOrDefault());
    }

    /// <summary>
    /// A hora segue o dia que vem logo antes dela ("amanhã 14h para segunda 10h"); "das 14h" é a de antes e "para as 16h" a nova; sem
    /// preposição nem dia antes, a última é a nova.
    /// </summary>
    private static (Lido<TimeOnly>? Ato, Lido<TimeOnly>? Antes) SepararHoras(List<Lido<TimeOnly>> horas, Lido<DateOnly>? diaNovo, Lido<DateOnly>? diaAntes,
        IntencaoDoComando intencao, List<DuvidaDoComando> duvidas)
    {
        if (horas.Count == 0) return (null, null);
        if (intencao != IntencaoDoComando.Remarcar)
        {
            if (horas.Count == 1) return (horas[0], null);
            duvidas.Add(new(CampoDoComando.Hora, $"Duas horas na frase ({string.Join(" e ", horas.Select(l => $"“{l.Trecho}”"))}): escolha no pop-out."));
            return (null, null);
        }

        var dias = new[] { diaNovo, diaAntes }.OfType<Lido<DateOnly>>().ToList();
        var (novas, antigas) = Repartir(horas, h => h.Prep, (h, _) =>
            dias.Where(d => d.Fim <= h.Inicio).OrderByDescending(d => d.Fim).FirstOrDefault() is { } anterior ? anterior == diaAntes : null);
        if (antigas.Count > 1 || novas.Count > 1)
        {
            duvidas.Add(new(CampoDoComando.Hora, "Horas demais na frase: diga a de antes com “das” e a nova com “para as”."));
            return (null, null);
        }

        return (novas.FirstOrDefault(), antigas.FirstOrDefault());
    }

    /// <summary>
    /// Reparte entre o novo e o de antes: primeiro a preposição ("para" novo, "de" antes), depois a âncora (<paramref name="ancora"/>:
    /// verdadeiro, de antes); o que sobra vai para o novo se ele está vazio e é o último solto, senão para o de antes.
    /// </summary>
    private static (List<T> Novos, List<T> Antes) Repartir<T>(List<T> itens, Func<T, string?> prep, Func<T, List<T>, bool?> ancora)
    {
        var novos = itens.Where(i => Para(prep(i))).ToList();
        var antes = itens.Where(i => De(prep(i))).ToList();
        var soltos = itens.Except(novos).Except(antes).ToList();
        foreach (var s in soltos)
        {
            if (ancora(s, itens) is { } deAntes) (deAntes ? antes : novos).Add(s);
        }

        soltos = soltos.Except(novos).Except(antes).ToList();
        for (var i = 0; i < soltos.Count; i++)
        {
            if (novos.Count == 0 && (antes.Count > 0 || i == soltos.Count - 1)) novos.Add(soltos[i]);
            else antes.Add(soltos[i]);
        }

        return (novos, antes);
    }

    // ───────────────────────── nomes ─────────────────────────

    /// <summary>
    /// O que sobra depois do verbo, do tipo, dos dias e das horas: o primeiro pedaço é o paciente; o que vem depois de "com" (ou começa
    /// por Dr./Dra.) é o profissional; outro pedaço solto é a especialidade ("encaixe Maria hoje 16h dermatologia").
    /// </summary>
    private static (string? Paciente, string? Profissional, string? Especialidade) LerNomes(Leitura leitura, List<TrechoDoComando> trechos, List<DuvidaDoComando> duvidas)
    {
        string? paciente = null, profissional = null;
        var especialidades = new List<(string Texto, string Trecho)>();
        foreach (var (ini, fim) in leitura.PedacosLivres())
        {
            foreach (var (pIni, pFim, comCom) in PartirNoCom(leitura.Texto, ini, fim))
            {
                var (a, b) = Aparar(leitura.Texto, pIni, pFim);
                if (a >= b) continue;
                var texto = Espacos().Replace(leitura.Texto[a..b], " ");
                var trecho = Espacos().Replace(leitura.Frase[a..b], " ");
                var primeira = texto.Split(' ')[0];
                if (comCom || Tratamentos.Contains(primeira))
                {
                    if (profissional is null)
                    {
                        var semTratamento = string.Join(' ', texto.Split(' ').SkipWhile(Tratamentos.Contains));
                        if (semTratamento.Length == 0) continue;
                        profissional = semTratamento;
                        trechos.Add(new(CampoDoComando.Profissional, trecho, semTratamento));
                    }
                    else especialidades.Add((texto, trecho));
                }
                else if (paciente is null)
                {
                    if (texto.Any(char.IsAsciiDigit))
                    {
                        duvidas.Add(new(CampoDoComando.Paciente, $"“{trecho}” não parece um nome: confira o paciente.", trecho));
                        paciente = string.Empty;
                        continue;
                    }

                    paciente = texto;
                    trechos.Add(new(CampoDoComando.Paciente, trecho, texto));
                }
                else especialidades.Add((texto, trecho));
            }
        }

        string? especialidade = null;
        if (especialidades.Count > 0)
        {
            especialidade = string.Join(' ', especialidades.Select(e => e.Texto));
            trechos.Add(new(CampoDoComando.Especialidade, string.Join(" ", especialidades.Select(e => e.Trecho)), especialidade));
        }

        return (string.IsNullOrEmpty(paciente) ? null : paciente, profissional, especialidade);
    }

    /// <summary>
    /// O pedaço partido na palavra "com" e antes de Dr./Dra.: o que vem depois é do profissional ("marcar Ana Dra. Lia amanhã" não faz
    /// do "Dra. Lia" um pedaço do nome da paciente; v115, revisão).
    /// </summary>
    private static IEnumerable<(int Ini, int Fim, bool ComCom)> PartirNoCom(string texto, int ini, int fim)
    {
        var inicio = ini;
        var depoisDoCom = false;
        foreach (Match m in Com().Matches(texto[..fim], ini))
        {
            yield return (inicio, m.Index, depoisDoCom);
            inicio = m.Index + m.Length;
            depoisDoCom = true;
        }

        yield return (inicio, fim, depoisDoCom);
    }

    /// <summary>Tira das pontas as palavras de ligação ("para", "da", "o"…); devolve o intervalo que sobra (vazio: nada).</summary>
    private static (int, int) Aparar(string texto, int ini, int fim)
    {
        var palavras = Palavra().Matches(texto[..fim], ini).Cast<Match>().ToList();
        var (i, j) = (0, palavras.Count - 1);
        while (i <= j && Ligacoes.Contains(palavras[i].Value)) i++;
        while (j >= i && Ligacoes.Contains(palavras[j].Value)) j--;
        return i > j ? (0, 0) : (palavras[i].Index, palavras[j].Index + palavras[j].Length);
    }

    // ───────────────────────── o texto ─────────────────────────

    /// <summary>
    /// A frase em minúsculas, sem acento, com a pontuação virando espaço (menos a barra da data e os dois-pontos da hora), letra por
    /// letra: o mesmo tamanho da original, para o trecho de cada campo sair da frase como foi digitada.
    /// </summary>
    public static string Normalizar(string frase)
    {
        ArgumentNullException.ThrowIfNull(frase);
        var sb = new StringBuilder(frase.Length);
        foreach (var c in frase)
        {
            if (char.IsLetter(c))
            {
                var baseDaLetra = c.ToString().Normalize(NormalizationForm.FormD)[0];
                sb.Append(char.ToLowerInvariant(baseDaLetra) is var l && l <= 'z' && l >= 'a' ? l : char.ToLowerInvariant(c));
            }
            else if (char.IsAsciiDigit(c) || c is '/' or ':') sb.Append(c);
            else sb.Append(' ');
        }

        return sb.ToString();
    }

    private sealed record Lido<T>(T Valor, string Trecho, string? Prep, int Inicio, int Fim) where T : struct;

    /// <summary>
    /// A frase e o que dela já foi usado: cada regra lê só o que sobrou, com as posições da original. O usado vira "#" (e não espaço),
    /// para nenhuma regra emendar os dois lados de um pedaço já lido ("14h [para segunda] 10h" não vira 14:10).
    /// </summary>
    private sealed class Leitura(string frase, string texto)
    {
        private readonly bool[] _usado = new bool[texto.Length];

        public string Frase { get; } = frase;

        public string Texto { get; } = texto;

        public string Livre => new(Texto.Select((c, i) => _usado[i] ? '#' : c).ToArray());

        public void Consumir(int inicio, int tamanho)
        {
            for (var i = inicio; i < inicio + tamanho; i++) _usado[i] = true;
        }

        public string Original(Group g) => Frase.Substring(g.Index, g.Length).Trim();

        public string Original(Match m) => Frase.Substring(m.Index, m.Length).Trim();

        /// <summary>Os pedaços que nenhuma regra usou, na ordem da frase.</summary>
        public IEnumerable<(int Ini, int Fim)> PedacosLivres()
        {
            var i = 0;
            while (i < Texto.Length)
            {
                if (_usado[i]) { i++; continue; }
                var ini = i;
                while (i < Texto.Length && !_usado[i]) i++;
                if (Texto[ini..i].Trim().Length > 0) yield return (ini, i);
            }
        }
    }
}
