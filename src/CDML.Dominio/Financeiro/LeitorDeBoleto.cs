namespace CDML.Dominio.Financeiro;

public enum TipoDeBoleto
{
    /// <summary>Boleto de cobrança bancária: linha digitável de 47 dígitos.</summary>
    Bancario = 1,

    /// <summary>Conta de consumo e tributo (arrecadação): linha de 48 dígitos começando por 8.</summary>
    Concessionaria = 2
}

/// <summary>O que a linha digitável diz. Vencimento nulo quando a linha não traz (conta de consumo ou fator zero).</summary>
public sealed record BoletoLido(
    TipoDeBoleto Tipo,
    string LinhaDigitavel,
    string CodigoDeBarras,
    string? CodigoDoBanco,
    string? NomeDoBanco,
    decimal? Valor,
    DateOnly? Vencimento,
    string? Segmento,
    string? Observacao);

/// <summary>
/// Lê a linha digitável (ou o código de barras de 44 dígitos) e confere os dígitos verificadores.
/// Puro: não fala com banco nenhum.
/// <para>
/// Fator de vencimento (boleto bancário): dias contados a partir de 07/10/1997. O fator chegou a
/// 9999 em 21/02/2025 e, pela regra da FEBRABAN, recomeçou em 1000 no dia 22/02/2025; a cada 9000
/// dias o ciclo se repete. Um mesmo fator vale para datas de ciclos diferentes: escolhe-se a data
/// mais próxima do dia de referência (hoje), que é a que um boleto em circulação pode ter.
/// </para>
/// </summary>
public static class LeitorDeBoleto
{
    public static readonly DateOnly BaseDoFatorAntigo = new(1997, 10, 7);
    public static readonly DateOnly InicioDoNovoCiclo = new(2025, 2, 22);
    public const int DiasPorCiclo = 9000;

    private static readonly Dictionary<string, string> Bancos = new()
    {
        ["001"] = "Banco do Brasil",
        ["033"] = "Santander",
        ["041"] = "Banrisul",
        ["070"] = "BRB",
        ["077"] = "Inter",
        ["104"] = "Caixa Econômica Federal",
        ["208"] = "BTG Pactual",
        ["237"] = "Bradesco",
        ["260"] = "Nu Pagamentos",
        ["290"] = "PagSeguro",
        ["323"] = "Mercado Pago",
        ["336"] = "C6 Bank",
        ["341"] = "Itaú Unibanco",
        ["422"] = "Safra",
        ["748"] = "Sicredi",
        ["756"] = "Sicoob",
    };

    private static readonly Dictionary<char, string> Segmentos = new()
    {
        ['1'] = "Prefeituras",
        ['2'] = "Saneamento",
        ['3'] = "Energia elétrica e gás",
        ['4'] = "Telecomunicações",
        ['5'] = "Órgãos governamentais",
        ['6'] = "Carnês e assemelhados",
        ['7'] = "Multas de trânsito",
        ['9'] = "Uso exclusivo do banco",
    };

    /// <summary>Lê e confere. Recusa com frase que diz qual parte está errada.</summary>
    public static BoletoLido Ler(string? texto, DateOnly referencia)
    {
        var d = texto is null ? string.Empty : new string(texto.Where(char.IsAsciiDigit).ToArray());
        return d.Length switch
        {
            47 => LerBancario(d, referencia),
            48 => LerConcessionaria(d),
            44 when d[0] == '8' => LerConcessionaria(LinhaDoCodigoDeConcessionaria(d)),
            44 => LerBancario(LinhaDoCodigoBancario(d), referencia),
            0 => throw new RegraVioladaException("Cole ou digite a linha digitável do boleto.", "linhaDigitavel"),
            _ => throw new RegraVioladaException(
                $"A linha tem {d.Length} números. Boleto de banco tem 47; conta de consumo ou imposto tem 48; código de barras tem 44.", "linhaDigitavel"),
        };
    }

    public static DateOnly? DataDoFator(int fator, DateOnly referencia)
    {
        if (fator == 0)
        {
            return null;
        }

        if (fator < 1000)
        {
            return BaseDoFatorAntigo.AddDays(fator);
        }

        // Candidatos: ciclo antigo (base 07/10/1997) e ciclos a partir de 22/02/2025, de 9000 em 9000 dias.
        var candidatos = new List<DateOnly> { BaseDoFatorAntigo.AddDays(fator) };
        for (var ciclo = 0; ciclo < 4; ciclo++)
        {
            candidatos.Add(InicioDoNovoCiclo.AddDays((ciclo * DiasPorCiclo) + fator - 1000));
        }

        return candidatos.OrderBy(c => Math.Abs(c.DayNumber - referencia.DayNumber)).First();
    }

    /// <summary>Fator de uma data (no ciclo dela). Útil para montar boleto fictício em teste.</summary>
    public static int FatorDa(DateOnly vencimento)
    {
        if (vencimento < InicioDoNovoCiclo)
        {
            return vencimento.DayNumber - BaseDoFatorAntigo.DayNumber;
        }

        return ((vencimento.DayNumber - InicioDoNovoCiclo.DayNumber) % DiasPorCiclo) + 1000;
    }

    public static int Modulo10(string numeros)
    {
        var soma = 0;
        var peso = 2;
        for (var i = numeros.Length - 1; i >= 0; i--)
        {
            var p = (numeros[i] - '0') * peso;
            soma += (p / 10) + (p % 10);
            peso = peso == 2 ? 1 : 2;
        }

        return (10 - (soma % 10)) % 10;
    }

    /// <summary>Dígito geral do boleto bancário: pesos 2 a 9 da direita; resultado 0, 10 ou 11 vira 1.</summary>
    public static int Modulo11Bancario(string numeros)
    {
        var resto = SomaModulo11(numeros) % 11;
        var dv = 11 - resto;
        return dv is 0 or 10 or 11 ? 1 : dv;
    }

    /// <summary>Módulo 11 da arrecadação: resto 0 ou 1 dá 0; senão 11 − resto.</summary>
    public static int Modulo11Arrecadacao(string numeros)
    {
        var resto = SomaModulo11(numeros) % 11;
        return resto <= 1 ? 0 : 11 - resto;
    }

    /// <summary>Monta a linha digitável de 47 a partir do código de barras bancário de 44 (calcula os DVs dos campos).</summary>
    public static string LinhaDoCodigoBancario(string codigo)
    {
        var c1 = codigo[..4] + codigo[19..24];
        var c2 = codigo[24..34];
        var c3 = codigo[34..44];
        return c1 + Modulo10(c1) + c2 + Modulo10(c2) + c3 + Modulo10(c3) + codigo[4] + codigo[5..19];
    }

    /// <summary>Monta a linha de 48 a partir do código de barras de arrecadação de 44.</summary>
    public static string LinhaDoCodigoDeConcessionaria(string codigo)
    {
        var mod10 = codigo[2] is '6' or '7';
        var linha = string.Empty;
        for (var i = 0; i < 4; i++)
        {
            var bloco = codigo.Substring(i * 11, 11);
            linha += bloco + (mod10 ? Modulo10(bloco) : Modulo11Arrecadacao(bloco));
        }

        return linha;
    }

    private static int SomaModulo11(string numeros)
    {
        var soma = 0;
        var peso = 2;
        for (var i = numeros.Length - 1; i >= 0; i--)
        {
            soma += (numeros[i] - '0') * peso;
            peso = peso == 9 ? 2 : peso + 1;
        }

        return soma;
    }

    private static BoletoLido LerBancario(string l, DateOnly referencia)
    {
        var campos = new[] { (l[..9], l[9], 1), (l[10..20], l[20], 2), (l[21..31], l[31], 3) };
        foreach (var (numeros, dv, numero) in campos)
        {
            if (Modulo10(numeros) != dv - '0')
            {
                throw new RegraVioladaException($"O {numero}º bloco da linha digitável não confere: verifique os números digitados nesse trecho.", "linhaDigitavel");
            }
        }

        var codigo = l[..4] + l[32] + l[33..47] + l[4..9] + l[10..20] + l[21..31];
        var dvGeral = codigo[4] - '0';
        if (Modulo11Bancario(codigo[..4] + codigo[5..]) != dvGeral)
        {
            throw new RegraVioladaException("O dígito verificador geral do boleto não confere: a linha foi digitada com erro.", "linhaDigitavel");
        }

        var banco = codigo[..3];
        var fator = int.Parse(codigo[5..9], System.Globalization.CultureInfo.InvariantCulture);
        var valor = decimal.Parse(codigo[9..19], System.Globalization.CultureInfo.InvariantCulture) / 100m;
        return new BoletoLido(
            TipoDeBoleto.Bancario,
            l,
            codigo,
            banco,
            Bancos.GetValueOrDefault(banco),
            valor == 0 ? null : valor,
            DataDoFator(fator, referencia),
            null,
            fator == 0 ? "Boleto sem vencimento na linha: confira no documento." : valor == 0 ? "Boleto sem valor na linha: o valor é informado no pagamento." : null);
    }

    private static BoletoLido LerConcessionaria(string l)
    {
        if (l[0] != '8')
        {
            throw new RegraVioladaException("Linha de 48 números deve começar com 8 (conta de consumo ou imposto).", "linhaDigitavel");
        }

        var identificador = l[2];
        if (identificador is not ('6' or '7' or '8' or '9'))
        {
            throw new RegraVioladaException("O 3º número da linha deveria ser 6, 7, 8 ou 9: verifique a digitação.", "linhaDigitavel");
        }

        var mod10 = identificador is '6' or '7';
        var codigo = string.Empty;
        for (var i = 0; i < 4; i++)
        {
            var bloco = l.Substring(i * 12, 11);
            var dv = l[(i * 12) + 11] - '0';
            var esperado = mod10 ? Modulo10(bloco) : Modulo11Arrecadacao(bloco);
            if (esperado != dv)
            {
                throw new RegraVioladaException($"O {i + 1}º bloco da linha não confere: verifique os números digitados nesse trecho.", "linhaDigitavel");
            }

            codigo += bloco;
        }

        var semDv = codigo[..3] + codigo[4..];
        var dvGeral = codigo[3] - '0';
        if ((mod10 ? Modulo10(semDv) : Modulo11Arrecadacao(semDv)) != dvGeral)
        {
            throw new RegraVioladaException("O dígito verificador geral da conta não confere: a linha foi digitada com erro.", "linhaDigitavel");
        }

        // 6 e 8: valor efetivo em reais; 7 e 9: valor de referência (quantidade de moeda), não é preço.
        decimal? valor = identificador is '6' or '8'
            ? decimal.Parse(codigo[4..15], System.Globalization.CultureInfo.InvariantCulture) / 100m
            : null;
        return new BoletoLido(
            TipoDeBoleto.Concessionaria,
            l,
            codigo,
            null,
            null,
            valor is 0 ? null : valor,
            null,
            Segmentos.GetValueOrDefault(codigo[1]),
            "Conta de consumo e imposto não trazem vencimento padronizado na linha: confira a data no documento.");
    }
}
