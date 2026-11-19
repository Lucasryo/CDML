using System.Globalization;
using System.Text;
using CDML.Dominio.Cadastros;

namespace CDML.Dominio.Financeiro;

/// <summary>
/// Quem declara (a clínica, prestador de serviço de saúde) e quem preenche. Vem da tela, na hora de gerar: os dados da clínica
/// entram pela configuração da instalação, nunca pelo repositório.
/// </summary>
public sealed record DeclaranteDaDmed(string Cnpj, string NomeEmpresarial, string CpfResponsavelPeranteOCnpj, string? Cnes,
    string CpfDoPreenchedor, string NomeDoPreenchedor, string Ddd, string Telefone, string? Email);

/// <summary>
/// Um pagamento do particular, já somado no ano por paciente. <paramref name="CpfDoResponsavel"/> preenchido: quem pagou foi o
/// responsável (o menor ou o dependente é o beneficiário); vazio: o paciente pagou em benefício próprio.
/// </summary>
public sealed record PagamentoParticular(Guid PacienteId, string Paciente, string? CpfDoPaciente, DateOnly? NascimentoDoPaciente,
    string? Responsavel, string? CpfDoResponsavel, decimal Valor);

/// <summary>O que impede um pagamento de entrar no arquivo (a tela mostra para a recepção completar o cadastro).</summary>
public sealed record PendenciaDaDmed(Guid PacienteId, string Paciente, string Motivo, decimal Valor);

/// <summary>O arquivo pronto e o que ficou de fora.</summary>
public sealed record ArquivoDaDmed(string Conteudo, int Responsaveis, int Beneficiarios, decimal Total, IReadOnlyList<PendenciaDaDmed> Pendencias)
{
    /// <summary>ISO-8859-1, sem BOM: o arquivo de importação do PGD Dmed é texto simples.</summary>
    public byte[] Bytes => Encoding.Latin1.GetBytes(Conteudo);
}

/// <summary>
/// A Dmed (Declaração de Serviços Médicos e de Saúde) do prestador pessoa jurídica, no leiaute do Anexo Único do ADE Cofis nº 27,
/// de 15/12/2025 (PGD Dmed 2026; DOU de 16/12/2025): Dmed, RESPO, DECPJ (tipo 1, prestador), PSS, RPPSS por CPF de quem pagou
/// (crescente), BRPPSS por beneficiário quando quem pagou não é o próprio paciente, e FIMDmed. Campo terminado por "|", um
/// registro por linha, data AAAAMMDD, valor em centavos sem ponto nem vírgula e sem zero à esquerda (até 7 inteiros e 2
/// decimais). Só gera o arquivo: quem transmite é o contador, pelo PGD da Receita.
/// </summary>
public static class Dmed
{
    /// <summary>O ano de referência do PGD deste leiaute (o primeiro campo depois de "Dmed").</summary>
    public const int AnoDeReferencia = 2026;

    public const int PrimeiroAnoCalendario = 2020;

    /// <summary>O maior valor que o campo aceita: 7 posições inteiras e 2 decimais.</summary>
    public const decimal ValorMaximo = 9_999_999.99m;

    /// <summary>
    /// Monta o arquivo do ano-calendário. Pagamento sem CPF válido de quem pagou não entra: vira pendência (o RPPSS exige CPF).
    /// Beneficiário sem CPF entra com a data de nascimento; sem as duas, também vira pendência.
    /// </summary>
    public static ArquivoDaDmed Gerar(int anoCalendario, DeclaranteDaDmed d, IEnumerable<PagamentoParticular> pagamentos, string? reciboRetificado = null)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(pagamentos);
        if (anoCalendario < PrimeiroAnoCalendario || anoCalendario > AnoDeReferencia - 1)
        {
            throw new RegraVioladaException($"O PGD Dmed {AnoDeReferencia} aceita os anos-calendário de {PrimeiroAnoCalendario} a {AnoDeReferencia - 1}.", "ano");
        }

        ConferirDeclarante(d);
        var pendencias = new List<PendenciaDaDmed>();
        var validos = new List<(string CpfPagador, string NomePagador, PagamentoParticular P)>();
        foreach (var p in pagamentos.Where(p => p.Valor > 0))
        {
            var pagaOutro = !string.IsNullOrWhiteSpace(p.CpfDoResponsavel) || !string.IsNullOrWhiteSpace(p.Responsavel);
            var cpf = Digitos(pagaOutro ? p.CpfDoResponsavel : p.CpfDoPaciente);
            if (cpf is null || !DocumentoFiscal.CpfValido(cpf))
            {
                pendencias.Add(new(p.PacienteId, p.Paciente, pagaOutro ? "Falta o CPF do responsável que pagou." : "Falta o CPF do paciente.", p.Valor));
                continue;
            }

            if (pagaOutro && Digitos(p.CpfDoPaciente) is null && p.NascimentoDoPaciente is null)
            {
                pendencias.Add(new(p.PacienteId, p.Paciente, "Falta o CPF ou a data de nascimento do paciente.", p.Valor));
                continue;
            }

            validos.Add((cpf, pagaOutro ? p.Responsavel ?? p.Paciente : p.Paciente, p));
        }

        var linhas = new List<string>
        {
            Linha("Dmed", AnoDeReferencia.ToString(CultureInfo.InvariantCulture), anoCalendario.ToString(CultureInfo.InvariantCulture),
                reciboRetificado is null ? "N" : "S", reciboRetificado ?? string.Empty, string.Empty),
            Linha("RESPO", Digitos(d.CpfDoPreenchedor) ?? string.Empty, Texto(d.NomeDoPreenchedor, 60), d.Ddd, d.Telefone, string.Empty, string.Empty, Texto(d.Email, 50)),
            Linha("DECPJ", Digitos(d.Cnpj) ?? string.Empty, Texto(d.NomeEmpresarial, 150), "1", string.Empty, d.Cnes ?? string.Empty, Digitos(d.CpfResponsavelPeranteOCnpj) ?? string.Empty, "N", string.Empty, string.Empty),
            Linha("PSS"),
        };

        var responsaveis = 0;
        var beneficiarios = 0;
        foreach (var g in validos.GroupBy(v => v.CpfPagador).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            responsaveis++;
            var proprio = g.Where(v => Digitos(v.P.CpfDoPaciente) == g.Key && string.IsNullOrWhiteSpace(v.P.CpfDoResponsavel)).Sum(v => v.P.Valor);
            linhas.Add(Linha("RPPSS", g.Key, Texto(g.First().NomePagador, 60), proprio > 0 ? Valor(proprio) : string.Empty));
            var outros = g.Where(v => !(Digitos(v.P.CpfDoPaciente) == g.Key && string.IsNullOrWhiteSpace(v.P.CpfDoResponsavel)))
                .GroupBy(v => (Cpf: Digitos(v.P.CpfDoPaciente) ?? string.Empty, v.P.NascimentoDoPaciente, v.P.Paciente))
                .OrderBy(b => b.Key.Cpf, StringComparer.Ordinal).ThenBy(b => b.Key.NascimentoDoPaciente);
            foreach (var b in outros)
            {
                beneficiarios++;
                linhas.Add(Linha("BRPPSS", b.Key.Cpf, b.Key.Cpf.Length == 0 && b.Key.NascimentoDoPaciente is { } n ? n.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : string.Empty,
                    Texto(b.Key.Paciente, 60), Valor(b.Sum(v => v.P.Valor))));
            }
        }

        linhas.Add(Linha("FIMDmed"));
        return new ArquivoDaDmed(string.Join("\r\n", linhas) + "\r\n", responsaveis, beneficiarios, validos.Sum(v => v.P.Valor), pendencias);
    }

    /// <summary>Valor em centavos, sem separador e sem zero à esquerda (R$ 1.234,50 → 123450).</summary>
    public static string Valor(decimal valor)
    {
        if (valor <= 0 || valor > ValorMaximo)
        {
            throw new RegraVioladaException($"Valor fora do que a Dmed aceita (de 0,01 a {ValorMaximo.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"))}).", "valor");
        }

        return ((long)Math.Round(valor * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
    }

    private static void ConferirDeclarante(DeclaranteDaDmed d)
    {
        void Exigir(bool ok, string frase, string campo)
        {
            if (!ok) throw new RegraVioladaException(frase, campo);
        }

        Exigir(Digitos(d.Cnpj) is { Length: 14 } c && DocumentoFiscal.CnpjValido(c), "Informe o CNPJ da clínica (14 números).", "cnpj");
        Exigir(!string.IsNullOrWhiteSpace(d.NomeEmpresarial), "Informe o nome empresarial da clínica.", "nomeEmpresarial");
        Exigir(Digitos(d.CpfResponsavelPeranteOCnpj) is { } r && DocumentoFiscal.CpfValido(r), "Informe o CPF do responsável perante o CNPJ.", "cpfResponsavel");
        Exigir(Digitos(d.CpfDoPreenchedor) is { } p && DocumentoFiscal.CpfValido(p), "Informe o CPF de quem preenche (o contador, por exemplo).", "cpfPreenchedor");
        Exigir(!string.IsNullOrWhiteSpace(d.NomeDoPreenchedor), "Informe o nome de quem preenche.", "nomePreenchedor");
        Exigir(Digitos(d.Ddd) is { Length: 2 }, "O DDD tem 2 números.", "ddd");
        Exigir(Digitos(d.Telefone) is { Length: 8 or 9 }, "O telefone tem 8 ou 9 números.", "telefone");
        Exigir(d.Cnes is null || Digitos(d.Cnes) is { Length: 7 }, "O CNES tem 7 números.", "cnes");
        Exigir(d.Email is null || (d.Email.Length <= 50 && d.Email.IndexOf('@', StringComparison.Ordinal) is > 0 and var arroba && d.Email.IndexOf('.', arroba) > arroba + 1 && !d.Email.Contains(' ', StringComparison.Ordinal)),
            "Confira o e-mail (até 50 letras, como contador@exemplo.com.br).", "email");
    }

    private static string Linha(params string[] campos) =>
        string.Concat(campos.Select(c => Limpar(c) + "|"));

    private static string Limpar(string c) => c.Replace("|", string.Empty, StringComparison.Ordinal).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    private static string Texto(string? t, int maximo)
    {
        var s = (t ?? string.Empty).Trim();
        return s.Length > maximo ? s[..maximo] : s;
    }

    private static string? Digitos(string? s)
    {
        var d = new string((s ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return d.Length == 0 ? null : d;
    }
}
