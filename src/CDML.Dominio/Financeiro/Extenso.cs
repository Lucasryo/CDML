namespace CDML.Dominio.Financeiro;

/// <summary>Valor por extenso em reais, para o recibo ("mil duzentos e oitenta e sete reais e cinquenta centavos").</summary>
public static class Extenso
{
    private static readonly string[] Unidades = ["", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze", "catorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove"];
    private static readonly string[] Dezenas = ["", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa"];
    private static readonly string[] Centenas = ["", "cento", "duzentos", "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos"];

    public static string Reais(decimal valor)
    {
        valor = Math.Abs(Dinheiro.Arredondar(valor));
        if (valor >= 1_000_000_000_000m)
        {
            throw new RegraVioladaException("Valor alto demais para escrever por extenso.", "valor");
        }

        var inteiro = (long)Math.Floor(valor);
        var centavos = (int)((valor - inteiro) * 100);
        if (inteiro == 0 && centavos == 0)
        {
            return "zero real";
        }

        var partes = new List<string>();
        if (inteiro > 0)
        {
            var texto = Numero(inteiro);
            var multiploDeMilhao = inteiro >= 1_000_000 && inteiro % 1_000_000 == 0;
            partes.Add(texto + (multiploDeMilhao ? " de" : string.Empty) + (inteiro == 1 ? " real" : " reais"));
        }

        if (centavos > 0)
        {
            partes.Add(Numero(centavos) + (centavos == 1 ? " centavo" : " centavos"));
        }

        return string.Join(" e ", partes);
    }

    private static string Numero(long n)
    {
        if (n == 0)
        {
            return "zero";
        }

        var grupos = new (long Divisor, string Singular, string Plural)[] { (1_000_000_000, "bilhão", "bilhões"), (1_000_000, "milhão", "milhões"), (1_000, "mil", "mil") };
        var partes = new List<(string Texto, long Valor)>();
        var resto = n;
        foreach (var (divisor, singular, plural) in grupos)
        {
            var q = resto / divisor;
            if (q == 0)
            {
                continue;
            }

            partes.Add((divisor == 1_000 && q == 1 ? "mil" : $"{AteMil((int)q)} {(q == 1 ? singular : plural)}", q));
            resto %= divisor;
        }

        if (resto > 0)
        {
            partes.Add((AteMil((int)resto), resto));
        }

        if (partes.Count == 1)
        {
            return partes[0].Texto;
        }

        // "e" antes do último grupo quando ele é menor que cem ou centena redonda: "mil e cem", "dois milhões e quinhentos mil".
        var ultimo = partes[^1];
        var usaE = ultimo.Valor < 100 || ultimo.Valor % 100 == 0;
        return string.Join(' ', partes.Take(partes.Count - 1).Select(p => p.Texto)) + (usaE ? " e " : " ") + ultimo.Texto;
    }

    private static string AteMil(int n)
    {
        if (n == 100)
        {
            return "cem";
        }

        var c = n / 100;
        var d = n % 100;
        var partes = new List<string>();
        if (c > 0)
        {
            partes.Add(Centenas[c]);
        }

        if (d > 0)
        {
            partes.Add(d < 20 ? Unidades[d] : Dezenas[d / 10] + (d % 10 > 0 ? " e " + Unidades[d % 10] : string.Empty));
        }

        return string.Join(" e ", partes);
    }
}
